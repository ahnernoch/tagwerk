import { LOCALE } from './i18n'

export const MIN = 60_000
export const HOUR = 3_600_000
export const DAY = 86_400_000

export function startOfDay(t: number | Date) {
  const d = new Date(t)
  d.setHours(0, 0, 0, 0)
  return d.getTime()
}
export function addDays(t: number, n: number) {
  const d = new Date(t)
  d.setDate(d.getDate() + n)
  return d.getTime()
}
export function startOfWeek(t: number) {
  const d = new Date(startOfDay(t))
  const wd = (d.getDay() + 6) % 7 // Montag = 0
  return addDays(d.getTime(), -wd)
}
export function sameDay(a: number, b: number) {
  return startOfDay(a) === startOfDay(b)
}
export function snap(t: number, minutes = 15) {
  const step = minutes * MIN
  return Math.round(t / step) * step
}
export const fmtTime = (t: number) =>
  new Date(t).toLocaleTimeString(LOCALE, { hour: '2-digit', minute: '2-digit' })
export const fmtDay = (t: number) =>
  new Date(t).toLocaleDateString(LOCALE, { weekday: 'short', day: 'numeric' })
export const fmtLong = (t: number) =>
  new Date(t).toLocaleDateString(LOCALE, { weekday: 'long', day: 'numeric', month: 'long' })
export const fmtMonth = (t: number) =>
  new Date(t).toLocaleDateString(LOCALE, { month: 'long', year: 'numeric' })
export const isoDate = (t: number) => {
  const d = new Date(t)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}
const hhmm = (t: number) => { const d = new Date(t); return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}` }
export const toLocalInput = (t: number) => `${isoDate(t)}T${hhmm(t)}`
export const fromLocalInput = (s: string) => new Date(s).getTime()
export const fmtDur = (min: number) =>
  min < 60 ? `${min} min` : `${Math.floor(min / 60)} h${min % 60 ? ' ' + (min % 60) + ' min' : ''}`

/** Kalenderwoche nach ISO 8601 (Woche mit dem ersten Donnerstag = KW 1) */
export function isoWeek(t: number) {
  const d = new Date(t)
  const day = (d.getDay() + 6) % 7
  const thu = new Date(d.getFullYear(), d.getMonth(), d.getDate() - day + 3)
  const firstThu = new Date(thu.getFullYear(), 0, 4)
  return 1 + Math.round(((thu.getTime() - firstThu.getTime()) / 86400000 - 3 + ((firstThu.getDay() + 6) % 7)) / 7)
}

/** Wochentage Mo–So in der Oberflächensprache (kurz, ohne Punkt); mini = zwei Buchstaben */
export const weekdays = (mini = false) =>
  Array.from({ length: 7 }, (_, i) => {
    const s = new Date(2024, 0, 1 + i).toLocaleDateString(LOCALE, { weekday: 'short' }).replace('.', '')
    return mini ? s.slice(0, 2) : s
  })
