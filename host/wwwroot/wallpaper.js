import {$,send} from './app.js'
import {openPanel,elem} from './dashboard.js'

let wallRequest, keyRequest, timer
function request(action, args) {
  const id = send(action,args)
  if (!id) return
  if (action.startsWith('keyboard')) {
    keyRequest = id
    $('matching').disabled = true
    $('keyboardStatus').textContent = 'Checking TUF Ambient…'
  } else {
    wallRequest = id
    clearInterval(timer)
    $('sceneTools').disabled = true
    $('wallStatus').textContent = action === 'wallState' ? 'Checking Aftertone…' : 'Waiting for Aftertone…'
  }
}
export function open() {
  const root = openPanel('wallpaper','Wallpaper & keyboard')
  root.innerHTML = `
    <div class="heading"><h3>Aftertone</h3><button id="recheck">Refresh</button></div>
    <p role="status" id="wallStatus"></p>
    <fieldset id="sceneTools" hidden>
      <label>Scene<select id="sceneChoice"></select></label>
      <label id="rainRow">Rain intensity <output id="rainAmount"></output>
        <input id="rainSlider" type="range" min="0" max="100"></label>
      <label class="check"><input id="localClock" type="checkbox"> Follow PC clock</label>
      <label id="hourRow">Time of day <output id="hourAmount"></output>
        <input id="hourSlider" type="range" min="0" max="1440" step="1"></label>
      <button class="primary" id="tryScene">Preview on PC</button>
      <div class="row" id="confirmScene" hidden><button id="revertScene">Revert</button><button id="keepScene" class="primary">Keep wallpaper</button></div>
    </fieldset>
    <div class="keyboardPanel">
      <h3>TUF Ambient</h3>
      <label class="check"><input id="matching" type="checkbox" disabled> Match keyboard</label>
      <small id="keyboardStatus" role="status"></small>
      <small>Enable each app separately in the Windows tray under Wallpaper and keyboard.</small>
    </div>`
  $('recheck').onclick = refresh
  $('matching').onchange = () => request('keyboardSet',{value:Number($('matching').checked)})
  $('sceneChoice').onchange = $('localClock').onchange = $('rainSlider').oninput = $('hourSlider').oninput = labels
  $('tryScene').onclick = () => request('wallPreview',{scene:{
    scene:Number($('sceneChoice').value),rain:Number($('rainSlider').value),
    clock:$('localClock').checked,minutes:Number($('hourSlider').value)
  }})
  $('keepScene').onclick = () => request('wallKeep')
  $('revertScene').onclick = () => request('wallRevert')
  $('modal').addEventListener('close',() => {
    clearInterval(timer)
    wallRequest = keyRequest = undefined
  },{once:true})
  refresh()
}
function refresh() {
  request('wallState')
  request('keyboardState')
}
function labels() {
  $('rainRow').hidden = $('sceneChoice').value !== '0'
  $('hourRow').hidden = $('localClock').checked
  $('rainAmount').value = $('rainSlider').value+'%'
  const min = Number($('hourSlider').value)
  $('hourAmount').value = [Math.floor(min/60),min%60].map(v => String(v).padStart(2,'0')).join(':')
}
export function reply(data) {
  if (!$('sceneTools') || !$('modal').open) return
  if (data.reply === keyRequest) {
    $('matching').checked = !!data.keyboard
    $('matching').disabled = !!data.error
    $('keyboardStatus').textContent = data.error || (data.keyboard
      ? 'Matching the primary screen. Sync continues after disconnect.'
      : 'TUF Ambient samples the primary screen locally when enabled.')
  }
  if (data.reply !== wallRequest) return
  const wall = data.wallpaper
  $('sceneTools').hidden = !wall
  if (!wall) {
    $('wallStatus').textContent = data.error || 'No wallpaper state available'
    return
  }
  const trial = wall.seconds > 0
  $('sceneTools').disabled = wall.busy
  $('sceneChoice').replaceChildren(...wall.scenes.map((name,i) => new Option(name,i)))
  $('sceneChoice').value = wall.selected.scene
  $('rainSlider').value = wall.selected.rain
  $('hourSlider').value = wall.selected.minutes
  $('localClock').checked = wall.selected.clock
  for (const control of $('sceneTools').querySelectorAll('input,select')) control.disabled = trial
  labels()
  $('tryScene').hidden = trial
  $('confirmScene').hidden = !trial
  $('wallStatus').textContent = wall.busy ? 'Finish the current preview on the PC first.'
    : wall.kept ? 'Wallpaper saved on the PC.'
    : wall.enabled ? 'Preview changes before keeping them.' : 'Wallpaper is off. Preview a scene to get started.'
  if (trial) {
    const until = Date.now() + wall.seconds*1000
    const countdown = () => {
      const left = Math.ceil((until - Date.now()) / 1000)
      if (left <= 0) return request('wallState')
      $('wallStatus').textContent = 'Preview reverts in '+left+' seconds unless you keep it.'
    }
    timer = setInterval(countdown,1000)
    countdown()
  }
}
