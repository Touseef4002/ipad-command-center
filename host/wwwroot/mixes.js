import {$,send} from './app.js'
import {openPanel,elem} from './dashboard.js'

let state, pending, action

function request(type,fields = {}) {
  if (pending) return
  pending = send(type,{generation:state?.generation ?? 0,...fields})
  action = type
  $('mixControls').disabled = !!pending
  $('mixStatus').textContent = !pending ? 'Reconnect and try again.' :
    type === 'mixOptions' ? 'Reading outputs…' : 'Waiting for Windows…'
}

export function open() {
  const root = openPanel('mixes','Outputs & presets')
  root.innerHTML = `
    <p role="status" id="mixStatus"></p>
    <fieldset id="mixControls">
      <div class="mixSetup">
        <div class="heading"><h3>Playback output</h3><button id="refreshMix">Refresh</button></div>
        <select id="chooseOutput" aria-label="Playback output"></select>
        <button id="useOutput" disabled>Use output</button>
        <small id="outputHelp"></small>
        <button id="soundSettings">Open sound settings on PC</button>
        <h3>Save current mix</h3>
        <small id="mixSummary">Capture master volume, active app levels and mute states.</small>
        <div class="row">
          <input id="mixName" aria-label="Preset name" placeholder="Preset name" maxlength="32" autocomplete="off">
          <button class="primary" id="saveMix" disabled>Save</button>
        </div>
      </div>
      <div class="mixList"><h3>Saved presets</h3><div id="savedMixes"></div></div>
    </fieldset>`
  $('refreshMix').onclick = () => request('mixOptions')
  $('soundSettings').onclick = () => request('soundSettings')
  $('chooseOutput').onchange = selection
  $('useOutput').onclick = () => request('output',{output:$('chooseOutput').value})
  $('mixName').oninput = selection
  $('saveMix').onclick = () => request('saveMix',{name:$('mixName').value.trim()})
  $('modal').addEventListener('close',() => { state = pending = action = null },{once:true})
  request('mixOptions')
}

function selection() {
  if (!state) return
  const selected = state.outputs.find(d => d.id === $('chooseOutput').value)
  const active = selected && selected.id === state.current
  $('useOutput').disabled = active || !selected?.approved
  $('useOutput').textContent = active ? 'Current output' : 'Use output'
  $('outputHelp').textContent = !selected ? 'Connect a playback device and refresh.' :
    !active && !selected.approved ? 'Choose this device on the PC or approve switching in the tray under Audio outputs.' :
    'Changing the Windows multimedia default leaves apps with their own routing alone.'
  $('saveMix').disabled = !active || !$('mixName').value.trim() || state.presets.length >= 12
  $('mixSummary').textContent = state.presets.length >= 12 ? 'Remove a preset to save another.' :
    !active ? 'Select the current output before saving.' : 'Capture master volume, active app levels and mute states.'
}

function render() {
  const {outputs,current,presets} = state
  const select = $('chooseOutput')
  select.replaceChildren(...outputs.map(d => new Option(d.name,d.id,false,d.id === current)))
  if (!outputs.length) select.add(new Option('No active output',''))
  select.disabled = !outputs.length
  selection()
  const list = $('savedMixes')
  list.replaceChildren()
  if (!presets.length) list.append(elem('small','Save the current mix to restore it here.'))
  for (const p of presets) {
    const device = outputs.find(d => d.id === p.output)
    const same = p.output === current
    const row = elem('article')
    const buttons = elem('div',null,'row')
    const apply = elem('button',same ? 'Apply' : 'Switch & apply')
    apply.disabled = !device || (!same && !device.approved)
    apply.onclick = () => request('applyMix',{preset:p.id})
    const remove = elem('button','Remove')
    remove.onclick = () => {
      if (confirm('Remove “'+p.name+'” from this PC?')) request('deleteMix',{preset:p.id})
    }
    buttons.append(apply,remove)
    row.append(elem('b',p.name),elem('small',device?.name || p.device),
      elem('small','Master '+p.level+'%'+(p.muted ? ' · Muted' : '')+' · '+p.apps+(p.apps===1?' app':' apps')))
    if (apply.disabled) row.append(elem('small',device ? 'Select this output on the PC first.' : 'Output disconnected'))
    row.append(buttons)
    list.append(row)
  }
}

export function update(data) {
  if (!$('mixControls') || !$('modal').open) return
  if (data.audio?.generation != null && !pending && data.audio.generation !== state?.generation) request('mixOptions')
  if (!pending || data.reply !== pending) return
  pending = null
  $('mixControls').disabled = false
  if (data.mixOptions) {
    state = data.mixOptions
    if (action === 'saveMix') $('mixName').value = ''
    render()
  }
  $('mixStatus').textContent = data.error || data.result || ''
}
