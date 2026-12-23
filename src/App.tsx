import { useEffect, useMemo, useState } from 'react'
import CalendarView, { type Ctx } from './CalendarView'
import { EventDialog, rememberGuests } from './Dialogs'
import MonthView, { monthGrid } from './MonthView'
import Settings from './Settings'
import Sidebar from './Sidebar'
import { addDays, DAY, fmtLong, fmtMonth, fmtTime, HOUR, snap, startOfDay, startOfWeek } from './date'
import { desktop } from './desktop'
import { uid, useStore, type CalEvent, type State } from './store'
import { t, tErr } from './i18n'
import { ICAL_PREFIX, isRemoteCal, useICloud } from './sync'

type View = 'day' | '3day' | 'week' | 'month'
const mobile = () => window.innerWidth < 820

export default function App() {
  const [state, setState] = useStore()
  const [cursor, setCursor] = useState(startOfDay(Date.now()))
  const [view, setView] = useState<View>(mobile() ? 'day' : 'week')
  const [editing, setEditing] = useState<{ ev: CalEvent; isNew: boolean } | null>(null)
  const [draft, setDraft] = useState<CalEvent | null>(null)
  const [toast, setToast] = useState<string | null>(null)
  const [panel, setPanel] = useState<'none' | 'side'>('none')
  const [settings, setSettings] = useState<null | 'konten' | 'kalender' | 'allgemein'>(null)
  const [ctx, setCtx] = useState<{ x: number; y: number; items: { label: string; act: () => void; danger?: boolean }[] } | null>(null)

  // Design: hell / dunkel / wie Windows
  useEffect(() => {
    document.documentElement.dataset.theme = state.settings.theme
    desktop?.setTheme?.(state.settings.theme)
  }, [state.settings.theme])

  const days = useMemo(() => {
    if (view === 'week') return Array.from({ length: 7 }, (_, i) => addDays(startOfWeek(cursor), i))
    if (view === '3day') return [0, 1, 2].map((i) => addDays(cursor, i))
    if (view === 'month') return monthGrid(cursor).days
    return [cursor]
  }, [view, cursor])

  const from = days[0] - DAY
  const to = days[days.length - 1] + 2 * DAY
  const ic = useICloud(from, to)

  // Kalender der Konten/Abos übernehmen (Sichtbarkeit bleibt gespeichert)
  useEffect(() => {
    if (ic.status.state !== 'ok' && ic.status.state !== 'error') return
    setState((s) => {
      const ids = new Set(ic.calendars.map((c) => ICAL_PREFIX + c.url))
      const kept = s.calendars.filter((c) => ids.has(c.id))
      for (const rc of ic.calendars) {
        const id = ICAL_PREFIX + rc.url
        const i = kept.findIndex((c) => c.id === id)
        const rn = rc.kind === 'birthdays' ? t(rc.name) : rc.name
        const info = { name: kept[i]?.nameOverride || rn, remoteName: rn, readOnly: rc.readOnly, account: rc.account, kind: rc.kind }
        if (i < 0) kept.push({ id, visible: true, color: rc.color, ...info })
        else kept[i] = { ...kept[i], ...info, color: kept[i].colorOverride ?? rc.color }
      }
      const defOk = kept.some((c) => c.id === s.settings.defaultCalendarId && !c.readOnly)
      return { ...s, calendars: kept, settings: defOk ? s.settings : { ...s.settings, defaultCalendarId: kept.find((c) => !c.readOnly)?.id ?? '' } }
    })
  }, [ic.calendars, ic.status.state, setState])

  // Desktop: für die Termin-Spalte wird das Fenster breiter. Der Kalender behält dabei seine Breite (lockW),
  // die Spalte liegt im neuen Bereich rechts – so springt beim Öffnen/Schließen nichts.
  const [lockW, setLockW] = useState<number | null>(null)
  useEffect(() => { desktop?.onEditorUnlocked?.(() => setLockW(null)) }, [])
  const edit = (x: { ev: CalEvent; isNew: boolean }) => {
    if (!editing && desktop?.setEditor && !mobile()) {
      setLockW(window.innerWidth)
      desktop.setEditor(true).then((ok) => { if (!ok) setLockW(null) })
    }
    setEditing(x)
  }
  const closeEditor = async () => {
    if (lockW != null) await desktop?.setEditor?.(false).catch(() => false)
    else desktop?.setEditor?.(false)
    setEditing(null)
    setLockW(null)
  }

  // Desktop: ausgeblendete Kalender bekommen keine Erinnerungen; Klick im Widget springt zum Tag
  useEffect(() => {
    desktop?.setHiddenCalendars(state.calendars.filter((c) => !c.visible).map((c) => c.id.slice(ICAL_PREFIX.length)))
  }, [state.calendars])
  useEffect(() => {
    desktop?.onGoto((t) => setCursor(startOfDay(t)))
  }, [])

  useEffect(() => {
    if (!toast) return
    const t = setTimeout(() => setToast(null), 7000)
    return () => clearTimeout(t)
  }, [toast])

  const merged: State = useMemo(() => ({ ...state, events: ic.events }), [state, ic.events])
  const mine = useMemo(() => ic.status.accounts.map((a) => a.label.toLowerCase()), [ic.status.accounts])
  const fail = (e: unknown) => setToast(t('Nicht gespeichert: ') + tErr((e as Error).message))

  const saveEvent = (ev: CalEvent, isNew: boolean) => {
    if (!isRemoteCal(ev.calendarId)) return setToast(t('Bitte zuerst links ein Konto verbinden.'))
    const prev = merged.events.find((e) => e.id === ev.id)
    if (isNew || !prev?.remote) return ic.create({ ...ev, id: uid() }).catch(fail)
    if (prev.calendarId !== ev.calendarId) {
      // in anderen Kalender verschieben: dort anlegen, hier löschen
      return ic.create({ ...ev, id: uid(), remote: undefined }).then(() => ic.remove(prev)).catch(fail)
    }
    ic.update(ev).catch(fail)
  }

  const canWrite = () => state.calendars.some((c) => !c.readOnly)
  const openNew = (start: number, end: number, allDay = false) => {
    if (!canWrite()) return setSettings('konten')
    const alarm = state.settings.defaultAlarm
    edit({
      isNew: true,
      ev: { id: 'new', title: '', start, end, allDay, calendarId: state.settings.defaultCalendarId, alarms: alarm != null && !allDay ? [alarm] : [] },
    })
  }
  const newEvent = () => {
    const s = snap(Math.max(Date.now(), cursor + 9 * HOUR) + 30 * 60_000, 30)
    openNew(s, s + HOUR)
  }

  const duplicate = (ev: CalEvent) => {
    if (!isRemoteCal(ev.calendarId) || state.calendars.find((c) => c.id === ev.calendarId)?.readOnly)
      return openNew(ev.start, ev.end, ev.allDay)
    edit({ isNew: true, ev: { ...ev, id: 'new', title: ev.title + t(' (Kopie)'), remote: undefined, repeat: 'none', attendees: [], organizer: undefined } })
  }
  const showContext = (x: number, y: number, what: Ctx) => {
    let items: { label: string; act: () => void; danger?: boolean }[]
    if ('ev' in what) {
      const ev = what.ev
      const ro = !!state.calendars.find((c) => c.id === ev.calendarId)?.readOnly
      items = [
        { label: t('Öffnen'), act: () => edit({ ev, isNew: false }) },
        ...(ro ? [] : [{ label: t('Duplizieren'), act: () => duplicate(ev) }]),
        ...(ro ? [] : [{
          label: ev.remote?.recurring ? t('Serie löschen') : t('Löschen'),
          danger: true,
          act: () => confirm(ev.remote?.recurring ? t('Alle Termine der Serie „{x}“ löschen?', { x: ev.title }) : t('„{x}“ löschen?', { x: ev.title })) &&
            ic.remove(ev).catch((e) => setToast(t('Nicht gelöscht: ') + tErr(e.message))),
        }]),
      ]
    } else if ('time' in what) {
      items = [
        { label: t('Neuer Termin um {x}', { x: fmtTime(what.time) }), act: () => openNew(what.time, what.time + HOUR) },
        { label: t('Ganztägiger Termin'), act: () => openNew(startOfDay(what.time), startOfDay(what.time) + DAY, true) },
      ]
    } else {
      items = [
        { label: t('Ganztägiger Termin'), act: () => openNew(what.day, what.day + DAY, true) },
        { label: t('Neuer Termin um {x}', { x: fmtTime(what.day + 9 * HOUR) }), act: () => openNew(what.day + 9 * HOUR, what.day + 10 * HOUR) },
      ]
    }
    // im Fenster halten
    setCtx({ x: Math.min(x, window.innerWidth - 220), y: Math.min(y, window.innerHeight - items.length * 36 - 16), items })
  }
  useEffect(() => {
    if (!ctx) return
    const close = () => setCtx(null)
    window.addEventListener('pointerdown', close)
    window.addEventListener('keydown', close)
    window.addEventListener('blur', close)
    return () => {
      window.removeEventListener('pointerdown', close)
      window.removeEventListener('keydown', close)
      window.removeEventListener('blur', close)
    }
  }, [ctx])

  const step = view === 'week' ? 7 : view === '3day' ? 3 : view === 'day' ? 1 : 0
  const go = (dir: number) => {
    if (view === 'month') {
      const d = new Date(cursor)
      d.setMonth(d.getMonth() + dir, 1)
      setCursor(startOfDay(d))
    } else setCursor(addDays(cursor, dir * step))
  }
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if ((e.target as HTMLElement).closest('input,textarea,select') || editing || settings) return
      if (e.ctrlKey || e.altKey || e.metaKey) return
      if (['t', 'n', 'd', 'w', '3', 'm', 'r'].includes(e.key)) e.preventDefault() // Taste nicht ins Titelfeld tippen
      if (e.key === 't') setCursor(startOfDay(Date.now()))
      if (e.key === 'n') newEvent()
      if (e.key === 'ArrowLeft') go(-1)
      if (e.key === 'ArrowRight') go(1)
      if (e.key === 'd') setView('day')
      if (e.key === 'w') setView('week')
      if (e.key === '3') setView('3day')
      if (e.key === 'm') setView('month')
      if (e.key === 'r') ic.refresh(true)
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  })

  const title = view === 'day' ? fmtLong(cursor) : view === 'month' ? fmtMonth(cursor) : fmtMonth(days[0])

  return (
    <div className={'app panel-' + panel + (editing ? (lockW != null ? ' editor-out' : ' has-editor') : '')}
      style={lockW != null && editing ? { ['--lock-w' as string]: lockW + 'px' } : undefined}>
      <Sidebar
        state={state}
        setState={setState}
        cursor={cursor}
        setCursor={(t) => { setCursor(startOfDay(t)); if (mobile()) setPanel('none') }}
        ic={ic}
        onNew={newEvent}
        onConnect={() => setSettings('konten')}
      />
      <main className="main">
        <header className="top">
          <button className="mob" onClick={() => setPanel(panel === 'side' ? 'none' : 'side')}>☰</button>
          <div className="nav">
            <button onClick={() => go(-1)} title={t('Zurück (←)')}>‹</button>
            <button onClick={() => go(1)} title={t('Weiter (→)')}>›</button>
          </div>
          <h1>{title}</h1>
          <span style={{ flex: 1 }} />
          {ic.status.state === 'syncing' ? (
            <span className="spinner" title={t('Abgleich läuft')} />
          ) : ic.status.configured ? (
            <button className={'icon-btn' + (ic.status.state === 'error' ? ' err' : '')} onClick={() => ic.refresh(true)}
              title={ic.status.state === 'error' ? t('Fehler: ') + tErr(ic.status.error ?? '') : t('Synchron – jetzt abgleichen (R)')}>⟳</button>
          ) : null}
          <div className="seg">
            {(['day', '3day', 'week', 'month'] as View[]).map((v) => (
              <button key={v} className={view === v ? 'on' : ''} onClick={() => setView(v)}>
                {t({ day: 'Tag', '3day': '3 Tage', week: 'Woche', month: 'Monat' }[v])}
              </button>
            ))}
          </div>
          <button className="icon-btn" onClick={() => setSettings('konten')} title={t('Einstellungen')}>⚙</button>
        </header>
        {view === 'month' ? (
          <MonthView
            cursor={cursor}
            state={merged}
            onOpen={(ev) => edit({ ev, isNew: false })}
            onNew={(day) => openNew(day + 9 * HOUR, day + 10 * HOUR)}
            onDay={(day) => { setCursor(day); setView('day') }}
            onMove={(ev, n) => saveEvent({ ...ev, start: addDays(ev.start, n), end: addDays(ev.end, n) }, false)}
            onContext={showContext}
            onStep={go}
          />
        ) : (
          <CalendarView
            days={days}
            state={merged}
            dropPreview={editing?.isNew && draft && !draft.allDay ? draft : null}
            selectedId={editing && !editing.isNew ? editing.ev.id : undefined}
            onCreate={(start, end) => openNew(start, end)}
            onCreateAllDay={(day) => openNew(day, day + DAY, true)}
            onContext={showContext}
            onOpen={(ev) => edit({ ev, isNew: false })}
            onUpdate={(ev) => saveEvent(ev, false)}
          />
        )}
      </main>
      {panel !== 'none' && <div className="scrim" onClick={() => setPanel('none')} />}
      {editing && (
        <EventDialog
          key={editing.ev.id + editing.ev.start}
          onDraft={setDraft}
          ev={editing.ev}
          isNew={editing.isNew}
          state={merged}
          mine={mine}
          onClose={closeEditor}
          onSave={(ev) => { rememberGuests((ev.attendees ?? []).filter((a) => !mine.includes(a.email.toLowerCase()))); saveEvent(ev, editing.isNew); closeEditor() }}
          onDelete={(ev) => { ic.remove(ev).catch((e) => setToast(t('Nicht gelöscht: ') + tErr(e.message))); closeEditor() }}
        />
      )}
      {settings && (
        <Settings state={state} setState={setState} ic={ic} initialTab={settings} onClose={() => setSettings(null)} onToast={setToast} />
      )}
      {ctx && (
        <div className="ctx" style={{ left: ctx.x, top: ctx.y }} onPointerDown={(e) => e.stopPropagation()}>
          {ctx.items.map((it) => (
            <button key={it.label} className={it.danger ? 'danger' : ''} onClick={() => { setCtx(null); it.act() }}>{it.label}</button>
          ))}
        </div>
      )}
      {toast && <div className="toast" onClick={() => setToast(null)}>{toast}</div>}
    </div>
  )
}
