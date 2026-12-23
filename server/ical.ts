import ICAL from 'ical.js'

export type Repeat = 'none' | 'daily' | 'weekdays' | 'weekly' | 'biweekly' | 'monthly' | 'yearly' | 'custom'
export type Attendee = { email: string; name?: string; status?: string }

/** Bearbeitbare Felder eines Termins (vom Dialog) */
export type Fields = {
  title: string
  location?: string
  link?: string
  notes?: string
  allDay: boolean
  start: number // ms (bei ganztägig: lokale Mitternacht des ersten Tages)
  end: number // ms (bei ganztägig: lokale Mitternacht NACH dem letzten Tag)
  repeat: Repeat
  repeatUntil?: string // YYYY-MM-DD
  alarms: number[] // Minuten vor Beginn (negativ = nach Beginn, z. B. ganztägig 9:00)
  attendees: Attendee[]
  travelMin: number
}

export type OutEvent = Fields & {
  id: string
  url: string
  etag: string
  calendarUrl: string
  recurring: boolean
  occurrenceStart: number
  organizer?: string
}

export function registerTimezones(comp: ICAL.Component) {
  for (const vtz of comp.getAllSubcomponents('vtimezone')) {
    try {
      const tz = new ICAL.Timezone(vtz)
      if (!ICAL.TimezoneService.has(tz.tzid)) ICAL.TimezoneService.register(tz)
    } catch {
      /* defekte Zeitzone ignorieren */
    }
  }
}

const mailto = (v: unknown) => String(v ?? '').replace(/^mailto:/i, '').toLowerCase()

function readRepeat(comp: ICAL.Component): { repeat: Repeat; repeatUntil?: string } {
  const r = comp.getFirstPropertyValue('rrule') as ICAL.Recur | null
  if (!r) return { repeat: 'none' }
  const until = r.until ? r.until.toJSDate() : null
  const repeatUntil = until ? `${until.getFullYear()}-${String(until.getMonth() + 1).padStart(2, '0')}-${String(until.getDate()).padStart(2, '0')}` : undefined
  const parts = Object.keys(r.parts ?? {})
  const byday = (r.parts?.BYDAY ?? []) as string[]
  const iv = r.interval || 1
  if (r.count) return { repeat: 'custom' }
  if (r.freq === 'WEEKLY' && byday.join(',') === 'MO,TU,WE,TH,FR' && iv === 1) return { repeat: 'weekdays', repeatUntil }
  const simple = parts.length === 0 || (parts.length === 1 && byday.length === 1)
  if (!simple) return { repeat: 'custom' }
  if (r.freq === 'DAILY' && iv === 1) return { repeat: 'daily', repeatUntil }
  if (r.freq === 'WEEKLY' && iv === 1) return { repeat: 'weekly', repeatUntil }
  if (r.freq === 'WEEKLY' && iv === 2) return { repeat: 'biweekly', repeatUntil }
  if (r.freq === 'MONTHLY' && iv === 1 && !byday.length) return { repeat: 'monthly', repeatUntil }
  if (r.freq === 'YEARLY' && iv === 1 && !byday.length) return { repeat: 'yearly', repeatUntil }
  return { repeat: 'custom' }
}

function readDetails(comp: ICAL.Component) {
  const alarms: number[] = []
  for (const a of comp.getAllSubcomponents('valarm')) {
    const t = a.getFirstPropertyValue('trigger')
    if (t instanceof ICAL.Duration) alarms.push(Math.round(-t.toSeconds() / 60))
  }
  const attendees: Attendee[] = comp.getAllProperties('attendee').map((p) => ({
    email: mailto(p.getFirstValue()),
    name: (p.getParameter('cn') as string) || undefined,
    status: String(p.getParameter('partstat') ?? 'NEEDS-ACTION').toLowerCase(),
  }))
  const travel = comp.getFirstPropertyValue('x-apple-travel-duration')
  let travelMin = 0
  try {
    if (travel) travelMin = Math.round((travel instanceof ICAL.Duration ? travel : ICAL.Duration.fromString(String(travel))).toSeconds() / 60)
  } catch {
    /* ignorieren */
  }
  const org = comp.getFirstPropertyValue('organizer')
  return {
    location: (comp.getFirstPropertyValue('location') as string) || undefined,
    link: (comp.getFirstPropertyValue('url') as string) || undefined,
    notes: (comp.getFirstPropertyValue('description') as string) || undefined,
    alarms,
    attendees,
    travelMin,
    organizer: org ? mailto(org) : undefined,
  }
}

