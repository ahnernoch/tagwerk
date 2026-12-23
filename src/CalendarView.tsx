import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { t } from './i18n'
import { DAY, fmtDay, fmtTime, HOUR, MIN, sameDay, snap } from './date'
import { isoWeek } from './date'
import { layoutBars } from './lanes'
import type { CalEvent, State } from './store'

export const HOUR_PX = 48

/** Was unter einem Rechtsklick liegt */
export type Ctx = { time: number } | { day: number } | { ev: CalEvent }

/** Zeitpunkt unter einer Bildschirmkoordinate (für Drag & Drop aus der Aufgabenliste). */
export function timeAtPoint(x: number, y: number): number | null {
  const el = document.elementFromPoint(x, y)?.closest('[data-day]') as HTMLElement | null
  if (!el) return null
  const rect = el.getBoundingClientRect()
  const day = Number(el.dataset.day)
  return day + ((y - rect.top) / HOUR_PX) * HOUR
}

type Drag =
  | { mode: 'create'; anchor: number; cur: number; moved: boolean }
  | { mode: 'move' | 'resize'; ev: CalEvent; grabOffset: number; start: number; end: number; moved: boolean; x0: number; y0: number }

type Props = {
  days: number[]
  state: State
  onCreate: (start: number, end: number) => void
  onCreateAllDay: (day: number) => void
  onContext: (x: number, y: number, what: Ctx) => void
  onUpdate: (ev: CalEvent) => void
  onOpen: (ev: CalEvent) => void
  dropPreview: { start: number; end: number } | null
  /** im Seitenfenster geöffneter Termin */
  selectedId?: string
}

function layoutDay(events: CalEvent[]) {
  const sorted = [...events].sort((a, b) => a.start - b.start || b.end - a.end)
  const res = new Map<string, { col: number; cols: number }>()
  let group: CalEvent[] = []
  let groupEnd = 0
  const flush = () => {
    const colsEnd: number[] = []
    const assign: [CalEvent, number][] = []
    for (const e of group) {
      let c = colsEnd.findIndex((end) => end <= e.start)
      if (c < 0) { c = colsEnd.length; colsEnd.push(0) }
      colsEnd[c] = e.end
      assign.push([e, c])
    }
    for (const [e, c] of assign) res.set(e.id, { col: c, cols: colsEnd.length })
    group = []
  }
  for (const e of sorted) {
    if (group.length && e.start >= groupEnd) flush()
    group.push(e)
    groupEnd = Math.max(groupEnd, e.end)
  }
  flush()
  return res
}

