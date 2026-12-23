// End-to-End: Brücke ↔ Test-CalDAV-Server (wie iCloud). Start: node server/e2e.test.ts [--keep]
process.env.TAGWERK_TEST_CALDAV = 'http://127.0.0.1:8791/'
process.env.TAGWERK_TEST_CARDDAV = 'http://127.0.0.1:8791/'
import assert from 'node:assert'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
const { startMock, log } = await import('./mock-caldav.test-server.ts')
const { createApp } = await import('./app.ts')
type Account = import('./app.ts').Account
type Sub = import('./app.ts').Sub

const d = new Date(); d.setDate(d.getDate() + 1); d.setHours(0, 0, 0, 0)
const ymd = `${d.getFullYear()}${String(d.getMonth() + 1).padStart(2, '0')}${String(d.getDate()).padStart(2, '0')}`
// Termin wie vom iPhone (mit Zeitzone, Hinweis, Apple-Feldern)
const iphone = `BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Apple Inc.//iPhone OS 18//EN\r\nBEGIN:VTIMEZONE\r\nTZID:Europe/Zurich\r\nBEGIN:DAYLIGHT\r\nDTSTART:19810329T020000\r\nRRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU\r\nTZOFFSETFROM:+0100\r\nTZOFFSETTO:+0200\r\nEND:DAYLIGHT\r\nBEGIN:STANDARD\r\nDTSTART:19961027T030000\r\nRRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU\r\nTZOFFSETFROM:+0200\r\nTZOFFSETTO:+0100\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\nBEGIN:VEVENT\r\nUID:AAA-111\r\nDTSTART;TZID=Europe/Zurich:${ymd}T100000\r\nDTEND;TZID=Europe/Zurich:${ymd}T110000\r\nSUMMARY:Zahnarzt\r\nLOCATION:Bahnhofstrasse 1\r\nX-APPLE-TRAVEL-ADVISORY-BEHAVIOR:AUTOMATIC\r\nBEGIN:VALARM\r\nACTION:DISPLAY\r\nTRIGGER:-PT1H\r\nX-WR-ALARMUID:x\r\nEND:VALARM\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n`
const { objs, CAL } = startMock(8791, { 'AAA-111.ics': iphone })

let accounts: Account[] = []
let subs: Sub[] = []
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const app = createApp({ accounts: () => accounts, setAccounts: (a) => (accounts = a), subs: () => subs, setSubs: (s) => (subs = s) }, path.join(root, 'dist'))
const srv = app.listen(8792, '127.0.0.1')
await new Promise((r) => srv.once('listening', r))
const B = 'http://127.0.0.1:8792/api/'
const j = async (m: string, p: string, body?: unknown) => {
  const r = await fetch(B + p, { method: m, headers: body ? { 'Content-Type': 'application/json' } : {}, body: body ? JSON.stringify(body) : undefined })
  const x = await r.json()
  if (!r.ok) throw new Error(p + ': ' + x.error)
  // Geburtstage separat prüfen (unten), sonst stören sie die Zählungen
  if (m === 'GET' && p.startsWith('events?')) return x.filter((e: { calendarUrl: string }) => !e.calendarUrl.startsWith('bday:'))
  if (m === 'GET' && p === 'calendars') return x.filter((c: { kind: string }) => c.kind !== 'birthdays')
  return x
}

// falsches Passwort → saubere Meldung
await assert.rejects(j('POST', 'accounts/icloud', { user: 'ich@icloud.com', pass: 'falsch' }), /Anmeldung fehlgeschlagen/)
await j('POST', 'accounts/icloud', { user: 'ich@icloud.com', pass: 'pw' })
const cals = await j('GET', 'calendars')
assert.equal(cals.length, 1)
assert.equal(cals[0].name, 'Privat')
assert.equal(cals[0].color, '#FF9500')
const from = d.getTime() - 86400e3, to = d.getTime() + 3 * 86400e3

