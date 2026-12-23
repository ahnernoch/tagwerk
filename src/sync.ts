import { useCallback, useEffect, useRef, useState } from 'react'
import type { Attendee, CalEvent, Repeat } from './store'
import { DAY } from './date'

export const ICAL_PREFIX = 'ical:'
export const isRemoteCal = (calendarId: string) => calendarId.startsWith(ICAL_PREFIX)
export const calUrlOf = (calendarId: string) => calendarId.slice(ICAL_PREFIX.length)

export type RemoteCal = { url: string; name: string; color: string; readOnly: boolean; account: string; kind: string }
export type AccountInfo = { id: string; kind: 'icloud' | 'google'; label: string; error?: string }
type OutEvent = {
  id: string
  url: string
  calendarUrl: string
  title: string
  start: number
  end: number
  allDay: boolean
  recurring: boolean
  occurrenceStart: number
  location?: string
  link?: string
  notes?: string
  repeat: Repeat
  repeatUntil?: string
  alarms: number[]
  attendees: Attendee[]
  organizer?: string
  travelMin: number
}
export type SyncStatus = {
  configured: boolean
  accounts: AccountInfo[]
  canLogin?: boolean
  canGoogle?: boolean
  googleApp?: boolean
  state: 'off' | 'syncing' | 'ok' | 'error'
  error?: string
  last?: number
}

async function api<T>(method: string, path: string, body?: unknown): Promise<T> {
  const res = await fetch('/api/' + path, {
    method,
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  })
  const data = await res.json().catch(() => ({}))
  if (!res.ok) throw new Error(data.error ?? `HTTP ${res.status}`)
  return data as T
}

const toEvent = (o: OutEvent): CalEvent => ({
  id: o.id,
  title: o.title,
  start: o.start,
  end: o.end,
  calendarId: ICAL_PREFIX + o.calendarUrl,
  allDay: o.allDay,
  location: o.location,
  link: o.link,
  notes: o.notes,
  repeat: o.repeat,
  repeatUntil: o.repeatUntil,
  alarms: o.alarms,
  attendees: o.attendees,
  organizer: o.organizer,
  travelMin: o.travelMin,
  remote: { url: o.url, calendarUrl: o.calendarUrl, recurring: o.recurring, occurrenceStart: o.occurrenceStart },
})

const fieldsOf = (ev: CalEvent) => ({
  title: ev.title,
  start: ev.start,
  end: ev.end,
  allDay: !!ev.allDay,
  location: ev.location,
  link: ev.link,
  notes: ev.notes,
  repeat: ev.repeat ?? 'none',
  repeatUntil: ev.repeatUntil,
  alarms: ev.alarms ?? [],
  attendees: ev.attendees ?? [],
  travelMin: ev.travelMin ?? 0,
})

