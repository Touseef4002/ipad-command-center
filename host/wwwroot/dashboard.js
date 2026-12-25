import {send,$} from './app.js'

const icons = {
  activity:'M2 12h5l3-9 4 18 3-9h5',
  github:'M6 8a3 3 0 1 1 0-6 3 3 0 0 1 0 6M6 22a3 3 0 1 1 0-6 3 3 0 0 1 0 6M18 8a3 3 0 1 1 0-6 3 3 0 0 1 0 6M6 8v8M18 8v1a4 4 0 0 1-4 4h-4a4 4 0 0 0-4 4',
  codex:'M7 6l-6 6 6 6M17 6l6 6-6 6M14 3l-4 18',
  timer:'M21 13a9 9 0 1 1-18 0 9 9 0 1 1 18 0M10 2h4m-2 6v5l3 2',
  wallpaper:'M3 4h18v16H3zM3 16l6-6 5 5 3-3 4 4M16 8h.1',
  deck:'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
  mixer:'M5 3v5m0 5v8M12 3v11m0 5v2M19 3v2m0 5v11M2 8h6v5H2zM9 14h6v5H9zM16 5h6v5h-6z',
  system:'M2 12h5l3-9 4 18 3-9h5',
  bell:'M5 10a7 7 0 0114 0v4l2 3H3l2-3zM10 20q2 3 4 0',
  calculator:'M6 2h12q2 0 2 2v16q0 2-2 2H6q-2 0-2-2V4q0-2 2-2M8 7h8M8 12h.2M12 12h.2M16 12v5M8 17h.2M12 17h.2',
  previous:'M5 5v14M19 5 8 12l11 7z', next:'M19 5v14M5 5l11 7-11 7z',
  play:'M6 4v16l13-8z',pause:'M6 5h4v14H6zM14 5h4v14h-4z',
  volume:'M3 9h4l5-5v16l-5-5H3zM16 8q4 4 0 8M19 5q7 7 0 14',
  mute:'M3 9h4l5-5v16l-5-5H3zM16 9l6 6m0-6-6 6',
  music:'M9 18V6l11-3v12M9 18a3 3 0 11-6 0 3 3 0 116 0M20 15a3 3 0 11-6 0 3 3 0 116 0',
  close:'M5 5l14 14M19 5 5 19', folder:'M2 6h8l2 3h10v11H2zM2 12h20',
  browser:'M22 12a10 10 0 11-20 0 10 10 0 1120 0M2 12h20M12 2q-9 10 0 20 9-10 0-20',
  downloads:'M12 2v13m-5-5 5 5 5-5M3 16v5h18v-5',
  edit:'M4 16 17 3l4 4L8 20l-5 1zM14 6l4 4',code:'M8 6l-6 6 6 6M16 6l6 6-6 6M14 3l-4 18',
  plus:'M12 4v16M4 12h16',switch:'M3 8h18l-5-5M21 16H3l5 5'
}
export function elem(tag,text,cls) {
  const el = document.createElement(tag)
  if (text != null) el.textContent = text
  if (cls) el.className = cls
  return el
}
export function icon(name) {
  const ns = 'http://www.w3.org/2000/svg'
  const svg = document.createElementNS(ns,'svg')
  const path = document.createElementNS(ns,'path')
  svg.setAttribute('viewBox','0 0 24 24')
  svg.setAttribute('aria-hidden','true')
  path.setAttribute('d',icons[name] || icons.code)
  svg.append(path)
  return svg
}
let timeout, audio, music, inbox, dialog, filter = '', samples = []
export function notice(msg) {
  clearTimeout(timeout)
  $('feedback').textContent = msg
  timeout = setTimeout(() => $('feedback').textContent = '',3200)
}
export function show(page) {
  for (const btn of document.querySelectorAll('[data-page]')) {
    const id = btn.dataset.page
    $(id).hidden = id !== page
    btn.setAttribute('aria-pressed',id === page)
  }
  if (!$('desk').hidden) send('mix',{value:Number(page === 'mixer')})
  chart()
  if (page === 'system') $('system').scrollTop=0
  if (gpuView) drawGpu(samples.at(-1)?.gpu)
}
for (const btn of document.querySelectorAll('[data-page]')) {
  btn.prepend(icon(btn.dataset.page))
  btn.onclick = () => show(btn.dataset.page)
}
for (const id of ['close','bell','previous','next','mute']) $(id).append(icon(id))
$('art').append(icon('music'))
export function openPanel(id,title) {
  dialog = id
  $('heading').textContent = title
  $('details').replaceChildren()
  if (!$('modal').open) $('modal').showModal()
  syncWidgets()
  return $('details')
}
$('close').onclick = () => $('modal').close()
$('modal').onclose = () => {
  if (dialog === 'inbox') send('inbox',{value:0})
  dialog = ''
  $('details').replaceChildren()
  syncWidgets()
}
function renderInbox() {
  if (dialog !== 'inbox') return
  const root = $('details')
  const apps = [...new Set(inbox?.items?.map(i => i.app))]
  if (!apps.includes(filter)) filter = ''
  let choice = $('filter')
  if (!choice) {
    choice = elem('select')
    choice.id = 'filter'
    choice.setAttribute('aria-label','Notification source')
    choice.onchange = () => { filter = choice.value; renderInbox() }
    const list = elem('div')
    list.id = 'alerts'
    root.append(choice,list)
  }
  choice.hidden = !apps.length
  choice.replaceChildren(new Option('All apps',''),...apps.map(a => new Option(a,a)))
  choice.value = filter
  const list = $('alerts')
  list.replaceChildren()
  if (!apps.length) list.append(elem('p',inbox?.status || 'No active notifications'))
  if (inbox?.polling) list.append(elem('small','Updates every five seconds while open'))
  if (inbox?.items?.length === 50) list.append(elem('small','Showing the latest 50'))
  for (const item of inbox?.items || []) {
    if (filter && item.app !== filter) continue
    const row = elem('article')
    row.append(elem('b',item.app),elem('small',new Date(item.at).toLocaleString()))
    for (const line of item.text || []) row.append(elem('p',line))
    list.append(row)
  }
}
$('bell').onclick = () => { openPanel('inbox','Notifications'); renderInbox(); send('inbox',{value:1}) }

