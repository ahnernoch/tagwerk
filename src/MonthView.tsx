import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { LOCALE, t } from './i18n'
import { addDays, fmtTime, isoWeek, sameDay, startOfDay, startOfWeek, weekdays } from './date'
import { layoutBars } from './lanes'
import type { CalEvent, State } from './store'
import type { Ctx } from './CalendarView'

type Props = {
  cursor: number
  state: State
  onOpen: (ev: CalEvent) => void
  onNew: (day: number) => void
  onDay: (day: number) => void
  onMove: (ev: CalEvent, days: number) => void
  onContext: (x: number, y: number, what: Ctx) => void
  /** Mausrad: Monat vor/zurück */
  onStep: (dir: number) => void
}

export const monthGrid = (cursor: number) => {
  const first = new Date(cursor)
  first.setDate(1)
  const start = startOfWeek(first.getTime())
  return { first, days: Array.from({ length: 42 }, (_, i) => addDays(start, i)) }
}

const LANE = 21 // Höhe einer Spur in px
const HEAD = 26 // Platz für die Tageszahl

const dayAt = (x: number, y: number) => {
  const el = document.elementFromPoint(x, y)?.closest('[data-mday]') as HTMLElement | null
  return el ? Number(el.dataset.mday) : null
}
/** Tage zwischen zwei Tagesanfängen (sommerzeitfest) */
const dayDiff = (a: number, b: number) => Math.round((startOfDay(b) - startOfDay(a)) / 86400000)

