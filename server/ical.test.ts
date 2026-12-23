import { expand, expandFeed, newCalendar, applyFields, registerTimezones, type Fields } from './ical.ts'
import ICAL from 'ical.js'
import assert from 'node:assert'

const VTZ = `BEGIN:VTIMEZONE
TZID:Europe/Zurich
BEGIN:STANDARD
DTSTART:19701025T030000
RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU
TZOFFSETFROM:+0200
TZOFFSETTO:+0100
END:STANDARD
BEGIN:DAYLIGHT
DTSTART:19700329T020000
RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU
TZOFFSETFROM:+0100
TZOFFSETTO:+0200
END:DAYLIGHT
END:VTIMEZONE`
const ics = `BEGIN:VCALENDAR
VERSION:2.0
${VTZ}
BEGIN:VEVENT
UID:abc
DTSTART;TZID=Europe/Zurich:20261214T090000
DTEND;TZID=Europe/Zurich:20261214T093000
RRULE:FREQ=WEEKLY;BYDAY=MO,WE
SUMMARY:Standup
LOCATION:Büro
BEGIN:VALARM
ACTION:DISPLAY
TRIGGER:-PT15M
END:VALARM
END:VEVENT
BEGIN:VEVENT
UID:abc
RECURRENCE-ID;TZID=Europe/Zurich:20261223T090000
DTSTART;TZID=Europe/Zurich:20261223T110000
DTEND;TZID=Europe/Zurich:20261223T113000
SUMMARY:Standup (verschoben)
END:VEVENT
END:VCALENDAR`
const from = Date.UTC(2026, 11, 21), to = Date.UTC(2026, 11, 28)
const evs = expand({ url: 'u', data: ics }, 'c', from, to)
assert.equal(evs.length, 2)
assert.equal(new Date(evs[0].start).toISOString(), '2026-12-21T08:00:00.000Z')
assert.equal(evs[0].location, 'Büro')
assert.deepEqual(evs[0].alarms, [15])
assert.equal(evs[0].repeat, 'custom') // MO,WE = eigene Regel
assert.equal(evs[1].title, 'Standup (verschoben)')
assert.equal(new Date(evs[1].start).toISOString(), '2026-12-23T10:00:00.000Z')
assert.equal(evs[1].occurrenceStart, Date.UTC(2026, 11, 23, 8))

// Neu anlegen mit allen Feldern
const f: Fields = {
  title: 'Essen, mit Lisa', location: 'Zürich', link: 'https://x.ch', notes: 'Tisch\nreserviert', allDay: false,
  start: Date.UTC(2026, 11, 30, 19), end: Date.UTC(2026, 11, 30, 20), repeat: 'weekly', repeatUntil: '2027-03-31',
  alarms: [10, 1440], attendees: [{ email: 'lisa@example.com', name: 'Lisa' }], travelMin: 30,
}
const txt = newCalendar('n1', f, 'ich@icloud.com')
const back = expand({ url: 'n', data: txt }, 'c', Date.UTC(2026, 11, 29), Date.UTC(2027, 6, 1))
assert.equal(back[0].title, 'Essen, mit Lisa')
assert.equal(back[0].start, f.start)
assert.equal(back[0].repeat, 'weekly')
assert.equal(back[0].repeatUntil, '2027-03-31')
assert.deepEqual(back[0].alarms.sort((a, b) => a - b), [10, 1440])
assert.equal(back[0].travelMin, 30)
assert.equal(back[0].notes, 'Tisch\nreserviert')
assert.equal(back[0].organizer, 'ich@icloud.com')
assert.ok(back[0].attendees.some((a) => a.email === 'lisa@example.com' && a.status === 'needs-action'))
// Wöchentlich über die Sommerzeit: lokale Uhrzeit bleibt gleich (falls Zeitzone Europa)
const tz = Intl.DateTimeFormat().resolvedOptions().timeZone
const summer = back.find((e) => new Date(e.start).getMonth() >= 3)
if (tz.startsWith('Europe/') && summer) assert.equal(new Date(summer.start).getHours(), new Date(f.start).getHours(), 'Serie verrutscht bei Sommerzeit')
assert.equal(back[back.length - 1].start < Date.UTC(2027, 3, 1), true, 'UNTIL wird beachtet')

// Ganztägig
const ad = newCalendar('n2', { ...f, allDay: true, repeat: 'none', attendees: [], start: new Date(2026, 11, 24).getTime(), end: new Date(2026, 11, 26).getTime() }, null)
assert.match(ad, /DTSTART;VALUE=DATE:20261224/)
assert.match(ad, /DTEND;VALUE=DATE:20261226/)
const adBack = expand({ url: 'a', data: ad }, 'c', from, to)[0]
assert.equal(adBack.allDay, true)

// Serie verschieben: ein Vorkommen +1h → ganze Serie +1h
const comp = new ICAL.Component(ICAL.parse(ics)); registerTimezones(comp)
const master = comp.getAllSubcomponents('vevent')[0]
applyFields(comp, master, { ...evs[0], start: evs[0].start + 3600e3, end: evs[0].end + 3600e3, repeat: 'custom' }, null, evs[0].occurrenceStart)
const moved = expand({ url: 'u', data: comp.toString() }, 'c', from, to)
assert.equal(new Date(moved[0].start).toISOString(), '2026-12-21T09:00:00.000Z')
assert.match(comp.toString(), /RRULE:FREQ=WEEKLY;BYDAY=MO,WE/)

// Abo mit mehreren Terminen
const feed = `BEGIN:VCALENDAR\nVERSION:2.0\nX-WR-CALNAME:Feiertage\nBEGIN:VEVENT\nUID:1\nDTSTART;VALUE=DATE:20261225\nSUMMARY:Weihnachten\nEND:VEVENT\nBEGIN:VEVENT\nUID:2\nDTSTART;VALUE=DATE:20261226\nSUMMARY:Stephanstag\nEND:VEVENT\nEND:VCALENDAR`
const fe = expandFeed(feed, 'sub:x', from, to)
assert.equal(fe.length, 2)
assert.equal(fe[0].end - fe[0].start, 86_400_000)
console.log('OK – alle iCal-Tests bestanden')