const media = (action,value=0) => send(action,{value,generation:music.generation})
for (const id of ['previous','next']) $(id).onclick = () => media(id)
$('play').onclick = () => media(music.playing ? 'pause' : 'play')
function renderMusic() {
  $('title').textContent = music?.title || (music?.source ? music.source : 'No active player')
  $('artist').textContent = music?.artist || (music?.selected === -2 ? 'Player disconnected' : 'Media controls')
  for (const note of document.querySelectorAll('[data-action=music] small')) note.textContent = $('title').textContent
  $('play').replaceChildren(icon(music?.playing ? 'pause':'play'))
  $('play').setAttribute('aria-label',music?.playing ? 'Pause':'Play')
  for (const id of ['previous','next','play']) $(id).disabled = !music?.[id === 'play' && music?.playing ? 'pause' : id]
  if (dialog !== 'music') return
  const root = $('details')
  root.replaceChildren()
  const select = elem('select')
  select.setAttribute('aria-label','Choose player')
  select.add(new Option('Follow Windows','-1'))
  music?.players.forEach((name,i) => select.add(new Option(name,String(i))))
  if (music?.selected === -2) select.add(new Option('Player disconnected','-2'))
  select.value = music?.selected ?? -1
  select.onchange = () => media('player',Number(select.value))
  root.append(select,elem('h3',$('title').textContent),elem('p',$('artist').textContent))
  if (music?.seek && music.duration > 0) {
    const seek = elem('input')
    seek.type = 'range'
    seek.setAttribute('aria-label','Seek in seconds')
    seek.max = Math.floor(music.duration)
    seek.value = music.position || 0
    seek.onchange = () => media('seek',Number(seek.value))
    root.append(seek)
  }
  for (const name of ['shuffle','repeat']) if (music?.[name]) {
    const btn = elem('button',name === 'shuffle' ? (music.shuffled ? 'Shuffle on':'Shuffle off') : 'Repeat '+music.repeatMode)
    btn.onclick = () => media(name)
    root.append(btn)
  }
}
$('track').onclick = () => { openPanel('music','Now playing'); renderMusic() }
function renderAudio() {
  $('device').textContent = audio?.device || 'No audio output'
  for (const note of document.querySelectorAll('[data-action=mixer] small')) note.textContent = $('device').textContent
  $('mute').disabled = !audio?.available
  $('mute').replaceChildren(icon(audio?.mute ? 'mute':'volume'))
  $('mute').setAttribute('aria-pressed',!!audio?.mute)
  for (const slider of document.querySelectorAll('.master')) {
    slider.disabled = !audio?.available
    if (!slider.matches(':active')) slider.value = audio?.level ?? 0
  }
  for (const out of document.querySelectorAll('.master + .level')) out.textContent = audio?.available ? audio.level+'%' : '–'
}
$('mute').onclick = () => send('mute',{generation:audio.generation,value:Number(!audio.mute)})
export function fader(slider,apply) {
  let last = 0
  slider.oninput = () => {
    const now = performance.now()
    if (now-last >= 50) { apply(Number(slider.value)); last = now }
  }
  slider.onchange = () => apply(Number(slider.value))
}
for (const s of document.querySelectorAll('.master')) {
  let generation
  s.onpointerdown = s.onkeydown = () => { generation = audio?.generation }
  fader(s,value => {
    if (generation != null && generation !== audio?.generation) s.value = audio?.level ?? 0
    else send('volume',{value,generation:audio.generation})
  })
}