/** Zerlegt ein Kalenderobjekt in Einzeltermine im Zeitraum (inkl. Wiederholungen). */
export function expand(obj: { url: string; etag?: string; data?: string }, calendarUrl: string, from: number, to: number): OutEvent[] {
  if (!obj.data) return []
  let comp: ICAL.Component
  try {
    comp = new ICAL.Component(ICAL.parse(obj.data))
  } catch {
    return []
  }
  registerTimezones(comp)
  return expandParsed(comp, obj, calendarUrl, from, to)
}

/** Abo-Kalender (.ics mit vielen Terminen): nach UID aufteilen und einzeln auflösen. */
export function expandFeed(data: string, calendarUrl: string, from: number, to: number): OutEvent[] {
  const root = new ICAL.Component(ICAL.parse(data))
  registerTimezones(root)
  const groups = new Map<string, ICAL.Component[]>()
  for (const ev of root.getAllSubcomponents('vevent')) {
    const uid = String(ev.getFirstPropertyValue('uid') ?? Math.random())
    groups.set(uid, [...(groups.get(uid) ?? []), ev])
  }
  const out: OutEvent[] = []
  for (const [uid, evs] of groups) {
    const vcal = new ICAL.Component('vcalendar')
    for (const e of evs) vcal.addSubcomponent(e)
    try {
      out.push(...expandParsed(vcal, { url: calendarUrl + '/' + uid }, calendarUrl, from, to))
    } catch {
      /* fehlerhaften Termin überspringen */
    }
  }
  return out
}

function expandParsed(comp: ICAL.Component, obj: { url: string; etag?: string }, calendarUrl: string, from: number, to: number): OutEvent[] {
  const out: OutEvent[] = []
  const vevents = comp.getAllSubcomponents('vevent')
  const master = vevents.find((v) => !v.hasProperty('recurrence-id'))
  if (!master) return []
  const event = new ICAL.Event(master)
  for (const ex of vevents) if (ex !== master) event.relateException(ex)
  const base = { url: obj.url, etag: obj.etag ?? '', calendarUrl, ...readRepeat(master) }
  const ms = (t: ICAL.Time) => t.toJSDate().getTime()

  if (!event.isRecurring()) {
    const s = ms(event.startDate)
    let e = event.endDate ? ms(event.endDate) : s
    if (event.startDate.isDate && e <= s) e = s + 86_400_000
    if (e >= from && s <= to)
      out.push({ ...base, ...readDetails(master), id: obj.url, title: event.summary || '(ohne Titel)', start: s, end: Math.max(e, s), allDay: event.startDate.isDate, recurring: false, occurrenceStart: s })
    return out
  }
  const it = event.iterator()
  let next: ICAL.Time | null
  let guard = 0
  while ((next = it.next()) && guard++ < 3000) {
    const occ = event.getOccurrenceDetails(next)
    const s = ms(occ.startDate)
    const e = ms(occ.endDate)
    if (s > to) break
    if (e < from) continue
    out.push({
      ...base,
      ...readDetails(occ.item.component),
      id: obj.url + '#' + next.toString(),
      title: occ.item.summary || '(ohne Titel)',
      start: s,
      end: e,
      allDay: occ.startDate.isDate,
      recurring: true,
      occurrenceStart: ms(occ.recurrenceId),
    })
  }
  return out
}

// ---------- Schreiben ----------

/** Lokale Zeitzone als VTIMEZONE (EU-Sommerzeitregel; sonst feste Abweichung). */
export function localTimezone(): ICAL.Component | null {
  const tzid = Intl.DateTimeFormat().resolvedOptions().timeZone
  if (!tzid || tzid === 'UTC') return null
  const y = new Date().getFullYear()
  const jan = -new Date(y, 0, 1).getTimezoneOffset()
  const jul = -new Date(y, 6, 1).getTimezoneOffset()
  const fmt = (m: number) => `${m < 0 ? '-' : '+'}${String(Math.floor(Math.abs(m) / 60)).padStart(2, '0')}${String(Math.abs(m) % 60).padStart(2, '0')}`
  let body: string
  if (jan === jul) {
    body = `BEGIN:STANDARD\r\nDTSTART:19700101T000000\r\nTZOFFSETFROM:${fmt(jan)}\r\nTZOFFSETTO:${fmt(jan)}\r\nEND:STANDARD`
  } else if (tzid.startsWith('Europe/') && jul > jan) {
    body =
      `BEGIN:DAYLIGHT\r\nDTSTART:19810329T020000\r\nRRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU\r\nTZOFFSETFROM:${fmt(jan)}\r\nTZOFFSETTO:${fmt(jul)}\r\nEND:DAYLIGHT\r\n` +
      `BEGIN:STANDARD\r\nDTSTART:19961027T030000\r\nRRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU\r\nTZOFFSETFROM:${fmt(jul)}\r\nTZOFFSETTO:${fmt(jan)}\r\nEND:STANDARD`
  } else return null
  const c = ICAL.Component.fromString(`BEGIN:VTIMEZONE\r\nTZID:${tzid}\r\n${body}\r\nEND:VTIMEZONE`)
  return c
}