export default function CalendarView({ days, state, onCreate, onCreateAllDay, onContext, onUpdate, onOpen, dropPreview, selectedId }: Props) {
  const scrollRef = useRef<HTMLDivElement>(null)
  const [drag, setDrag] = useState<Drag | null>(null)
  const [now, setNow] = useState(Date.now())
  const dragRef = useRef<Drag | null>(null)
  dragRef.current = drag

  useEffect(() => {
    const i = setInterval(() => setNow(Date.now()), 30_000)
    return () => clearInterval(i)
  }, [])

  useLayoutEffect(() => {
    const el = scrollRef.current
    if (el) el.scrollTop = Math.max(0, (new Date().getHours() - 1.5) * HOUR_PX)
  }, [])

  const calMap = useMemo(() => new Map(state.calendars.map((c) => [c.id, c])), [state.calendars])
  const shown = state.events.filter((e) => calMap.get(e.calendarId)?.visible)
  const visible = shown.filter((e) => !e.allDay)
  const allDay = shown.filter((e) => e.allDay)

  // Globale Pointer-Listener während eines Drags
  useEffect(() => {
    if (!drag) return
    const move = (e: PointerEvent) => {
      const d = dragRef.current
      if (!d) return
      const t = timeAtPoint(e.clientX, e.clientY)
      if (d.mode === 'create') {
        if (t == null) return
        setDrag({ ...d, cur: snap(t), moved: true })
      } else {
        if (d.ev.remote?.recurring || calMap.get(d.ev.calendarId)?.readOnly) return // Serien/Abos nicht per Ziehen ändern
        const moved = d.moved || Math.abs(e.clientX - d.x0) + Math.abs(e.clientY - d.y0) > 4
        if (!moved || t == null) return
        if (d.mode === 'move') {
          const len = d.ev.end - d.ev.start
          const s = snap(t - d.grabOffset)
          setDrag({ ...d, start: s, end: s + len, moved })
        } else {
          setDrag({ ...d, end: Math.max(d.start + 15 * MIN, snap(t)), moved })
        }
      }
    }
    const up = () => {
      const d = dragRef.current
      setDrag(null)
      if (!d) return
      if (d.mode === 'create') {
        let [s, e] = [Math.min(d.anchor, d.cur), Math.max(d.anchor, d.cur)]
        if (e - s < 15 * MIN) { s = d.anchor; e = d.anchor + 60 * MIN }
        onCreate(s, e)
      } else if (!d.moved) onOpen(d.ev)
      else onUpdate({ ...d.ev, start: d.start, end: d.end })
    }
    window.addEventListener('pointermove', move)
    window.addEventListener('pointerup', up)
    return () => {
      window.removeEventListener('pointermove', move)
      window.removeEventListener('pointerup', up)
    }
  }, [drag !== null]) // eslint-disable-line react-hooks/exhaustive-deps

  const bgDown = (e: React.PointerEvent, day: number) => {
    if (e.button !== 0) return // Rechtsklick → Kontextmenü
    const rect = (e.currentTarget as HTMLElement).getBoundingClientRect()
    const t = snap(day + ((e.clientY - rect.top) / HOUR_PX) * HOUR - 7 * MIN)
    if (e.pointerType === 'touch') {
      onCreate(t, t + HOUR) // Antippen auf dem Handy: 1-h-Termin
      return
    }
    e.preventDefault()
    setDrag({ mode: 'create', anchor: t, cur: t, moved: false })
  }

  const evDown = (e: React.PointerEvent, ev: CalEvent, mode: 'move' | 'resize') => {
    if (e.button !== 0) return
    e.stopPropagation()
    e.preventDefault()
    const t = timeAtPoint(e.clientX, e.clientY) ?? ev.start
    setDrag({ mode, ev, grabOffset: t - ev.start, start: ev.start, end: ev.end, moved: false, x0: e.clientX, y0: e.clientY })
  }

  const hours = Array.from({ length: 24 }, (_, i) => i)
  const workStart = state.settings.workStart
  const workEnd = state.settings.workEnd

  const allBars = layoutBars(allDay, days)
  const allLanes = Math.max(1, ...allBars.map((b) => b.lane + 1))
  return (
    <div className="cal">
      <div className="cal-head" style={{ gridTemplateColumns: `52px repeat(${days.length}, 1fr)` }}>
        <div className="kw cal-kw">{state.settings.weekNumbers ? t('KW') + ' ' + isoWeek(days[0]) : ''}</div>
        {days.map((d) => (
          <div key={d} className={'cal-dayname' + (sameDay(d, now) ? ' today' : '')}>
            {fmtDay(d)}
          </div>
        ))}
      </div>
      {(
        <div className="cal-allday" style={{ gridTemplateColumns: `52px repeat(${days.length}, 1fr)` }}>
          <div className="cal-allday-label" style={{ gridRow: `1 / span ${allLanes}` }}>{t('ganzt.')}</div>
          {days.map((d, i) => (
            <div key={d} className="cal-allday-col" style={{ gridColumn: i + 2, gridRow: `1 / span ${allLanes}` }} title={t('Doppelklick: ganztägiger Termin')}
              onDoubleClick={() => onCreateAllDay(d)}
              onContextMenu={(e) => { e.preventDefault(); onContext(e.clientX, e.clientY, { day: d }) }} />
          ))}
          {allBars.map((b) => (
            <div key={b.item.id} className={'ev-allday' + (b.contL ? ' cont-l' : '') + (b.contR ? ' cont-r' : '') + (b.item.id === selectedId ? ' ev-sel' : '')}
              style={{ ['--c' as string]: calMap.get(b.item.calendarId)?.color, gridColumn: `${b.col + 2} / span ${b.span}`, gridRow: b.lane + 1 }}
              title={b.item.title}
              onClick={() => onOpen(b.item)}
              onDoubleClick={(x) => x.stopPropagation()}
              onContextMenu={(x) => { x.preventDefault(); x.stopPropagation(); onContext(x.clientX, x.clientY, { ev: b.item }) }}>
              {b.item.title}
            </div>
          ))}
        </div>
      )}
      <div className="cal-scroll" ref={scrollRef}>
        <div className="cal-grid" style={{ gridTemplateColumns: `52px repeat(${days.length}, 1fr)`, height: 24 * HOUR_PX }}>
          <div className="cal-hours">
            {hours.map((h) => (
              <div key={h} className="cal-hour-label" style={{ top: h * HOUR_PX }}>
                {h ? `${String(h).padStart(2, '0')}:00` : ''}
              </div>
            ))}
          </div>
          {days.map((day) => {
            const dayEnd = day + DAY
            let evs = visible.filter((e) => e.end > day && e.start < dayEnd)
            if (drag && drag.mode !== 'create' && drag.moved) evs = evs.filter((e) => e.id !== drag.ev.id)
            const lay = layoutDay(evs)
            const ghost =
              drag?.mode === 'create' && drag.moved && sameDay(drag.anchor, day)
                ? { start: Math.min(drag.anchor, drag.cur), end: Math.max(drag.anchor, drag.cur) }
                : drag && drag.mode !== 'create' && drag.moved && drag.end > day && drag.start < dayEnd
                  ? { start: drag.start, end: drag.end, ev: drag.ev }
                  : dropPreview && sameDay(dropPreview.start, day)
                    ? dropPreview
                    : null
            return (
              <div key={day} className="cal-col" data-day={day} onPointerDown={(e) => bgDown(e, day)}
                onContextMenu={(e) => {
                  e.preventDefault()
                  const rect = e.currentTarget.getBoundingClientRect()
                  const t = day + Math.floor(((e.clientY - rect.top) / HOUR_PX) * 4) * 15 * MIN
                  onContext(e.clientX, e.clientY, { time: t })
                }}>
                <div className="cal-off" style={{ top: 0, height: workStart * HOUR_PX }} />
                <div className="cal-off" style={{ top: workEnd * HOUR_PX, bottom: 0 }} />
                {hours.map((h) => (
                  <div key={h} className="cal-line" style={{ top: h * HOUR_PX }} />
                ))}
                {evs.map((ev) => {
                  const cal = calMap.get(ev.calendarId)!
                  const s = Math.max(ev.start, day), en = Math.min(ev.end, dayEnd)
                  const { col, cols } = lay.get(ev.id)!
                  const h = ((en - s) / HOUR) * HOUR_PX
                  return (
                    <div
                      key={ev.id}
                      className={'ev' + (ev.remote?.recurring ? ' ev-rec' : '') + (ev.end < now ? ' ev-past' : '') + (ev.id === selectedId ? ' ev-sel' : '')}
                      style={{
                        top: ((s - day) / HOUR) * HOUR_PX,
                        height: Math.max(h - 2, 14),
                        left: `calc(${(col / cols) * 100}% + 2px)`,
                        width: `calc(${100 / cols}% - 4px)`,
                        ['--c' as string]: cal.color,
                      }}
                      onPointerDown={(e) => evDown(e, ev, 'move')}
                      onContextMenu={(e) => { e.preventDefault(); e.stopPropagation(); onContext(e.clientX, e.clientY, { ev }) }}
                    >
                      <div className="ev-title">{ev.title}</div>
                      {h > 30 && <div className="ev-time">{fmtTime(ev.start)} – {fmtTime(ev.end)}</div>}
                      {h > 48 && ev.location && <div className="ev-time ev-loc">📍 {ev.location}</div>}
                      {!ev.remote?.recurring && !cal.readOnly && <div className="ev-resize" onPointerDown={(e) => evDown(e, ev, 'resize')} />}
                    </div>
                  )
                })}
                {ghost && (
                  <div
                    className="ev ev-ghost"
                    style={{
                      top: ((Math.max(ghost.start, day) - day) / HOUR) * HOUR_PX,
                      height: Math.max(((Math.min(ghost.end, dayEnd) - Math.max(ghost.start, day)) / HOUR) * HOUR_PX - 2, 14),
                      left: 2,
                      right: 2,
                      ['--c' as string]: 'ev' in ghost && ghost.ev ? calMap.get(ghost.ev.calendarId)?.color : '#4f6bed',
                    }}
                  >
                    <div className="ev-title">{'ev' in ghost && ghost.ev ? ghost.ev.title : t('Neu')}</div>
                    <div className="ev-time">{fmtTime(ghost.start)} – {fmtTime(ghost.end)}</div>
                  </div>
                )}
                {sameDay(day, now) && <div className="cal-now" style={{ top: ((now - day) / HOUR) * HOUR_PX }} />}
              </div>
            )
          })}
        </div>
      </div>
    </div>
  )
}
