import {$,send} from './app.js'
import {elem,icon,openPanel,show,notice,observeWidgets} from './dashboard.js'

const builtin = {calculator:'Calculator',downloads:'Downloads',browser:'Browser'}
const local = {github:'GitHub',codex:'Codex',bell:'Notifications',music:'Now playing',mixer:'Open mixer',cpu:'CPU',ram:'Memory',gpu:'GPU activity',switch:'Switch profile',timer:'Focus timer',wallpaper:'Wallpaper & keyboard'}
const starters = {
  Coding:['Start coding','Open project','Open docs','Project folder','Command palette','Toggle terminal','Format document','Find in files','github','codex','cpu','ram','mixer','switch'],
  Gaming:['Launch game','Voice chat','mixer','music','cpu','ram','gpu','bell','switch'],
  Guitar:['Practice app','Practice folder','Backing track','music','mixer','bell','switch'],
  Blank:['New button']
}
const colors = {mint:'Mint',blue:'Blue',orange:'Orange',pink:'Pink'}
let state, active = 0, draft, cursor, selection, saving = false
let match, pinned = false, touching = false, undo
const stats = ['cpu','ram','gpu']
const widgets = [...stats,'github','codex','bell','music','mixer']
const sizes = {'':'Standard · 1 × 1',wide:'Wide · 2 × 1',tall:'Tall · 1 × 2',large:'Large · 2 × 2'}
const flipped = new WeakSet()