function dateOnly(msLocal: number) {
  const d = new Date(msLocal)
  return ICAL.Time.fromData({ year: d.getFullYear(), month: d.getMonth() + 1, day: d.getDate(), isDate: true })
}

function setWhen(ev: ICAL.Component, name: 'dtstart' | 'dtend', msVal: number, allDay: boolean, tzid: string | null) {
  ev.removeAllProperties(name)
  if (allDay) {
    ev.addPropertyWithValue(name, dateOnly(msVal)) // VALUE=DATE setzt ical.js selbst
    return
  }
  const utc = ICAL.Time.fromJSDate(new Date(msVal), true)
  if (tzid && ICAL.TimezoneService.has(tzid)) {
    const local = utc.convertToZone(ICAL.TimezoneService.get(tzid)!)
    const p = new ICAL.Property(name)
    p.setValue(local)
    p.setParameter('tzid', tzid)
    ev.addProperty(p)
  } else ev.addPropertyWithValue(name, utc)
}

const RRULES: Record<string, string> = {
  daily: 'FREQ=DAILY',
  weekdays: 'FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR',
  weekly: 'FREQ=WEEKLY',
  biweekly: 'FREQ=WEEKLY;INTERVAL=2',
  monthly: 'FREQ=MONTHLY',
  yearly: 'FREQ=YEARLY',
}

function setText(ev: ICAL.Component, name: string, v?: string) {
  if (v && v.trim()) ev.updatePropertyWithValue(name, v.trim())
  else ev.removeAllProperties(name)
}

/**
 * Überträgt die Felder auf ein VEVENT. `shiftFrom`: bei Serien der ursprüngliche Beginn des bearbeiteten Vorkommens –
 * dann wird die ganze Serie um dieselbe Differenz verschoben.
 */
