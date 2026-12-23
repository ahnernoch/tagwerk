import { useEffect, useState } from 'react'
import { lang, t } from './i18n'
import { addDays, DAY, isoDate, startOfDay } from './date'
import type { Attendee, CalEvent, Repeat, State } from './store'

const REPEATS: [Repeat, string][] = [
  ['none', 'Nie'],
  ['daily', 'Täglich'],
  ['weekdays', 'An Wochentagen (Mo–Fr)'],
  ['weekly', 'Wöchentlich'],
  ['biweekly', 'Alle 2 Wochen'],
  ['monthly', 'Monatlich'],
  ['yearly', 'Jährlich'],
]
const TRAVEL: [number, string][] = [[0, 'Ohne'], [5, '5 Minuten'], [15, '15 Minuten'], [30, '30 Minuten'], [60, '1 Stunde'], [90, '1,5 Stunden'], [120, '2 Stunden']]
type Person = { name?: string; email: string }
const GUESTS_KEY = 'tagwerk-gaeste'
const remembered = (): Person[] => { try { return JSON.parse(localStorage.getItem(GUESTS_KEY) ?? '[]') } catch { return [] } }
/** eingeladene Adressen merken (zuletzt benutzte zuerst) */
export function rememberGuests(list: Person[]) {
  if (!list.length) return
  const keys = new Set(list.map((p) => p.email.toLowerCase()))
  localStorage.setItem(GUESTS_KEY, JSON.stringify([...list.map(({ email, name }) => ({ email, name })), ...remembered().filter((p) => !keys.has(p.email.toLowerCase()))].slice(0, 300)))
}
let contactsP: Promise<Person[]> | null = null
const contacts = () =>
  (contactsP ??= fetch('/api/contacts').then((r) => (r.ok ? r.json() : [])).then((x) => (Array.isArray(x) ? x : [])).catch(() => []))

const STATUS: Record<string, string> = { accepted: '✓ zugesagt', declined: '✕ abgesagt', tentative: '? vielleicht', 'needs-action': '… offen' }

const timeStr = (t: number) => {
  const d = new Date(t)
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
}
const join = (date: string, time: string) => {
  const [y, m, d] = date.split('-').map(Number)
  const [h, mi] = time.split(':').map(Number)
  return new Date(y, m - 1, d, h || 0, mi || 0).getTime()
}

/** Feste Auswahl wie am iPhone (Minuten vor Beginn). Ganztägig: um 9:00 des Tages (wie iPhone) */
export const ALARMS_TIMED: [number, string][] = [
  [0, 'Zum Ereigniszeitpunkt'], [5, '5 Minuten vorher'], [10, '10 Minuten vorher'], [15, '15 Minuten vorher'],
  [30, '30 Minuten vorher'], [60, '1 Stunde vorher'], [120, '2 Stunden vorher'], [1440, '1 Tag vorher'],
  [2880, '2 Tage vorher'], [10080, '1 Woche vorher'],
]
const ALARMS_ALLDAY: [number, string][] = [
  [-540, 'Am Tag des Ereignisses (9:00)'], [900, '1 Tag vorher (9:00)'], [2340, '2 Tage vorher (9:00)'], [9540, '1 Woche vorher (9:00)'],
]

/** Beschriftung für Werte, die am iPhone/anderswo anders gesetzt wurden */
function customLabel(v: number) {
  if (v < 0) return t('{n} Minuten danach', { n: -v })
  if (v % 1440 === 0) return t('{n} Tage vorher', { n: v / 1440 })
  if (v % 60 === 0) return t('{n} Stunden vorher', { n: v / 60 })
  return t('{n} Minuten vorher', { n: v })
}

function AlarmSelect({ value, allDay, onChange, label }: { value: number | undefined; allDay: boolean; onChange: (v: number | undefined) => void; label: string }) {
  const list = allDay ? ALARMS_ALLDAY : ALARMS_TIMED
  const opts = value === undefined || list.some(([v]) => v === value) ? list : [...list, [value, customLabel(value)] as [number, string]]
  return (
    <label className="f-row">
      <span>{t(label)}</span>
      <select value={value ?? ''} onChange={(e) => onChange(e.target.value === '' ? undefined : +e.target.value)}>
        <option value="">{t('Ohne')}</option>
        {opts.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}
      </select>
    </label>
  )
}

