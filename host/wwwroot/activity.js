import {$} from './app.js'
import {elem} from './dashboard.js'

const summary = {github:'Checking…',codex:'Checking…'}
const clock = new Intl.DateTimeFormat(undefined,{hour:'numeric',minute:'2-digit'})
const time = seconds => clock.format(seconds*1000)
const title = s => s[0].toUpperCase()+s.slice(1)

export function tiles() {
  for (const key of Object.keys(summary)) {
    for (const el of document.querySelectorAll('[data-action='+key+'] small')) el.textContent = summary[key]
  }
}

export function clear() {
  for (const key of Object.keys(summary)) {
    summary[key] = 'Checking…'
    $(key).lastElementChild.replaceChildren(elem('p',summary[key]))
  }
  tiles()
}

function line(name,status,warning=false) {
  const row = elem('div',null,'signal')
  const tone = warning || ['failure','timed out','Interrupted','Waiting for attention'].includes(status) ? 'warn' :
    ['success','Finished','Running'].includes(status) ? 'good' : ''
  row.append(elem('b',name),elem('span',status ? title(status) : 'Unavailable',tone))
  return row
}

function repository({name,build,reviews}) {
  const item = elem('article')
  item.append(line(name,build.status,!!build.error))
  if (build.detail) item.append(elem('small',build.detail))
  if (reviews?.status) item.append(elem('p',[reviews.status,reviews.detail].filter(Boolean).join(' · ')))
  const errors = [...new Set([build.error,reviews?.error].filter(Boolean))]
  const checked = [build.checked,reviews?.checked].filter(Boolean)
  if (errors.length) item.append(elem('small',(checked.length ? 'Stale · ' : '')+errors.join(' · '),'warn'))
  if (checked.length) item.append(elem('small','Checked '+time(Math.min(...checked))))
  return item
}

export function update(data) {
  const git = $('github').lastElementChild
  if (data.githubError) {
    summary.github = 'Unavailable'
    git.replaceChildren(elem('p','GitHub unavailable. Reopen Activity to retry.'))
  }
  if (data.github) {
    const rows = data.github
    git.replaceChildren(...rows.map(repository))
    if (!rows.length) git.append(elem('p','Choose repositories in the PC tray under Coding activity.'))
    else if (!rows[0].reviews) git.append(elem('small','Add a read-only token on the PC for review requests.'))
    const failures = rows.filter(r=>['failure','timed out'].includes(r.build.status)).length
    const reviews = rows.reduce((sum,r)=>sum+(r.reviews?.count ?? 0),0)
    summary.github = !rows.length ? 'Set up on PC' :
      rows.some(r=>r.build.error || r.reviews?.error) ? 'Check status' :
      failures ? failures+' failed' : reviews ? reviews+' to review' :
      rows.length===1 ? title(rows[0].build.status) : rows.length+' repositories'
  }
  if (data.codex) {
    const {enabled,unavailable,sessions} = data.codex
    const list = $('codex').lastElementChild
    list.replaceChildren()
    if (!enabled || unavailable || !sessions.length) {
      summary.codex = !enabled ? 'Set up on PC' : unavailable ? 'Unavailable' : 'Unknown'
      list.append(elem('p',!enabled ? 'Enable Codex in the PC tray under Coding activity, then review the hooks in Codex.' :
        unavailable ? 'Codex listener unavailable. Restart Command Center on the PC.' :
        'Unknown · Waiting for a local Codex event.'))
    } else {
      summary.codex = sessions.find(s=>s.status==='Waiting for attention')?.status ?? sessions[0].status
      for (const s of sessions) {
        const item = elem('article')
        item.append(line('Session '+s.alias,s.status),elem('small','Last event '+time(s.at/1000)))
        list.append(item)
      }
    }
  }
  tiles()
}