let gpuView, adapters
const visibleWidgets = new Set()
const widgetObserver = new IntersectionObserver(entries => {
  for (const e of entries) {
    if (e.isIntersecting && e.intersectionRatio > 0) visibleWidgets.add(e.target)
    else visibleWidgets.delete(e.target)
  }
  syncWidgets()
},{threshold:0.01})

export function observeWidgets() {
  widgetObserver.disconnect()
  widgetObserver.takeRecords()
  visibleWidgets.clear()
  for (const node of document.querySelectorAll('#graphics,#github,#codex,[data-action=gpu],[data-action=github],[data-action=codex]'))
    widgetObserver.observe(node)
  activity?.tiles()
  if (gpuView && adapters?.length === 0) gpuTile('–','GPU unavailable','')
  else if (gpuView) drawGpu(samples.at(-1)?.gpu)
}

let activity, activityView, activityMask = 0
function syncWidgets() {
  let visible = false, mask = 0
  if (!$('modal').open && !$('desk').hidden) {
    for (const el of visibleWidgets) {
      const key = el.dataset.action || el.id
      if (key === 'github') mask |= 1
      else if (key === 'codex') mask |= 2
      else visible = true
    }
  }
  if (mask !== activityMask) {
    activityMask = mask
    activityView = send('activity',{value:mask})
    if (!mask && $('activity').hidden) activity?.clear()
  }
  if (visible === !!gpuView) return
  const id = send('gpu',{value:Number(visible)})
  gpuView = visible ? id : null
  adapters = null
  if (visible) {
    gpuCards()
    gpuTile('–','Measuring…','')
  }
}

function graph(get) {
  const now = samples.at(-1).at
  let end = -Infinity
  return samples.map(s => {
    const value = get(s)
    if (value == null) return ''
    const line = s.at-end === 1
    end = s.at
    return (line?'L':'M')+(59+s.at-now)*10+' '+(101-value)
  }).join(' ')
}

function metric(key,title,description='') {
  const card = elem('div',null,'panel')
  card.innerHTML = '<h2></h2><strong>–</strong><p></p><svg aria-hidden="true" viewBox="0 0 590 104" preserveAspectRatio="none"><path/></svg><small>Last 60 seconds</small>'
  card.querySelector('h2').textContent = title
  card.querySelector('strong').id = key+'Value'
  card.querySelector('p').id = key+'Text'
  card.querySelector('p').textContent = description
  card.querySelector('path').id = key
  return card
}

