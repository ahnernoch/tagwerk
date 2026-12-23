// Tests: node server/birthdays.test.ts
import assert from 'node:assert'
import { birthdayEvents, parseBday, parseVCards } from './birthdays.ts'

assert.deepEqual(parseBday('19850314'), { year: 1985, month: 3, day: 14 })
assert.deepEqual(parseBday('1985-03-14T00:00:00Z'), { year: 1985, month: 3, day: 14 })
assert.deepEqual(parseBday('--0314'), { year: undefined, month: 3, day: 14 })
assert.deepEqual(parseBday('--03-14'), { year: undefined, month: 3, day: 14 })
assert.deepEqual(parseBday('1604-03-14', 1604), { year: undefined, month: 3, day: 14 })
assert.equal(parseBday('kaputt'), null)

const cards = parseVCards([
  'BEGIN:VCARD\r\nVERSION:3.0\r\nN:Müller;Markus;;;\r\nFN:\r\nitem1.BDAY:2000-02-29\r\nEND:VCARD',
  'BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Lang\r\n er Name\\, Jr.\r\nBDAY;VALUE=date:1990-07-01\r\nEND:VCARD',
  'BEGIN:VCARD\r\nVERSION:3.0\r\nORG:Firma AG;\r\nBDAY:2010-05-05\r\nEND:VCARD',
])
assert.deepEqual(cards.map((c) => c.name), ['Markus Müller', 'Langer Name, Jr.', 'Firma AG'])

// 29. Februar im Nicht-Schaltjahr → 28.
const ev = birthdayEvents(cards.slice(0, 1), 'bday:x', new Date(2027, 0, 1).getTime(), new Date(2028, 11, 31).getTime())
assert.deepEqual(ev.map((e) => new Date(e.start as number).toDateString()), [new Date(2027, 1, 28).toDateString(), new Date(2028, 1, 29).toDateString()])
assert.equal(ev[0].notes, 'wird 27 (geboren 29.2.2000)')
console.log('OK – Geburtstags-Tests bestanden')