/** Zwei-Wege-Sync über die Brücke. Liest regelmäßig neu und schreibt Änderungen sofort zurück. */
export function useICloud(from: number, to: number) {
  const [status, setStatus] = useState<SyncStatus>({ configured: false, accounts: [], state: 'off' })
  const [calendars, setCalendars] = useState<RemoteCal[]>([])
  const [events, setEvents] = useState<CalEvent[]>([])
  const range = useRef({ from, to })
  range.current = { from, to }
  const seq = useRef(0)
  /** Bereich, für den alle Termine im Speicher sind (wird ein Jahr vor und zurück vorgeladen) */
  const win = useRef<{ from: number; to: number } | null>(null)
  const writes = useRef(0)
  const preloading = useRef(false)

  const load = async (f: number, t: number) => (await api<OutEvent[]>('GET', `events?from=${f}&to=${t}`)).map(toEvent)
  // Termine im Bereich [f, t) ersetzen, den Rest behalten
  const merge = (f: number, t: number, list: CalEvent[]) =>
    setEvents((prev) => [...prev.filter((e) => !(e.start < t && e.end > f)), ...list])

  const refresh = useCallback(async (refreshCalendars = false, full = false) => {
    const my = ++seq.current
    const w0 = writes.current
    try {
      const st = await api<Omit<SyncStatus, 'state'>>('GET', 'status')
      if (!st.configured) {
        setCalendars([])
        setEvents([])
        win.current = null
        setStatus({ ...st, state: 'off' })
        return
      }
      const { from, to } = range.current
      const w = win.current
      const covered = !!w && from >= w.from && to <= w.to
      // Drehrad nur, wenn der sichtbare Bereich noch nicht geladen ist
      if (!covered) setStatus((s) => ({ ...s, ...st, state: 'syncing' }))
      const cals = await api<RemoteCal[]>('GET', 'calendars' + (refreshCalendars ? '?refresh=1' : ''))
      // sichtbarer Bereich (±1 Monat) immer frisch abgleichen
      const vf = from - 31 * DAY, vt = to + 31 * DAY
      const vis = await load(vf, vt)
      if (my !== seq.current || w0 !== writes.current) return // veraltete Antwort
      const st2 = await api<Omit<SyncStatus, 'state'>>('GET', 'status')
      setCalendars(cals)
      merge(vf, vt, vis)
      const accErr = st2.accounts.find((a) => a.error)
      setStatus({ ...st2, state: accErr ? 'error' : 'ok', error: accErr ? `${accErr.label}: ${accErr.error}` : undefined, last: Date.now() })

      // ein Jahr vor und zurück vorladen (im Hintergrund)
      const nearEdge = !w || from - 90 * DAY < w.from || to + 90 * DAY > w.to
      if ((full || nearEdge) && !preloading.current) {
        preloading.current = true
        try {
          const pf = from - 365 * DAY, pt = to + 365 * DAY
          const w1 = writes.current
          const all = await load(pf, pt)
          if (w1 === writes.current) {
            merge(pf, pt, all)
            win.current = { from: pf, to: pt }
          }
        } finally {
          preloading.current = false
        }
        // während des Vorladens wurde etwas geändert → noch einmal
        if (win.current?.from !== from - 365 * DAY && writes.current !== w0) setTimeout(() => refresh(false, true), 500)
      }
    } catch (e) {
      if (my !== seq.current) return
      setStatus((s) => ({ ...s, state: 'error', error: (e as Error).message }))
    }
  }, [])

  // beim Start, bei Bereichswechsel, alle 60 s (sichtbarer Bereich), alle 10 min (ganzes Jahr) und wenn das Fenster wieder aktiv wird
  useEffect(() => {
    refresh()
  }, [from, to, refresh])
  useEffect(() => {
    let n = 0
    const i = setInterval(() => document.visibilityState === 'visible' && refresh(false, ++n % 10 === 0), 60_000)
    const onFocus = () => refresh()
    window.addEventListener('focus', onFocus)
    document.addEventListener('visibilitychange', onFocus)
    return () => {
      clearInterval(i)
      window.removeEventListener('focus', onFocus)
      document.removeEventListener('visibilitychange', onFocus)
    }
  }, [refresh])

  const run = useCallback(
    async (optimistic: (evs: CalEvent[]) => CalEvent[], op: () => Promise<unknown>) => {
      seq.current++ // laufende Abrufe verwerfen
      writes.current++
      const before = events
      setEvents(optimistic)
      try {
        await op()
      } catch (e) {
        setEvents(before)
        setStatus((s) => ({ ...s, state: 'error', error: (e as Error).message }))
        throw e
      } finally {
        await refresh(false, true) // auch Serien weiter vorne/hinten neu laden
      }
    },
    [refresh, events],
  )

  const create = useCallback(
    (ev: CalEvent) => {
      const calendarUrl = calUrlOf(ev.calendarId)
      const tmp: CalEvent = { ...ev, remote: { url: '', calendarUrl, recurring: false, occurrenceStart: ev.start } }
      return run((evs) => [...evs, tmp], () => api('POST', 'events', { calendarUrl, ...fieldsOf(ev) }))
    },
    [run],
  )

  const update = useCallback(
    (ev: CalEvent) =>
      run(
        (evs) => evs.map((e) => (e.id === ev.id ? ev : e)),
        () =>
          api('PUT', 'events', {
            url: ev.remote!.url,
            calendarUrl: ev.remote!.calendarUrl,
            recurring: ev.remote!.recurring,
            occurrenceStart: ev.remote!.occurrenceStart,
            ...fieldsOf(ev),
          }),
      ),
    [run],
  )

  const remove = useCallback(
    (ev: CalEvent) =>
      run(
        (evs) => evs.filter((e) => e.remote?.url !== ev.remote!.url),
        () => api('DELETE', `events?url=${encodeURIComponent(ev.remote!.url)}&calendarUrl=${encodeURIComponent(ev.remote!.calendarUrl)}`),
      ),
    [run],
  )

  const after = useCallback(async (p: Promise<unknown>) => {
    await p
    await refresh(true)
  }, [refresh])

  return {
    status,
    calendars,
    events,
    refresh,
    create,
    update,
    remove,
    loginICloud: (user: string, pass: string) => after(api('POST', 'accounts/icloud', { user, pass })),
    setGoogleApp: (clientId: string, clientSecret: string) => after(api('POST', 'google-app', { clientId, clientSecret })),
    loginGoogle: () => after(api('POST', 'accounts/google')),
    removeAccount: (id: string) => after(api('DELETE', 'accounts?id=' + id)),
    addSubscription: (url: string, name: string, color: string) => after(api('POST', 'subscriptions', { url, name, color })),
    removeSubscription: (id: string) => after(api('DELETE', 'subscriptions?id=' + id)),
  }
}
