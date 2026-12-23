import { useEffect, useState } from 'react'

export type Repeat = 'none' | 'daily' | 'weekdays' | 'weekly' | 'biweekly' | 'monthly' | 'yearly' | 'custom'
export type Attendee = { email: string; name?: string; status?: string }
export type Calendar = {
  id: string
  name: string
  color: string
  visible: boolean
  readOnly?: boolean
  account?: string
  kind?: string
  /** eigene Farbe (nur lokal in Tagwerk) */
  colorOverride?: string
  /** eigener Name (nur lokal in Tagwerk) */
  nameOverride?: string
  /** Name im Konto */
  remoteName?: string
}
export type CalEvent = {
  id: string
  title: string
  start: number
  end: number
  calendarId: string
  allDay?: boolean
  location?: string
  link?: string
  notes?: string
  repeat?: Repeat
  repeatUntil?: string
  alarms?: number[]
  attendees?: Attendee[]
  organizer?: string
  travelMin?: number
  /** Gesetzt bei Terminen aus einem Konto/Abo */
  remote?: { url: string; calendarUrl: string; recurring: boolean; occurrenceStart: number }
}
export type Theme = 'system' | 'light' | 'dark'
export type Settings = { workStart: number; workEnd: number; defaultCalendarId: string; theme: Theme; defaultAlarm: number | null; weekNumbers: boolean }
export type State = { calendars: Calendar[]; events: CalEvent[]; settings: Settings }

export const uid = () => Math.random().toString(36).slice(2, 10)

const KEY = 'tagwerk-kalender-v2'
const initial = (): State => ({
  calendars: [],
  events: [],
  settings: { workStart: 8, workEnd: 18, defaultCalendarId: '', theme: 'system', defaultAlarm: null, weekNumbers: false },
})

function load(): State {
  try {
    const raw = localStorage.getItem(KEY)
    if (raw) {
      const j = JSON.parse(raw)
      return { ...initial(), calendars: j.calendars ?? [], settings: { ...initial().settings, ...j.settings }, events: [] }
    }
  } catch {
    /* ignore */
  }
  return initial()
}

/** Gespeichert werden nur Einstellungen und welche Kalender sichtbar sind – die Termine kommen aus den Konten. */
export function useStore() {
  const [state, setState] = useState<State>(load)
  useEffect(() => {
    localStorage.setItem(KEY, JSON.stringify({ calendars: state.calendars, settings: state.settings }))
  }, [state])
  return [state, setState] as const
}