// Geburtstage aus den Kontakten (CardDAV)
{
  const all = await (await fetch(B + 'calendars')).json()
  const bc = all.find((c: { kind: string }) => c.kind === 'birthdays')
  assert.ok(bc, 'Geburtstagskalender vorhanden'); assert.equal(bc.readOnly, true); assert.equal(bc.name, 'Geburtstage')
  const y = new Date().getFullYear()
  const bev = (await (await fetch(B + `events?from=${new Date(y, 0, 1).getTime()}&to=${new Date(y + 1, 0, 1).getTime()}`)).json())
    .filter((e: { calendarUrl: string }) => e.calendarUrl === bc.url)
  assert.equal(bev.length, 2, 'zwei Kontakte mit Geburtstag')
  const sandro = bev.find((e: { title: string }) => e.title === '🎁 Sandro Rossi')
  assert.ok(sandro); assert.equal(sandro.allDay, true)
  assert.equal(new Date(sandro.start).getMonth(), 0); assert.equal(new Date(sandro.start).getDate(), 21)
  assert.match(sandro.notes, new RegExp(`wird ${y - 1985}`))
  const toni = bev.find((e: { title: string }) => e.title === '🎁 Toni Fonseca')
  assert.equal(new Date(toni.start).getDate(), 24); assert.equal(toni.notes, undefined, 'Jahr unbekannt (1604) → kein Alter')
  const contacts = await j('GET', 'contacts')
  assert.deepEqual(contacts, [{ name: 'Sandro Rossi', email: 'sandro@example.com' }, { name: 'Sandro Rossi', email: 's.rossi@firma.example' }])
}
let evs = await j('GET', `events?from=${from}&to=${to}`)
assert.equal(evs.length, 1)
const z = evs[0]
assert.equal(z.title, 'Zahnarzt'); assert.deepEqual(z.alarms, [60]); assert.equal(z.location, 'Bahnhofstrasse 1')

// Verschieben (wie Ziehen im Kalender): +2 h
await j('PUT', 'events', { ...z, start: z.start + 7200e3, end: z.end + 7200e3 })
evs = await j('GET', `events?from=${from}&to=${to}`)
assert.equal(evs[0].start, z.start + 7200e3, 'Verschieben gespeichert')
const saved = objs.get(CAL + 'AAA-111.ics')!.data
assert.match(saved, /DTSTART;TZID=Europe\/Zurich:\d{8}T120000/, 'Zeitzone vom iPhone bleibt erhalten')
assert.match(saved, /TRIGGER:-PT1H/, 'Hinweis bleibt erhalten')
assert.match(saved, /LOCATION:Bahnhofstrasse 1/)

// Neu anlegen mit allen Feldern
await j('POST', 'events', {
  calendarUrl: cals[0].url, title: 'Essen mit Lisa', location: 'Zürich', link: 'https://x.ch', notes: 'Tisch für 2',
  allDay: false, start: d.getTime() + 19 * 3600e3, end: d.getTime() + 20 * 3600e3, repeat: 'weekly', repeatUntil: null,
  alarms: [15], attendees: [{ email: 'lisa@example.com' }], travelMin: 30,
})
evs = await j('GET', `events?from=${from}&to=${to}`)
const neu = evs.find((e: { title: string }) => e.title === 'Essen mit Lisa')
assert.ok(neu, 'neuer Termin da')
assert.equal(neu.repeat, 'weekly'); assert.equal(neu.travelMin, 30); assert.deepEqual(neu.alarms, [15])
assert.equal(neu.organizer, 'ich@icloud.com')
assert.ok(neu.attendees.some((a: { email: string }) => a.email === 'lisa@example.com'))

// Serie bearbeiten (Titel) und dann löschen
await j('PUT', 'events', { ...neu, title: 'Essen mit Lisa & Tom' })
evs = await j('GET', `events?from=${from}&to=${to}`)
assert.ok(evs.some((e: { title: string }) => e.title === 'Essen mit Lisa & Tom'))
await j('DELETE', `events?url=${encodeURIComponent(neu.url)}&calendarUrl=${encodeURIComponent(neu.calendarUrl)}`)
evs = await j('GET', `events?from=${from}&to=${to}`)
assert.equal(evs.length, 1, 'gelöscht')

console.log('OK – End-to-End bestanden (' + log.length + ' CalDAV-Anfragen)')
if (!process.argv.includes('--keep')) process.exit(0)
console.log('läuft weiter auf http://127.0.0.1:8792 (Login: ich@icloud.com / pw)')