export function applyFields(vcal: ICAL.Component, ev: ICAL.Component, f: Fields, me: string | null, shiftFrom?: number) {
  ev.updatePropertyWithValue('summary', f.title.trim() || '(ohne Titel)')
  setText(ev, 'location', f.location)
  setText(ev, 'url', f.link)
  setText(ev, 'description', f.notes)

  // Zeitzone: vorhandene behalten, sonst lokale verwenden
  const oldStart = ev.getFirstProperty('dtstart')
  let tzid = (oldStart?.getParameter('tzid') as string) || null
  if (!tzid && !f.allDay) {
    const vtz = localTimezone()
    if (vtz) {
      tzid = vtz.getFirstPropertyValue('tzid') as string
      if (!vcal.getAllSubcomponents('vtimezone').some((c) => c.getFirstPropertyValue('tzid') === tzid)) {
        // VTIMEZONE vor die Termine setzen
        const rest = [...vcal.getAllSubcomponents()]
        for (const c of rest) vcal.removeSubcomponent(c)
        vcal.addSubcomponent(vtz)
        for (const c of rest) vcal.addSubcomponent(c)
      }
      registerTimezones(vcal)
    }
  }

  let start = f.start, end = f.end
  if (shiftFrom != null && oldStart) {
    // ganze Serie verschieben
    const masterStart = (ev.getFirstPropertyValue('dtstart') as ICAL.Time).toJSDate().getTime()
    const delta = f.start - shiftFrom
    start = masterStart + delta
    end = start + (f.end - f.start)
  }
  ev.removeAllProperties('duration')
  setWhen(ev, 'dtstart', start, f.allDay, tzid)
  setWhen(ev, 'dtend', f.allDay ? Math.max(end, start + 86_400_000) : end, f.allDay, tzid)

  if (f.repeat !== 'custom') {
    ev.removeAllProperties('rrule')
    if (f.repeat !== 'none') {
      let rule = RRULES[f.repeat]
      if (f.repeatUntil) {
        // bis Ende dieses Tages in der lokalen Zeit; ganztägig als reines Datum (RFC 5545)
        const [y, m, d] = f.repeatUntil.split('-').map(Number)
        rule += ';UNTIL=' + (f.allDay ? f.repeatUntil.replace(/-/g, '') : new Date(y, m - 1, d, 23, 59, 59).toISOString().replace(/[-:]/g, '').replace(/\.\d{3}/, ''))
      }
      ev.addPropertyWithValue('rrule', ICAL.Recur.fromString(rule))
    } else {
      ev.removeAllProperties('exdate')
      ev.removeAllProperties('rdate')
    }
  }

  // Wegzeit (Apple)
  ev.removeAllProperties('x-apple-travel-duration')
  ev.removeAllProperties('x-apple-travel-advisory-behavior')
  if (f.travelMin > 0) {
    ev.addPropertyWithValue('x-apple-travel-duration', ICAL.Duration.fromSeconds(f.travelMin * 60))
  }

  // Hinweise
  for (const a of ev.getAllSubcomponents('valarm')) ev.removeSubcomponent(a)
  for (const m of [...new Set(f.alarms)]) {
    const a = new ICAL.Component('valarm')
    a.addPropertyWithValue('action', 'DISPLAY')
    a.addPropertyWithValue('description', 'Erinnerung')
    a.addPropertyWithValue('trigger', ICAL.Duration.fromSeconds(-m * 60))
    ev.addSubcomponent(a)
  }

  // Eingeladene (nur wenn ich Organisator bin oder es noch keinen gibt)
  const org = ev.getFirstPropertyValue('organizer')
  const iAmOrganizer = !org || (me != null && mailto(org) === me.toLowerCase())
  if (iAmOrganizer) {
    const old = new Map(ev.getAllProperties('attendee').map((p) => [mailto(p.getFirstValue()), p]))
    ev.removeAllProperties('attendee')
    ev.removeAllProperties('organizer')
    const guests = f.attendees.filter((a) => a.email && a.email.toLowerCase() !== me?.toLowerCase())
    if (guests.length && me) {
      ev.addPropertyWithValue('organizer', 'mailto:' + me)
      const self = new ICAL.Property('attendee')
      self.setValue('mailto:' + me)
      self.setParameter('partstat', 'ACCEPTED')
      self.setParameter('role', 'CHAIR')
      self.setParameter('cutype', 'INDIVIDUAL')
      ev.addProperty(self)
      for (const g of guests) {
        const prev = old.get(g.email.toLowerCase())
        if (prev) {
          ev.addProperty(prev)
          continue
        }
        const p = new ICAL.Property('attendee')
        p.setValue('mailto:' + g.email.trim())
        if (g.name) p.setParameter('cn', g.name)
        p.setParameter('partstat', 'NEEDS-ACTION')
        p.setParameter('role', 'REQ-PARTICIPANT')
        p.setParameter('rsvp', 'TRUE')
        p.setParameter('cutype', 'INDIVIDUAL')
        ev.addProperty(p)
      }
    }
  }

  ev.updatePropertyWithValue('dtstamp', ICAL.Time.fromJSDate(new Date(), true))
  ev.updatePropertyWithValue('last-modified', ICAL.Time.fromJSDate(new Date(), true))
  const seq = Number(ev.getFirstPropertyValue('sequence') ?? 0)
  ev.updatePropertyWithValue('sequence', seq + 1)
}

export function newCalendar(uid: string, f: Fields, me: string | null) {
  const vcal = new ICAL.Component('vcalendar')
  vcal.addPropertyWithValue('version', '2.0')
  vcal.addPropertyWithValue('prodid', '-//Tagwerk//DE')
  vcal.addPropertyWithValue('calscale', 'GREGORIAN')
  const ev = new ICAL.Component('vevent')
  ev.addPropertyWithValue('uid', uid)
  ev.addPropertyWithValue('created', ICAL.Time.fromJSDate(new Date(), true))
  vcal.addSubcomponent(ev)
  applyFields(vcal, ev, f, me)
  ev.updatePropertyWithValue('sequence', 0)
  return vcal.toString()
}
