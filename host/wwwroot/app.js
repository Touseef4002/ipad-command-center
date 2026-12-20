function $(id) { return document.getElementById(id) }
let ws, retry, pulse, last, serial = 0, attempts = 0, pending = new Set()
const post = (path, headers) => fetch('/' + path,{method:'POST',headers,signal:AbortSignal.timeout(6000)})
function standby(message, pair = false) {
  $('desk').hidden = true
  $('pair').hidden = false
  $('guide').textContent = message
  $('request').hidden = !pair
  $('code').textContent = ''
}

function disconnect(message, reconnect = true) {
  clearTimeout(retry)
  clearInterval(pulse)
  if (ws) {
    ws.onclose = ws.onmessage = null
    ws.close()
    ws = null
  }
  clearDeck()
  reset()
  $('pc').textContent = ''
  $('feedback').textContent = pending.size ? 'Result unconfirmed' : ''
  pending.clear()
  standby(message)
  if (reconnect && !document.hidden) {
    retry = setTimeout(connect, Math.min(800 * 2 ** attempts++, 10000) + Math.random()*250)
  }
}

async function connect() {
  if (document.hidden || ws) return
  try {
    const res = await post('status')
    if (res.status === 401) return standby('Pair with your PC to control it from this browser.',true)
    if (res.status === 423) return disconnect('Controls paused. Resume or unlock your PC.')
    if (!res.ok) throw Error()
    if (document.hidden || ws) return
    ws = new WebSocket(location.origin.replace(/^http/,'ws') + '/live')
    ws.onclose = () => disconnect('Offline. Reconnecting…')
    last = performance.now()
    ws.onmessage = event => {
      const data = JSON.parse(event.data)
      last = performance.now()
      if (data.hello) {
        attempts = serial = 0
        $('pc').textContent = data.hello
      }
      if (data.synced) {
        $('pair').hidden = true
        $('desk').hidden = false
      }
      update(data)
      deckUpdate(data)
      if (data.reply) {
        pending.delete(data.reply)
        if (data.error || data.result) notice(data.error || data.result)
      }
    }
    pulse = setInterval(() => {
      if (performance.now()-last > 4500) return disconnect('Offline. Reconnecting…')
      if (ws.readyState === WebSocket.OPEN) ws.send(JSON.stringify({action:'ping'}))
    },1500)
  } catch { disconnect('PC unavailable. Reconnecting…') }
}

$('request').onclick = async () => {
  standby('Requesting approval…')
  try {
    const res = await post('pair')
    if (!res.ok) return standby('Unlock the PC or wait for the previous pairing request to expire.',true)
    const {code,key} = await res.json()
    standby('Check that this code matches, then approve on the PC.')
    $('code').textContent = code
    while (!document.hidden) {
      await new Promise(r => setTimeout(r,1000))
      const result = await post('claim',{'X-Challenge':key})
      if (result.status === 200) return connect()
      if (result.status !== 202) break
    }
    standby('Pairing expired or declined.',true)
  } catch { disconnect('Connection lost. Reconnecting…') }
}

function send(action, args = {}) {
  if (ws?.readyState !== WebSocket.OPEN || $('desk').hidden || performance.now()-last > 4500) return
  const id = ++serial
  pending.add(id)
  ws.send(JSON.stringify({id, action, ...args}))
  return id
}
import {update,reset,notice} from './dashboard.js'
import {deckUpdate,clearDeck} from './deck.js'
export {send,$}
document.addEventListener('visibilitychange',() => {
  if (document.hidden) disconnect('Suspended',false)
  else connect()
})
window.addEventListener('pagehide',() => disconnect('Suspended',false))
window.addEventListener('pageshow',e => { if (e.persisted) connect() })
window.addEventListener('online',() => { clearTimeout(retry); connect() })
connect()
