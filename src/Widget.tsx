import { useEffect, useRef, useState } from 'react'
import { addDays, DAY, fmtTime, startOfDay } from './date'
import { desktop } from './desktop'
import { LOCALE, t } from './i18n'

type Ev = { id: string; title: string; start: number; end: number; allDay: boolean; calendarUrl: string }
type Cal = { url: string; name: string; color: string }

type LocalCal = { id: string; visible: boolean; colorOverride?: string }
function localCalendars(): LocalCal[] {
  try {
    return JSON.parse(localStorage.getItem('tagwerk-kalender-v2') ?? '{}').calendars ?? []
  } catch {
    return []
  }
}

function rel(start: number, end: number, now: number) {
  if (start <= now && end > now) return t('jetzt')
  const m = Math.round((start - now) / 60000)
  if (m < 60) return t('in {x}', { x: m + ' min' })
  if (m < 180) return t('in {x}', { x: `${Math.floor(m / 60)} h ${m % 60 ? (m % 60) + ' min' : ''}` })
  return ''
}

/** Kleines Desktop-Widget: die nächsten Termine */
export default function Widget() {
  const [events, setEvents] = useState<Ev[]>([])
  const [cals, setCals] = useState<Map<string, Cal>>(new Map())
  const [err, setErr] = useState('')
  const [now, setNow] = useState(Date.now())
  const list = useRef<HTMLDivElement>(null)

  // Mausrad: immer um einen ganzen Termin weiter (Überschrift + erster Termin zählen zusammen)
  useEffect(() => {
    const el = list.current
    if (!el) return
    let lock = 0
    const wheel = (e: WheelEvent) => {
      e.preventDefault()
      if (Date.now() < lock || Math.abs(e.deltaY) < 1) return
      lock = Date.now() + 120
      const raw = [...el.querySelectorAll<HTMLElement>('[data-stop]')].map((x) => x.offsetTop)
      const stops = raw.map((t) => t - (raw[0] ?? 0)) // erster Eintrag = ganz oben
      const cur = el.scrollTop
      const next = e.deltaY > 0 ? stops.find((t) => t > cur + 2) : [...stops].reverse().find((t) => t < cur - 2)
      el.scrollTo({ top: next ?? (e.deltaY > 0 ? el.scrollHeight : 0), behavior: 'smooth' })
    }
    el.addEventListener('wheel', wheel, { passive: false })
    return () => el.removeEventListener('wheel', wheel)
  }, [])

  useEffect(() => {
    const load = async () => {
      try {
        const st = await (await fetch('/api/status')).json()
        if (!st.configured) return setErr(t('Im Kalender unter ⚙ ein Konto verbinden'))
        const c: Cal[] = await (await fetch('/api/calendars')).json()
        const from = startOfDay(Date.now()), to = addDays(from, 7)
        const evs: Ev[] = await (await fetch(`/api/events?from=${from}&to=${to}`)).json()
        if (!Array.isArray(evs)) throw new Error()
        setCals(new Map(c.map((x) => [x.url, x])))
        setEvents(evs)
        setErr('')
      } catch {
        setErr(t('Keine Verbindung zu iCloud'))
      }
    }
    load()
    const i = setInterval(load, 120_000)
    const tick = setInterval(() => setNow(Date.now()), 30_000)
    window.addEventListener('focus', load)
    return () => { clearInterval(i); clearInterval(tick); window.removeEventListener('focus', load) }
  }, [])

  const local = localCalendars()
  const hidden = new Set(local.filter((c) => !c.visible).map((c) => c.id.slice(5)))
  const override = new Map(local.filter((c) => c.colorOverride).map((c) => [c.id.slice(5), c.colorOverride!]))
  const today = startOfDay(now)
  const upcoming = events
    .filter((e) => !hidden.has(e.calendarUrl) && e.end > now)
    .sort((a, b) => Number(b.allDay) - Number(a.allDay) || a.start - b.start)
    .sort((a, b) => startOfDay(Math.max(a.start, now)) - startOfDay(Math.max(b.start, now)))
    .slice(0, 12)

  const groups: [string, Ev[]][] = []
  for (const e of upcoming) {
    const d = startOfDay(Math.max(e.start, today))
    const label = d === today ? t('Heute') : d === today + DAY || d === addDays(today, 1) ? t('Morgen')
      : new Date(d).toLocaleDateString(LOCALE, { weekday: 'long', day: 'numeric', month: 'short' })
    const g = groups.find((x) => x[0] === label)
    if (g) g[1].push(e)
    else groups.push([label, [e]])
  }

  return (
    <div className="widget">
      <div className="w-head">
        <div>
          <div className="w-day">{new Date(now).toLocaleDateString(LOCALE, { weekday: 'long' })}</div>
          <div className="w-date">{new Date(now).toLocaleDateString(LOCALE, { day: 'numeric', month: 'long' })}</div>
        </div>
        <div className="w-btns">
          <button onClick={() => desktop?.openMain()} title={t('Kalender öffnen')}>↗</button>
          <button onClick={() => desktop?.hideWidget()} title={t('Widget ausblenden')}>✕</button>
        </div>
      </div>
      <div className="w-list" ref={list}>
        {err && <div className="w-empty">{err}</div>}
        {!err && !groups.length && <div className="w-empty">{t('Keine Termine in den nächsten 7 Tagen 🎉')}</div>}
        {groups.map(([label, evs]) => (
          <div key={label}>
            <div className="w-group" data-stop>{label}</div>
            {evs.map((e, i) => {
              const r = e.allDay ? '' : rel(e.start, e.end, now)
              return (
                <div key={e.id} data-stop={i > 0 ? '' : undefined} className={'w-ev' + (r === t('jetzt') ? ' now' : '')} onClick={() => desktop?.openMain(e.start)}
                  style={{ ['--c' as string]: override.get(e.calendarUrl) ?? cals.get(e.calendarUrl)?.color ?? '#3d5afe' }}>
                  <div className="w-bar" />
                  <div className="w-body">
                    <div className="w-title">{e.title}</div>
                    <div className="w-time">
                      {e.allDay ? t('ganztägig') : `${fmtTime(e.start)} – ${fmtTime(e.end)}`}
                      {r && <span className="w-rel">{r}</span>}
                    </div>
                  </div>
                </div>
              )
            })}
          </div>
        ))}
      </div>
    </div>
  )
}