export function EventDialog({
  ev, state, isNew, mine, onSave, onDelete, onClose, onDraft,
}: {
  ev: CalEvent
  state: State
  isNew: boolean
  /** eigene Adressen (Konten) */
  mine: string[]
  onSave: (ev: CalEvent) => void
  onDelete: (ev: CalEvent) => void
  onClose: () => void
  /** laufende Änderungen (Vorschau im Kalender) */
  onDraft?: (ev: CalEvent) => void
}) {
  const [d, setD] = useState<CalEvent>({ repeat: 'none', alarms: [], attendees: [], travelMin: 0, ...ev })
  const [guest, setGuest] = useState('')
  useEffect(() => onDraft?.(d), [d.start, d.end, d.allDay]) // eslint-disable-line react-hooks/exhaustive-deps
  const cal = state.calendars.find((c) => c.id === d.calendarId)
  const readOnly = !!cal?.readOnly
  const series = !isNew && !!ev.remote?.recurring
  const writable = state.calendars.filter((c) => !c.readOnly)
  const allDay = !!d.allDay
  const lastDay = allDay ? addDays(startOfDay(d.end), -1) : d.end
  const isMine = (m: string) => mine.includes(m.toLowerCase())
  const orgIsMe = !d.organizer || isMine(d.organizer)
  const set = (p: Partial<CalEvent>) => setD((x) => ({ ...x, ...p }))

  const setAllDay = (on: boolean) => {
    if (on) {
      const s = startOfDay(d.start)
      set({ allDay: true, start: s, end: Math.max(addDays(startOfDay(d.end - 1), 1), s + DAY), alarms: [] })
    } else {
      const s = startOfDay(d.start) + 9 * 3600_000
      set({ allDay: false, start: s, end: s + 3600_000, alarms: [] })
    }
  }
  const setStartDate = (v: string) => {
    if (!v) return
    const s = allDay ? join(v, '00:00') : join(v, timeStr(d.start))
    const len = d.end - d.start
    set({ start: s, end: allDay ? addDays(s, Math.max(1, Math.round(len / DAY))) : s + len })
  }
  const setStartTime = (v: string) => {
    if (!v) return
    const s = join(isoDate(d.start), v)
    set({ start: s, end: s + (d.end - d.start) })
  }
  const setEndDate = (v: string) => {
    if (!v) return
    set({ end: allDay ? addDays(join(v, '00:00'), 1) : join(v, timeStr(d.end)) })
  }
  const setEndTime = (v: string) => v && set({ end: join(isoDate(d.end), v) })

  const alarms = d.alarms ?? []
  const setAlarm = (i: number, v: number | undefined) => {
    const a = [...alarms]
    if (v === undefined) a.splice(i, 1)
    else a[i] = v
    set({ alarms: a.filter((x) => x !== undefined) })
  }

  const [people, setPeople] = useState<Person[]>(remembered)
  const [hi, setHi] = useState(0)
  useEffect(() => {
    contacts().then((c) => setPeople((p) => {
      const have = new Set(p.map((x) => x.email.toLowerCase()))
      return [...p, ...c.filter((x) => !have.has(x.email.toLowerCase()))]
    }))
  }, [])
  const q = guest.trim().toLowerCase()
  const taken = new Set((d.attendees ?? []).map((a) => a.email.toLowerCase()))
  const sugg = q
    ? people.filter((p) => !taken.has(p.email.toLowerCase()) && (p.email.toLowerCase().includes(q) || (p.name ?? '').toLowerCase().split(/\s+/).some((w) => w.startsWith(q)) || (p.name ?? '').toLowerCase().startsWith(q))).slice(0, 6)
    : []
  const pick = (p: Person) => {
    set({ attendees: [...(d.attendees ?? []), { email: p.email, name: p.name || undefined, status: 'needs-action' }] })
    setGuest('')
    setHi(0)
  }
  const addGuest = () => {
    const mails = guest.split(/[\s,;]+/).map((s) => s.trim()).filter((s) => /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(s))
    if (!mails.length) return
    const have = new Set((d.attendees ?? []).map((a) => a.email.toLowerCase()))
    set({ attendees: [...(d.attendees ?? []), ...mails.filter((m) => !have.has(m.toLowerCase())).map((email): Attendee => ({ email, status: 'needs-action' }))] })
    setGuest('')
  }
  const guests = (d.attendees ?? []).filter((a) => !isMine(a.email) && a.email.toLowerCase() !== d.organizer?.toLowerCase())

  const save = (e?: React.FormEvent) => {
    e?.preventDefault()
    if (readOnly) return onClose()
    if (d.end <= d.start) return alert(t('Das Ende muss nach dem Beginn liegen.'))
    onSave({ ...d, title: d.title.trim() || t('Neues Ereignis') })
  }

  return (
    <aside className="event-panel">
      <form className="sheet" onSubmit={save}
        onKeyDown={(e) => e.key === 'Escape' && onClose()}>
        <div className="sheet-head">
          <b>{t(isNew ? 'Neuer Termin' : readOnly ? 'Ereignis' : 'Bearbeiten')}</b>
          <button type="button" className="icon-btn" onClick={onClose} title={t('Schließen (Esc)')}>✕</button>
        </div>
        <div className="sheet-body">
          {readOnly && <div className="hint">{t(cal?.kind === 'birthdays' ? 'Aus deinen iCloud-Kontakten – Geburtstage änderst du in den Kontakten.' : 'Abonnierter Kalender – nur zum Ansehen.')}</div>}
          {series && <div className="hint">{t('Wiederkehrendes Ereignis: Änderungen gelten für alle Termine der Serie.')}</div>}
          <fieldset disabled={readOnly}>
            <div className="group">
              <input autoFocus={isNew} className="f-title" value={d.title} placeholder={t('Titel')} onChange={(e) => set({ title: e.target.value })} />
              {(!readOnly || d.location) && <input value={d.location ?? ''} placeholder={t('Standort oder Videoanruf')} onChange={(e) => set({ location: e.target.value })} />}
            </div>

            <div className="group">
              <label className="f-row">
                <span>{t('Ganztägig')}</span>
                <input type="checkbox" className="switch" checked={allDay} onChange={(e) => setAllDay(e.target.checked)} />
              </label>
              <div className="f-row">
                <span>{t('Beginn')}</span>
                <span className="f-dt">
                  <input type="date" value={isoDate(d.start)} onChange={(e) => setStartDate(e.target.value)} />
                  {!allDay && <input type="time" value={timeStr(d.start)} onChange={(e) => setStartTime(e.target.value)} />}
                </span>
              </div>
              <div className="f-row">
                <span>{t('Ende')}</span>
                <span className="f-dt">
                  <input type="date" value={isoDate(lastDay)} onChange={(e) => setEndDate(e.target.value)} />
                  {!allDay && <input type="time" value={timeStr(d.end)} onChange={(e) => setEndTime(e.target.value)} />}
                </span>
              </div>
              {!allDay && (
                <label className="f-row">
                  <span>{t('Wegzeit')}</span>
                  <select value={d.travelMin ?? 0} onChange={(e) => set({ travelMin: +e.target.value })}>
                    {TRAVEL.map(([m, l]) => <option key={m} value={m}>{t(l)}</option>)}
                  </select>
                </label>
              )}
            </div>

            <div className="group">
              <label className="f-row">
                <span>{t('Wiederholen')}</span>
                <select value={d.repeat ?? 'none'} onChange={(e) => set({ repeat: e.target.value as Repeat })}>
                  {d.repeat === 'custom' && <option value="custom">{t('Benutzerdefiniert (unverändert)')}</option>}
                  {REPEATS.map(([r, l]) => <option key={r} value={r}>{t(l)}</option>)}
                </select>
              </label>
              {d.repeat && d.repeat !== 'none' && d.repeat !== 'custom' && (!readOnly || d.repeatUntil) && (
                <div className="f-row">
                  <span>{t('Wiederholung endet')}</span>
                  <span className="f-dt">
                    <select value={d.repeatUntil ? 'date' : 'never'}
                      onChange={(e) => set({ repeatUntil: e.target.value === 'date' ? isoDate(addDays(d.start, 30)) : undefined })}>
                      <option value="never">{t('Nie')}</option>
                      <option value="date">{t('Am Datum')}</option>
                    </select>
                    {d.repeatUntil && <input type="date" value={d.repeatUntil} min={isoDate(d.start)} onChange={(e) => set({ repeatUntil: e.target.value || undefined })} />}
                  </span>
                </div>
              )}
            </div>

            <div className="group">
              <label className="f-row">
                <span>{lang === 'en' ? 'Calendar' : 'Kalender'}</span>
                <span className="f-dt">
                  <span className="dot" style={{ background: cal?.color }} />
                  {readOnly ? (
                    <span className="muted">{cal?.name}</span>
                  ) : (
                    <select value={d.calendarId} disabled={series} onChange={(e) => set({ calendarId: e.target.value })}>
                      {writable.map((c) => <option key={c.id} value={c.id}>{c.name}{c.account && writable.filter((x) => x.name === c.name).length > 1 ? ` · ${c.account}` : ''}</option>)}
                    </select>
                  )}
                </span>
              </label>
              {(!readOnly || guests.length > 0) && <div className="f-col">
                <span>{t('Eingeladene')}</span>
                {d.organizer && !orgIsMe && <div className="hint">{t('Organisiert von {x}', { x: d.organizer })}</div>}
                {guests.map((a) => (
                  <div key={a.email} className="guest">
                    <span className="guest-av">{(a.name ?? a.email)[0].toUpperCase()}</span>
                    <span className="guest-name">{a.name ? `${a.name} <${a.email}>` : a.email}</span>
                    <span className={'guest-st ' + (a.status ?? '')}>{t(STATUS[a.status ?? 'needs-action'] ?? a.status ?? '')}</span>
                    {orgIsMe && !readOnly && (
                      <button type="button" className="link" onClick={() => set({ attendees: (d.attendees ?? []).filter((x) => x.email !== a.email) })}>✕</button>
                    )}
                  </div>
                ))}
                {orgIsMe && !readOnly && (
                  <div className="guest-add">
                    <input value={guest} placeholder={t('Name oder E-Mail-Adresse')}
                      onChange={(e) => { setGuest(e.target.value); setHi(0) }}
                      onKeyDown={(e) => {
                        if (e.key === 'ArrowDown' && sugg.length) { e.preventDefault(); setHi((hi + 1) % sugg.length) }
                        if (e.key === 'ArrowUp' && sugg.length) { e.preventDefault(); setHi((hi - 1 + sugg.length) % sugg.length) }
                        if (e.key === 'Escape' && sugg.length) { e.preventDefault(); e.stopPropagation(); setGuest('') }
                        if (e.key === 'Enter') { e.preventDefault(); if (sugg[hi]) pick(sugg[hi]); else addGuest() }
                      }} />
                    <button type="button" onClick={addGuest} disabled={!guest.trim()}>{t('Einladen')}</button>
                    {sugg.length > 0 && (
                      <div className="guest-sugg">
                        {sugg.map((p, i) => (
                          <button type="button" key={p.email} className={i === hi ? 'on' : ''}
                            onMouseDown={(e) => { e.preventDefault(); pick(p) }} onMouseEnter={() => setHi(i)}>
                            <span className="guest-av">{(p.name || p.email)[0].toUpperCase()}</span>
                            <span className="sugg-txt"><b>{p.name || p.email}</b>{p.name && <small>{p.email}</small>}</span>
                          </button>
                        ))}
                      </div>
                    )}
                  </div>
                )}
              </div>}
            </div>

            {(!readOnly || alarms.length > 0) && <div className="group">
              <AlarmSelect label="Erinnerung" allDay={allDay} value={alarms[0]} onChange={(v) => setAlarm(0, v)} />
              {alarms.length > 0 && <AlarmSelect label="2. Erinnerung" allDay={allDay} value={alarms[1]} onChange={(v) => setAlarm(1, v)} />}
            </div>}

            {(!readOnly || d.link || d.notes) && <div className="group">
              {(!readOnly || d.link) && <input type="url" value={d.link ?? ''} placeholder="URL" onChange={(e) => set({ link: e.target.value })} />}
              {(!readOnly || d.notes) && <textarea rows={readOnly ? 2 : 4} value={(lang === 'en' && cal?.kind === 'birthdays' ? (d.notes ?? '').replace(/wird (\d+) \(geboren ([^)]*)\)/, 'turns $1 (born $2)') : d.notes) ?? ''} placeholder={t('Notizen')} onChange={(e) => set({ notes: e.target.value })} />}
            </div>}
          </fieldset>
          {d.link && /^https?:\/\//.test(d.link) && (
            <a className="open-link" href={d.link} target="_blank" rel="noreferrer">{t('Link öffnen ↗')}</a>
          )}
          {!isNew && !readOnly && (
            <button type="button" className="group delete"
              onClick={() => confirm(t(series ? 'Alle Termine dieser Serie löschen?' : 'Diesen Termin löschen?')) && onDelete(ev)}>
              {t(series ? 'Serie löschen' : 'Ereignis löschen')}
            </button>
          )}
        </div>
        <div className="sheet-foot">
          <button type="button" onClick={onClose}>{t(readOnly ? 'Schließen' : 'Abbrechen')}</button>
          {!readOnly && <button className="btn-primary">{t(isNew ? 'Hinzufügen' : 'Speichern')}</button>}
        </div>
      </form>
    </aside>
  )
}
