import {send,$} from './app.js'
import {elem,notice,openPanel} from './dashboard.js'

let phase, now, pending, target
const two = n => String(n).padStart(2,'0')

function draw(tick = false) {
  const seconds = phase ? Math.max(0,phase.end-now) : 0
  const time = two(Math.floor(seconds/60))+':'+two(seconds%60)
  const label = phase ? phase.label+' · '+time : 'Focus timer'
  $('timerLabel').textContent = label
  for (const tile of document.querySelectorAll('[data-action=timer] small'))
    tile.textContent = phase ? label : 'Set timer'
  if (!$('clock')) return
  $('clock').textContent = time
  if (tick) return
  $('clock').hidden = $('phase').hidden = !phase
  $('phase').textContent = phase?.label || ''
  $('timerOptions').hidden = !!phase
  $('timerRun').textContent = phase ? 'Stop timer' : 'Start timer'
}

function options() {
  if (!$('timerOptions')) return
  const mode = $('timerMode').value
  $('minutesRow').hidden = mode === 'pomodoro'
  const sleep = mode === 'sleepTimer' || phase?.label === 'Music sleep'
  const ready = target?.playing && target.pause
  $('timerRun').disabled = !!pending || (!phase && sleep && !ready)
  const status = $('timerStatus')
  if (phase) status.textContent = sleep ? 'Keep this screen connected. Switching players or disconnecting cancels the pause.' :
    'Your PC keeps time while this screen is closed.'
  else if (sleep) status.textContent = ready ?
    'Pause '+(target.title || target.source || 'current music')+' when time runs out. Stay connected to this player.' :
    'Start playback in a player that supports pause.'
  else status.textContent = mode === 'pomodoro' ?
    'Four 25-minute focus sessions with 5-minute breaks in between.' :
    'Choose 1 to 180 minutes. The timer keeps running if you disconnect.'
}

export function openTimer(music) {
  const root = openPanel('timer','Focus timer')
  target = music
  const form = elem('div')
  form.id = 'timerOptions'
  const mode = elem('select')
  mode.id = 'timerMode'
  mode.setAttribute('aria-label','Timer type')
  mode.add(new Option('Countdown','countdown'))
  mode.add(new Option('Pomodoro','pomodoro'))
  mode.add(new Option('Music sleep timer','sleepTimer'))
  mode.onchange = options
  const row = elem('label','Minutes','row')
  row.id = 'minutesRow'
  const minutes = elem('input')
  minutes.type = 'number'
  minutes.inputMode = 'numeric'
  minutes.required = true
  minutes.min = 1
  minutes.max = 180
  minutes.value = 25
  row.append(minutes)
  form.append(mode,row)
  const clock = elem('div')
  clock.id = 'clock'
  clock.setAttribute('role','timer')
  const title = elem('h3')
  title.id = 'phase'
  const status = elem('p')
  status.id = 'timerStatus'
  status.setAttribute('role','status')
  const run = elem('button',null,'primary')
  run.id = 'timerRun'
  run.onclick = () => {
    if (!phase && mode.value !== 'pomodoro' && !minutes.reportValidity()) return
    pending = phase ? send('stopTimer') : send(mode.value,{
      value:mode.value === 'pomodoro' ? 0 : +minutes.value,
      generation:mode.value === 'sleepTimer' ? target.generation : 0
    })
    options()
  }
  root.append(title,clock,form,status,run)
  draw()
  options()
}

export function timerUpdate(data) {
  if (data.music && $('timerOptions')) { target = data.music; options() }
  if ('timer' in data || (pending && data.reply === pending)) {
    if (data.reply === pending) pending = null
    if ('timer' in data) { phase = data.timer; now = data.now }
    draw()
    options()
    if ($('timerStatus') && data.error) $('timerStatus').textContent = data.error
  }
  if (phase && data.sample) { now = data.sample.at; draw(true) }
  if (data.timerMessage) {
    if ($('timerStatus')) $('timerStatus').textContent = data.timerMessage
    else notice(data.timerMessage)
  }
}

export function clearTimer() {
  phase = target = pending = null
  draw()
}