function pin(value) {
  pinned = value
  $('pinProfile').textContent = value ? 'Pinned' : 'Auto'
  $('pinProfile').setAttribute('aria-pressed',value)
}
function follow() {
  if (!state?.automatic || pinned || !match || draft || touching || $('modal').open || !$('running').hidden) return
  const next = state.profiles.findIndex(p => p.id === match)
  if (next >= 0 && next !== active) { active=next; render() }
}
$('pinProfile').onclick = () => { pin(!pinned); follow() }
document.addEventListener('pointerdown',() => { touching=true })
for (const event of ['pointerup','pointercancel']) document.addEventListener(event,() => {
  touching = false
  if (match && !pinned) setTimeout(follow,0)
})
function pickProfile(index) {
  active = index
  if (state.automatic) pin(true)
  render()
}
function button(text,click,disabled = false) {
  const el = elem('button',text)
  el.disabled = disabled
  el.onclick = click
  return el
}
function picker(items,current,label,change) {
  const select = elem('select')
  select.setAttribute('aria-label',label)
  for (const [key,name] of Object.entries(items)) select.add(new Option(name,key))
  select.value = current
  select.onchange = () => change(select.value)
  return select
}
function field(text,label,limit,change) {
  const input = elem('input')
  input.setAttribute('aria-label',label)
  input.value = text
  input.maxLength = limit
  input.oninput = () => change(input.value)
  return input
}
function render() {
  const p = state.profiles[active]
  $('profiles').replaceChildren(...state.profiles.map((x,i) => new Option(x.name,i)))
  $('profiles').value = active
  $('desk').dataset.accent = p.accent
  $('pinProfile').hidden = !state.automatic
  $('deck').replaceChildren(...p.tiles.map((item,i) => {
    const alternate = flipped.has(item) && item.alternate
    const action = alternate || item.action
    const label = alternate ? local[action] : item.label
    const tile = button('',() => {
      if (action === 'setup') return edit(i)
      if (action === 'bell') return $('bell').click()
      if (action === 'music') return $('track').click()
      if (action === 'wallpaper' || action === 'timer') return $(action).click()
      if (action === 'mixer') return show('mixer')
      if (action === 'github' || action === 'codex') {
        show('activity')
        $(action).scrollIntoView({block:'nearest'})
        return
      }
      if (stats.includes(action)) {
        show('system')
        if (action === 'gpu') $('graphics').scrollIntoView({block:'nearest'})
        return
      }
      if (action === 'switch') {
        const list = openPanel('switch','Choose profile')
        state.profiles.forEach((profile,j) => list.append(button(profile.name,() => {
          pickProfile(j); $('modal').close()
        })))
        return
      }
      if (!$('running').hidden) return
      send('run',{profile:active,index:i,revision:state.revision})
    })
    tile.className = 'tile'
    tile.dataset.action = action
    if (stats.includes(action)) {
      const key = action === 'gpu' ? 'gpu0' : action
      const readout = elem('strong',$(key+'Value').textContent || '–')
      readout.dataset.stat = action
      const graph = $(key).parentNode.cloneNode(true)
      const line = graph.querySelector('path')
      line.removeAttribute('id')
      line.dataset.graph = action
      line.setAttribute('d',$(key).getAttribute('d') || '')
      tile.append(readout,graph)
    } else tile.append(icon(action === 'setup' ? 'plus' : action === 'macro' ? 'play' : action))
    tile.append(elem('span',label))
    const sub = {github:'Checking…',codex:'Checking…',gpu:'Measuring…',music:$('title').textContent,mixer:$('device').textContent,setup:'Set up',timer:$('timerLabel').textContent,
      bell:$('bell').dataset.count ? $('bell').dataset.count+' active' : 'View inbox'}
    if (sub[action]) tile.append(elem('small',sub[action]))
    if (!item.alternate) {
      tile.dataset.size = item.size || ''
      return tile
    }
    const stack = elem('div',null,'stack')
    stack.dataset.size = item.size || ''
    const flip = button(alternate ? '2/2' : '1/2',() => {
      if (alternate) flipped.delete(item)
      else flipped.add(item)
      render()
      $('deck').children[i].querySelector('.flip').focus({preventScroll:true})
    })
    flip.className = 'flip'
    flip.setAttribute('aria-label','Show '+(alternate ? item.label : local[item.alternate]))
    stack.append(tile,flip)
    return stack
  }))
  observeWidgets()
}
$('profiles').onchange = () => pickProfile(+$('profiles').value)
$('edit').prepend(icon('edit'))
$('edit').onclick = () => edit(0)
$('cancel').onclick = () => send('cancel')
$('modal').addEventListener('close',() => {
  draft = null
  saving = false
  $('modal').classList.remove('editor')
  undo = null
  follow()
})
function edit(index) {
  if (!state || !$('running').hidden) return
  draft = structuredClone(state.profiles)
  undo = null
  cursor = active
  selection = index
  openPanel('editor','Edit profiles')
  $('modal').classList.add('editor')
  editor()
}
function row(...children) {
  const r = elem('div',null,'row')
  r.append(...children)
  return r
}
function move(list,i,j) {
  list.splice(j,0,...list.splice(i,1))
  return j
}
function editor() {
  const p = draft[cursor]
  const tiles = p.tiles
  const t = tiles[selection]
  const root = $('details')
  function pick(i) { cursor = i; selection = 0; editor() }
  const sel = picker(draft.map(v => v.name),cursor,'Editing profile',v => pick(+v))
  const name = field(p.name,'Profile name',32,v => {
    p.name = v
    sel.options[cursor].text = v
  })
  const add = picker({'':'Add profile…',...Object.fromEntries(Object.keys(starters).map(k=>[k,k]))},'','Add profile',key => {
    if (!key) return
    draft.push({name:key,accent:'mint',tiles:starters[key].map(v =>
      local[v] ? {action:v,label:local[v]} : {label:v,action:'setup'})})
    pick(draft.length-1)
  })
  add.disabled = draft.length >= 12
  const profileActions = row(
    button('Earlier',() => pick(move(draft,cursor,cursor-1)),!cursor),
    button('Later',() => pick(move(draft,cursor,cursor+1)),cursor===draft.length-1),
    button('Duplicate',() => {
      draft.push({...structuredClone(p),id:undefined,name:p.name.slice(0,27)+' copy'})
      pick(draft.length-1)
    },add.disabled),
    button('Delete profile',() => {
      if (confirm('Delete this profile from the draft?')) { draft.splice(cursor,1); pick(0) }
    },draft.length===1))
  const grid = elem('div',null,'layout')
  const reorder = (i,j) => { selection = move(tiles,i,j); editor() }
  let drag
  tiles.forEach((item,i) => {
    const b = button(item.label,() => { selection=i; editor() })
    b.dataset.size = item.size || ''
    b.draggable = true
    b.ondragstart = e => { drag=i; e.dataTransfer.setData('text/plain',String(i)) }
    b.ondragover = e => e.preventDefault()
    b.ondrop = e => { e.preventDefault(); if (Number.isInteger(drag)) reorder(drag,i) }
    b.setAttribute('aria-pressed',selection===i)
    grid.append(b)
  })
  const tileActions = row(
    button('Move left',() => reorder(selection,selection-1),selection===0),
    button('Move right',() => reorder(selection,selection+1),selection===tiles.length-1),
    button('Add tile',() => { selection=tiles.push({label:'New button',action:'setup'})-1; editor() },tiles.length>=16),
    button('Remove tile',() => { tiles.splice(selection,1); selection=0; editor() },tiles.length===1))
  const size = picker(sizes,t.size || '','Tile size',value => {
    undo = {item:t,size:t.size,alternate:t.alternate}
    t.size = value || null
    editor()
  })
  const views = Object.fromEntries(widgets.filter(key => key !== t.action).map(key => [key,'Stack with '+local[key]]))
  const other = picker({'':'Single widget',...views},t.alternate || '','Second widget',value => {
    undo = {item:t,size:t.size,alternate:t.alternate}
    t.alternate = value || null
    editor()
  })
  other.hidden = !widgets.includes(t.action)
  const restore = button('Undo size or stack',() => {
    t.size = undo.size
    t.alternate = undo.alternate
    undo = null
    editor()
  },undo?.item !== t)
  const approved = {...builtin,...state.catalog}
  const label = field(t.label,'Tile label',36,v => { t.label=v; grid.children[selection].textContent=v })
  const actions = picker({setup:'Set up later',...approved,...local,macro:'Custom routine'},t.action,'Tile action',v => {
    t.action = v
    t.alternate = null
    undo = null
    t.steps = v === 'macro' ? [{action:'wait',value:1}] : null
    editor()
  })
  root.replaceChildren(row(sel,add),row(name,picker(colors,p.accent,'Accent',v => p.accent=v)),profileActions,
    elem('h3','Tile layout'),grid,row(size,other,restore),tileActions,elem('h3','Label and action'),row(label,actions))
  if (t.steps) {
    root.append(elem('small','Up to 8 steps and 30 seconds. Volume in percent, waits in seconds.'))
    t.steps.forEach((step,i) => {
      const type = picker({...approved,wait:'Wait (seconds)',volume:'Set volume (%)'},step.action,'Step '+(i+1),v => {
        step.action=v; step.value=v==='wait'?1:0; editor()
      })
      const r = row(elem('b',String(i+1)),type)
      if (['wait','volume'].includes(step.action)) {
        const num = field(step.value,'Step value',3,v => step.value=+v)
        num.type='number'
        num.min = step.action==='wait'?1:0
        num.max = step.action==='wait'?30:100
        r.append(num)
      }
      r.append(button('Remove',() => { t.steps.splice(i,1); editor() },t.steps.length===1))
      root.append(r)
    })
    root.append(button('Add step',() => { t.steps.push({action:'wait',value:1}); editor() },t.steps.length===8))
  }
  const error = elem('p')
  error.id = 'saveError'
  error.setAttribute('role','alert')
  const save = button('Save layout',() => {
    const payload = {profiles:draft,revision:state.revision}
    if (new TextEncoder().encode(JSON.stringify(payload)).length > 16100) {
      error.textContent = 'Layout too large. Remove a few tiles.'
      return
    }
    saving = save.disabled = true
    send('save',payload)
  })
  save.className = 'primary'
  root.append(elem('small','Add trusted apps, folders, links and shortcuts in Approved actions on the PC.'),error,row(button('Cancel',()=>$('modal').close()),save))
}

export function deckUpdate(d) {
  if (d.layout) {
    state = d.layout
    if (saving) { active=cursor; $('modal').close() }
    if (!state.automatic) pin(false)
    active = Math.min(active,state.profiles.length-1)
    render()
  }
  if (d.error && saving && draft) {
    saving = false
    editor()
    $('saveError').textContent = 'Save failed. Check unique profile names, labels and routine limits.'
  }
  if (d.progress) {
    $('running').hidden = false
    $('progress').textContent = d.progress
  }
  if (d.completed) notice(d.completed)
  if ('match' in d) { match = d.match; follow() }
  if (d.finished) { $('running').hidden = true; follow() }
}
export function clearDeck() {
  state = draft = match = undo = null
  touching = false
  pin(false)
  $('deck').replaceChildren()
  $('profiles').replaceChildren()
  $('running').hidden = true
  $('progress').textContent = ''
}