function gpuCards() {
  const cards = adapters?.length ? adapters.map(({name,integrated},i) =>
    metric('gpu'+i,integrated == null ? 'GPU' : integrated ? 'Integrated GPU' : 'Discrete GPU',name))
    : [metric('gpu0','GPU',adapters ? 'GPU monitoring unavailable' : 'Measuring…')]
  $('graphics').replaceChildren(...cards)
}

function gpuTile(value,label,line) {
  for (const tile of document.querySelectorAll('[data-action=gpu]')) {
    tile.querySelector('strong').textContent = value
    tile.querySelector('small').textContent = label
    tile.querySelector('path').setAttribute('d',line)
  }
}

function drawGpu(gpu) {
  if (!gpuView || gpu?.view !== gpuView) return
  if (gpu.adapters) {
    adapters = gpu.adapters
    gpuCards()
    gpuTile('–',adapters.length ? 'Measuring…' : 'GPU unavailable','')
    return
  }
  if (gpu.usage.length !== adapters?.length) return
  let best = -1
  for (let i=0;i<gpu.usage.length;i++) {
    const value = gpu.usage[i]
    if (value != null && (best < 0 || value > gpu.usage[best])) best=i
    if ($('system').hidden) continue
    $('gpu'+i+'Value').textContent = value == null ? '–' : Math.round(value)+'%'
    $('gpu'+i+'Text').textContent = adapters[i].name+(value == null ? ' · Unavailable' : '')
    $('gpu'+i).setAttribute('d',graph(s => s.gpu?.view === gpuView ? s.gpu.usage?.[i] : null))
  }
  if ($('deck').hidden) return
  if (best < 0) gpuTile('–','GPU unavailable','')
  else gpuTile(Math.round(gpu.usage[best])+'%',adapters[best].name,
    graph(s => s.gpu?.view === gpuView ? s.gpu.usage?.[best] : null))
}