export default function MonthView({ cursor, state, onOpen, onNew, onDay, onMove, onContext, onStep }: Props) {
  const { first, days } = monthGrid(cursor)
  const weeks = [0, 1, 2, 3, 4, 5].map((w) => days.slice(w * 7, w * 7 + 7))
  const cal = new Map(state.calendars.map((c) => [c.id, c]))
  const shown = state.events.filter((e) => cal.get(e.calendarId)?.visible)
  const now = Date.now()
  const [drag, setDrag] = useState<{ ev: CalEvent; from: number; over: number | null; moved: boolean; x: number; y: number } | null>(null)
  const ref = useRef(drag)
  ref.current = drag

  // wie viele Spuren passen in eine Wochenzeile?
  const gridRef = useRef<HTMLDivElement>(null)
  const [lanes, setLanes] = useState(4)
  useLayoutEffect(() => {
    const el = gridRef.current
    if (!el) return
    const ro = new ResizeObserver(() => setLanes(Math.max(1, Math.floor((el.clientHeight / 6 - HEAD - 4) / LANE))))
    ro.observe(el)
    return () => ro.disconnect()
  }, [])

  const wheel = useRef({ acc: 0, lock: 0 })
  const onWheel = (e: React.WheelEvent) => {
    const w = wheel.current
    if (drag || Date.now() < w.lock) return
    w.acc += e.deltaMode === 1 ? e.deltaY * 40 : e.deltaY
    if (Math.abs(w.acc) < 50) return
    onStep(w.acc > 0 ? 1 : -1)
    w.acc = 0
    w.lock = Date.now() + 280
  }

  useEffect(() => {
    if (!drag) return
    const move = (e: PointerEvent) => {
      const d = ref.current
      if (!d) return
      const moved = d.moved || Math.hypot(e.clientX - d.x, e.clientY - d.y) > 5
      setDrag({ ...d, moved, over: moved ? dayAt(e.clientX, e.clientY) : null })
    }
    const up = () => {
      const d = ref.current
      setDrag(null)
      if (!d) return
      if (!d.moved) return onOpen(d.ev)
      if (d.over != null && d.over !== d.from) onMove(d.ev, dayDiff(d.from, d.over))
    }
    window.addEventListener('pointermove', move)
    window.addEventListener('pointerup', up)
    return () => {
      window.removeEventListener('pointermove', move)
      window.removeEventListener('pointerup', up)
    }
  }, [drag !== null]) // eslint-disable-line react-hooks/exhaustive-deps

  // Vorschau beim Ziehen: Termin um die Tagesdifferenz verschoben
  const shift = drag?.moved && drag.over != null && drag.over !== drag.from ? dayDiff(drag.from, drag.over) : 0
  const ghost = drag && shift ? { ...drag.ev, id: drag.ev.id + '#ghost', ghost: true, start: addDays(drag.ev.start, shift), end: addDays(drag.ev.end, shift) } : null
  // die Vorschau nimmt beim Ziehen eine eigene Spur ein, vorhandene Termine rücken nach unten
  const items: (CalEvent & { ghost?: boolean })[] = ghost ? [...shown, ghost] : shown

  return (
    <div className={'month' + (drag?.moved ? ' is-drag' : '')} onWheel={onWheel}>
      <div className="month-head">
        {weekdays().map((d) => <div key={d}>{d}</div>)}
      </div>
      <div className="month-grid" ref={gridRef}>
        {weeks.map((wk) => {
          const all = layoutBars(items, wk)
          const ghostBar = all.find((b) => b.item.ghost)
          const bars = all.filter((b) => !b.item.ghost)
          const over = all.some((b) => b.lane >= lanes)
          const maxLane = over ? lanes - 1 : lanes // letzte Spur für „+n weitere“
          const hidden = wk.map((_, i) => bars.filter((b) => b.lane >= maxLane && b.col <= i && b.col + b.span > i).length)
          return (
            <div key={wk[0]} className="m-week">
              {wk.map((day) => (
                <div
                  key={day}
                  data-mday={day}
                  className={'m-cell' + (new Date(day).getMonth() !== first.getMonth() ? ' other' : '')}
                  onDoubleClick={() => onNew(day)}
                  onContextMenu={(e) => { e.preventDefault(); onContext(e.clientX, e.clientY, { day }) }}
                >
                  {state.settings.weekNumbers && new Date(day).getDay() === 1 && <span className="kw m-kw">{t('KW')} {isoWeek(day)}</span>}
                  <button className={'m-num' + (sameDay(day, now) ? ' today' : '')} onClick={() => onDay(day)}>
                    {new Date(day).getDate() === 1 ? new Date(day).toLocaleDateString(LOCALE, { day: 'numeric', month: 'short' }) : new Date(day).getDate()}
                  </button>
                </div>
              ))}
              <div className="m-layer">
                {bars.filter((b) => b.lane < maxLane).map((b) => {
                  const e = b.item
                  const c = cal.get(e.calendarId)
                  const fixed = c?.readOnly || e.remote?.recurring
                  const bar = e.allDay || b.span > 1 || b.contL || b.contR
                  return (
                    <div
                      key={e.id}
                      className={'m-ev' + (bar ? ' all' : '') + (b.contL ? ' cont-l' : '') + (b.contR ? ' cont-r' : '') + (e.end < now ? ' past' : '') +
                        (drag?.moved && drag.ev.id === e.id ? ' dragging' : '')}
                      style={{ ['--c' as string]: c?.color, gridColumn: `${b.col + 1} / span ${b.span}`, gridRow: b.lane + 1 }}
                      title={e.title + (e.location ? ' · ' + e.location : '')}
                      onDoubleClick={(x) => x.stopPropagation()}
                      onContextMenu={(x) => { x.preventDefault(); x.stopPropagation(); onContext(x.clientX, x.clientY, { ev: e }) }}
                      onPointerDown={(p) => {
                        if (p.button !== 0) return
                        p.stopPropagation()
                        if (fixed) return onOpen(e)
                        // Tag unter dem Zeiger = Ausgangspunkt
                        const r = (p.currentTarget.parentElement as HTMLElement).getBoundingClientRect()
                        const i = Math.min(6, Math.max(0, Math.floor(((p.clientX - r.left) / r.width) * 7)))
                        setDrag({ ev: e, from: wk[i], over: null, moved: false, x: p.clientX, y: p.clientY })
                      }}
                    >
                      {!bar && <span className="m-dot" />}
                      {!e.allDay && !b.contL && <span className="m-time">{fmtTime(e.start)}</span>}
                      <span className="m-title">{e.title}</span>
                    </div>
                  )
                })}
                {over && hidden.map((n, i) => n > 0 && (
                  <button key={'more' + i} className="m-more" style={{ gridColumn: i + 1, gridRow: maxLane + 1 }} onClick={() => onDay(wk[i])}>
                    {t('+{n} weitere', { n })}
                  </button>
                ))}
                {ghostBar && ghost && (
                  <div className={'m-ev ghost' + (ghost.allDay || ghostBar.span > 1 ? ' all' : '') + (ghostBar.contL ? ' cont-l' : '') + (ghostBar.contR ? ' cont-r' : '')}
                    style={{ ['--c' as string]: cal.get(ghost.calendarId)?.color, gridColumn: `${ghostBar.col + 1} / span ${ghostBar.span}`, gridRow: Math.min(ghostBar.lane, Math.max(0, maxLane - 1)) + 1 }}>
                    {!ghost.allDay && ghostBar.span === 1 && <span className="m-dot" />}
                    {!ghost.allDay && !ghostBar.contL && <span className="m-time">{fmtTime(ghost.start)}</span>}
                    <span className="m-title">{ghost.title}</span>
                  </div>
                )}
              </div>
            </div>
          )
        })}
      </div>
    </div>
  )
}