function chart() {
  if (!samples.length) return
  const current = samples.at(-1)
  for (const key of ['cpu','ram']) {
    if (!$(key)) continue
    const cpu = key === 'cpu'
    const get = s => cpu ? s.cpu : s.total ? 100*s.used/s.total : null
    const value = get(current)
    $(key+'Value').textContent = value == null ? '–' : Math.round(value)+'%'
    for (const readout of document.querySelectorAll('[data-stat="'+key+'"]')) readout.textContent = $(key+'Value').textContent
    const lines = document.querySelectorAll('[data-graph="'+key+'"]')
    if ($(key).closest('[hidden]') && (!lines.length || $('deck').hidden)) continue
    $(key+'Text').textContent = cpu ? 'Total processor use' : (current.used/1024).toFixed(1)+' of '+(current.total/1024).toFixed(1)+' GB'
    const d = graph(get)
    $(key).setAttribute('d',d)
    if (!$('deck').hidden) for (const line of lines) line.setAttribute('d',d)
  }
}
import {timerUpdate,openTimer,clearTimer} from './timer.js'
let desktop
function build() {
  const graphics = elem('div')
  graphics.id = 'graphics'
  $('system').append(metric('cpu','CPU'),metric('ram','Memory'),graphics)
  gpuCards()
  const wall = elem('button','Wallpaper & keyboard','tools')
  wall.id = 'wallpaper'
  wall.prepend(icon('wallpaper'))
  wall.onclick = async () => {
    try {
      desktop ??= await import('./wallpaper.js')
      if (!$('desk').hidden) desktop.open()
    } catch { notice('Could not load wallpaper controls') }
  }
  const timer = elem('button',null,'tools')
  timer.id = 'timer'
  const label = elem('span','Focus timer')
  label.id = 'timerLabel'
  timer.append(icon('timer'),label)
  timer.onclick = () => openTimer(music)
  $('system').append(timer,wall)
}
let mixes
$('mixPanel').onclick = async () => {
  try {
    mixes ??= await import('./mixes.js')
    if (!$('desk').hidden && !$('mixer').hidden && !$('modal').open) mixes.open()
  } catch { notice('Could not load audio presets') }
}
function renderGroups(data) {
  const list = $('apps')
  if (data.generation !== audio?.generation && !data.unavailable) return
  if (!data.groups.length) {
    list.replaceChildren(elem('p',data.unavailable ? 'App volumes unavailable' : 'Play audio in an app to see it here.'))
    return
  }
  const rows = data.groups.map(group => {
    const id = 'group-' + group.id
    let row = $(id)
    if (!row) {
      row = elem('article',null,'fader')
      row.id = id
      const slider = elem('input')
      slider.type = 'range'
      slider.setAttribute('aria-label',group.name+' volume')
      row.append(elem('b',group.name),slider,elem('output',null,'level'),elem('button',null,'appMute'),elem('button',null,'pin'))
    }
    const pin = row.querySelector('.pin')
    const mute = row.querySelector('.appMute')
    const slider = row.querySelector('input')
    const opts = {app:group.id,generation:data.generation}
    slider.disabled = group.value == null
    if (!slider.matches(':active')) slider.value = group.value ?? 0
    row.querySelector('output').textContent = group.value == null ? 'Off' : group.value+'%'
    const mixed = group.value != null && group.muted == null
    mute.disabled = group.value == null
    mute.textContent = mixed ? 'Mixed' : group.muted ? 'Unmute' : 'Mute'
    mute.setAttribute('aria-label',(group.muted ? 'Unmute ' : 'Mute ')+group.name)
    mute.setAttribute('aria-pressed',mixed ? 'mixed' : !!group.muted)
    mute.onclick = () => send('appMute',{...opts,value:group.muted ? 0 : 1})
    pin.textContent = group.pinned ? 'Unpin' : 'Pin'
    pin.setAttribute('aria-label',pin.textContent+' '+group.name)
    pin.onclick = () => send('pin',opts)
    if (!slider.oninput) fader(slider,value => send('level',{...opts,value}))
    return row
  })
  if (list.children.length !== rows.length || rows.some((row,i) => list.children[i] !== row)) list.replaceChildren(...rows)
}
export function update(data) {
  if (data.reply) desktop?.reply(data)
  if (data.reply || data.audio) mixes?.update(data)
  if (activityView && activityMask && data.view === activityView) {
    if (activity) activity.update(data)
    else import('./activity.js').then(module => {
      activity = module
      if (activityMask && data.view === activityView) activity.update(data)
    }).catch(()=>notice('Could not load activity'))
  }
  timerUpdate(data)
  if (data.synced) observeWidgets()
  if (data.synced && !$('mixer').hidden) send('mix',{value:1})
  if (data.groups) renderGroups(data)
  if (data.music) { music = data.music; renderMusic() }
  if (data.audio) {
    if (audio?.generation !== data.audio.generation) $('apps').replaceChildren()
    audio = data.audio
    renderAudio()
  }
  if (data.volume && audio?.generation === data.volume.generation) { Object.assign(audio,data.volume); renderAudio() }
  if (data.inbox) {
    inbox = data.inbox
    $('bell').dataset.count = inbox.items?.length || ''
    for (const note of document.querySelectorAll('[data-action=bell] small'))
      note.textContent = inbox.items?.length ? inbox.items.length+' active' : 'View inbox'
    renderInbox()
  }
  if (data.sample) {
    samples = samples.filter(s => data.sample.at-s.at < 60 && data.sample.at > s.at)
    if (data.gpu && gpuView && data.gpu.view === gpuView) data.sample.gpu = data.gpu
    samples.push(data.sample)
    chart()
    drawGpu(data.sample.gpu)
  }
}
export function reset() {
  $('modal').close()
  $('apps').replaceChildren()
  samples = []
  widgetObserver.disconnect()
  visibleWidgets.clear()
  activityMask = 0
  activityView = null
  activity?.clear()
  gpuView = adapters = null
  gpuCards()
  clearTimer()
  audio = music = inbox = null
  filter = ''
  $('bell').dataset.count = ''
  for (const key of ['cpu','ram']) {
    $(key).setAttribute('d','')
    $(key+'Value').textContent = $(key+'Text').textContent = ''
  }
  renderMusic()
  renderAudio()
}
build()
show('deck')
reset()
