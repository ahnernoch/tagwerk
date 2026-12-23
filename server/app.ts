// Kalender-Brücke: iCloud + Google (CalDAV, lesen & schreiben) und Abos (webcal/ics, nur lesen).
// Wird im Desktop-Programm und im Server-Modus benutzt.
import express from 'express'
import { birthdayEvents, fetchCards, parseEmails, parseVCards, type Birthday, type Contact } from './birthdays.ts'
import { existsSync } from 'node:fs'
import path from 'node:path'
import { randomUUID } from 'node:crypto'
import { createDAVClient } from 'tsdav'
import ICAL from 'ical.js'
import { applyFields, expand, expandFeed, newCalendar, registerTimezones, type Fields } from './ical.ts'
import { googleAuth, googleAccessToken } from './google.ts'

export type Account =
  | { id: string; kind: 'icloud'; user: string; pass: string }
  | { id: string; kind: 'google'; email: string; refreshToken: string }
export type Sub = { id: string; url: string; name: string; color: string }
export type GoogleApp = { clientId: string; clientSecret: string }

/** Speicher für Konten, Abos und Google-Zugangsschlüssel (Desktop: verschlüsselt auf dem PC) */
export type Store = {
  accounts: () => Account[]
  setAccounts?: (a: Account[]) => void
  subs: () => Sub[]
  setSubs?: (s: Sub[]) => void
  googleApp?: () => GoogleApp | null
  setGoogleApp?: (g: GoogleApp | null) => void
  /** Desktop: Link im normalen Browser öffnen (für Google-Anmeldung) */
  openExternal?: (url: string) => void
}

// TAGWERK_TEST_CALDAV: nur für automatische Tests (eigener Test-Server)
const ICLOUD = process.env.TAGWERK_TEST_CALDAV || 'https://caldav.icloud.com/'
const CONTACTS = process.env.TAGWERK_TEST_CARDDAV || 'https://contacts.icloud.com/'
const GOOGLE = 'https://apidata.googleusercontent.com/caldav/v2/'

export function createApp(store: Store, distDir?: string, token?: string) {
  type Client = Awaited<ReturnType<typeof createDAVClient>>
  type DavCal = Awaited<ReturnType<Client['fetchCalendars']>>[number]
  type Rt = { client?: Client; clientAt: number; calendars: DavCal[]; me?: string; bearer?: { token: string; exp: number }; error?: string }

  const rt = new Map<string, Rt>()
  const R = (a: Account) => {
    let r = rt.get(a.id)
    if (!r) rt.set(a.id, (r = { clientAt: 0, calendars: [] }))
    return r
  }
  const label = (a: Account) => (a.kind === 'icloud' ? a.user : a.email)

  async function authHeader(a: Account): Promise<string> {
    if (a.kind === 'icloud') return 'Basic ' + Buffer.from(a.user + ':' + a.pass).toString('base64')
    const r = R(a)
    if (!r.bearer || r.bearer.exp < Date.now() + 60_000) {
      const app = store.googleApp?.()
      if (!app) throw new Error('Google-Zugangsschlüssel fehlt')
      r.bearer = await googleAccessToken(app, a.refreshToken)
    }
    return 'Bearer ' + r.bearer.token
  }

  async function getClient(a: Account) {
    const r = R(a)
    // Google-Token läuft nach 1 h ab → Client regelmäßig neu anlegen
    if (!r.client || (a.kind === 'google' && Date.now() - r.clientAt > 45 * 60_000)) {
      const auth = await authHeader(a)
      r.client = await createDAVClient({
        serverUrl: a.kind === 'icloud' ? ICLOUD : GOOGLE,
        credentials: a.kind === 'icloud' ? { username: a.user, password: a.pass } : { username: a.email },
        authMethod: a.kind === 'icloud' ? 'Basic' : 'Custom',
        authFunction: async () => ({ authorization: auth }),
        defaultAccountType: 'caldav',
      })
      r.clientAt = Date.now()
    }
    return r.client
  }

  async function loadCalendars(a: Account, force = false) {
    const r = R(a)
    if (force || !r.calendars.length) {
      const c = await getClient(a)
      r.calendars = (await c.fetchCalendars()).filter((cal) => !cal.components || cal.components.includes('VEVENT'))
    }
    return r.calendars
  }

  /** Konto + Kalender zu einer Kalender-URL */
  async function findCal(url: string) {
    for (const a of store.accounts()) {
      const cals = await loadCalendars(a)
      const cal = cals.find((c) => c.url === url)
      if (cal) return { a, cal }
    }
    throw new Error('Kalender nicht gefunden – bitte neu abgleichen')
  }

  /** Eigene Kalenderadresse (Organisator bei Einladungen) */
  async function myAddress(a: Account): Promise<string> {
    const r = R(a)
    if (r.me) return r.me
    if (a.kind === 'google') return (r.me = a.email)
    try {
      const auth = await authHeader(a)
      const pf = async (url: string, body: string) =>
        (await fetch(url, { method: 'PROPFIND', headers: { Authorization: auth, Depth: '0', 'Content-Type': 'application/xml' }, body })).text()
      const x = await pf(ICLOUD, '<d:propfind xmlns:d="DAV:"><d:prop><d:current-user-principal/></d:prop></d:propfind>')
      const principal = x.match(/current-user-principal>\s*<(?:\w+:)?href[^>]*>([^<]+)</)?.[1]
      if (principal) {
        const y = await pf(new URL(principal, ICLOUD).href,
          '<d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop><c:calendar-user-address-set/></d:prop></d:propfind>')
        const mails = [...y.matchAll(/<(?:\w+:)?href[^>]*>mailto:([^<]+)</g)].map((m) => m[1].trim())
        r.me = mails.find((m) => m.toLowerCase() === a.user.toLowerCase()) ?? mails[0]
      }
    } catch {
      /* Fallback unten */
    }
    return (r.me ??= a.user)
  }

  /** Termin direkt per GET holen (robuster als multiget) */
  async function getObject(a: Account, url: string) {
    const res = await fetch(url, { headers: { Authorization: await authHeader(a) } })
    if (res.status === 404) return null
    if (!res.ok) throw new Error(`Termin konnte nicht geladen werden (${res.status})`)
    return { data: await res.text(), etag: res.headers.get('etag') ?? undefined }
  }

  // ---------- Abos ----------
  const subCache = new Map<string, { at: number; data: string }>()
  async function fetchSub(sub: Sub, force = false) {
    const hit = subCache.get(sub.id)
    if (hit && !force && Date.now() - hit.at < 15 * 60_000) return hit.data
    const r = await fetch(sub.url.replace(/^webcals?:\/\//i, 'https://'), { headers: { 'User-Agent': 'Tagwerk-Kalender' } })
    if (!r.ok) throw new Error(`Abo nicht erreichbar (${r.status})`)
    const data = await r.text()
    if (!/BEGIN:VCALENDAR/.test(data)) throw new Error('Unter diesem Link ist kein Kalender (.ics)')
    subCache.set(sub.id, { at: Date.now(), data })
    return data
  }

  // ---------- Geburtstage (iCloud-Kontakte) ----------
  const cardCache = new Map<string, { at: number; list: Birthday[] | null; contacts: Contact[] }>()
  async function contactsOf(a: Account, force = false) {
    if (a.kind !== 'icloud') return null
    const hit = cardCache.get(a.id)
    if (hit && !force && Date.now() - hit.at < (hit.list ? 6 * 3600_000 : 30 * 60_000)) return hit
    let entry = hit ?? { at: 0, list: null, contacts: [] }
    try {
      const cards = await fetchCards(CONTACTS, await authHeader(a))
      entry = { at: Date.now(), list: parseVCards(cards), contacts: parseEmails(cards) }
    } catch {
      entry = { ...entry, at: Date.now() } // Kontakte nicht erreichbar → alten Stand behalten
    }
    cardCache.set(a.id, entry)
    return entry
  }
  const birthdays = async (a: Account, force = false) => (await contactsOf(a, force))?.list ?? null

  const app = express()
  app.use(express.json())
  // Desktop-Modus: nur das eigene Fenster (mit Cookie-Schlüssel) darf die Brücke benutzen
  if (token) {
    app.use('/api', (req, res, next) => {
      if ((req.headers.cookie ?? '').split(/;\s*/).includes('tk=' + token)) return next()
      res.status(403).json({ error: 'forbidden' })
    })
  }

  const wrap =
    (fn: (req: express.Request) => Promise<unknown>) =>
    async (req: express.Request, res: express.Response) => {
      try {
        res.json(await fn(req))
      } catch (e) {
        const msg = e instanceof Error ? e.message : String(e)
        if (/401|Unauthorized|invalid_grant/i.test(msg)) rt.clear()
        res.status(/412|Precondition/i.test(msg) ? 409 : 500).json({ error: msg })
      }
    }

  app.get('/api/status', (_req, res) => {
    res.json({
      configured: store.accounts().length > 0 || store.subs().length > 0,
      accounts: store.accounts().map((a) => ({ id: a.id, kind: a.kind, label: label(a), error: R(a).error })),
      canLogin: !!store.setAccounts,
      canGoogle: !!store.openExternal,
      googleApp: !!store.googleApp?.(),
    })
  })

  // ---------- Konten ----------
  app.post(
    '/api/accounts/icloud',
    wrap(async (req) => {
      if (!store.setAccounts) throw new Error('Anmeldung hier nicht möglich (Zugangsdaten stehen in .env)')
      const user = String(req.body.user ?? '').trim()
      const pass = String(req.body.pass ?? '').replace(/\s/g, '')
      if (!user || !pass) throw new Error('Apple-ID und Passwort eingeben')
      const acc: Account = { id: randomUUID().slice(0, 8), kind: 'icloud', user, pass }
      try {
        await loadCalendars(acc, true)
      } catch {
        rt.delete(acc.id)
        throw new Error('Anmeldung fehlgeschlagen – Apple-ID oder app-spezifisches Passwort falsch?')
      }
      store.setAccounts([...store.accounts().filter((a) => !(a.kind === 'icloud' && a.user === user)), acc])
      return { ok: true }
    }),
  )

  app.post(
    '/api/google-app',
    wrap(async (req) => {
      const clientId = String(req.body.clientId ?? '').trim()
      const clientSecret = String(req.body.clientSecret ?? '').trim()
      if (!/\.apps\.googleusercontent\.com$/.test(clientId) || !clientSecret) throw new Error('Client-ID (…apps.googleusercontent.com) und Clientschlüssel eintragen')
      store.setGoogleApp?.({ clientId, clientSecret })
      return { ok: true }
    }),
  )

  app.post(
    '/api/accounts/google',
    wrap(async () => {
      const g = store.googleApp?.()
      if (!g || !store.openExternal || !store.setAccounts) throw new Error('Google-Anmeldung nur im Desktop-Programm mit Zugangsschlüssel')
      const { email, refreshToken } = await googleAuth(g, store.openExternal)
      const acc: Account = { id: randomUUID().slice(0, 8), kind: 'google', email, refreshToken }
      try {
        await loadCalendars(acc, true)
      } catch (e) {
        rt.delete(acc.id)
        throw new Error('Google-Kalender nicht erreichbar: ' + (e as Error).message + ' (CalDAV-API im Google-Projekt aktiviert?)')
      }
      store.setAccounts([...store.accounts().filter((a) => !(a.kind === 'google' && a.email === email)), acc])
      return { ok: true }
    }),
  )

  app.delete(
    '/api/accounts',
    wrap(async (req) => {
      store.setAccounts?.(store.accounts().filter((a) => a.id !== req.query.id))
      rt.delete(String(req.query.id))
      return { ok: true }
    }),
  )

  // ---------- Kontakte (Vorschläge beim Einladen) ----------
  app.get(
    '/api/contacts',
    wrap(async () => {
      const all = (await Promise.all(store.accounts().map((a) => contactsOf(a)))).flatMap((e) => e?.contacts ?? [])
      const seen = new Set<string>()
      return all.filter((c) => !seen.has(c.email.toLowerCase()) && seen.add(c.email.toLowerCase()))
    }),
  )

  // ---------- Kalender & Termine ----------
  app.get(
    '/api/calendars',
    wrap(async (req) => {
      const force = req.query.refresh === '1'
      if (force) subCache.clear()
      const out: { url: string; name: string; color: string; readOnly: boolean; account: string; kind: string }[] = []
      for (const a of store.accounts()) {
        try {
          const cals = await loadCalendars(a, force)
          R(a).error = undefined
          for (const c of cals)
            out.push({
              url: c.url,
              name: typeof c.displayName === 'string' ? c.displayName : a.kind === 'icloud' ? 'iCloud' : 'Google',
              color: (typeof c.calendarColor === 'string' ? c.calendarColor.slice(0, 7) : '') || (a.kind === 'google' ? '#1a73e8' : '#a259d9'),
              readOnly: false,
              account: label(a),
              kind: a.kind,
            })
        } catch (e) {
          R(a).error = (e as Error).message
        }
      }
      await Promise.all(store.accounts().map(async (a) => {
        if (await birthdays(a, force)) out.push({ url: 'bday:' + a.id, name: 'Geburtstage', color: '#30a46c', readOnly: true, account: label(a), kind: 'birthdays' })
      }))
      for (const s of store.subs()) out.push({ url: 'sub:' + s.id, name: s.name, color: s.color, readOnly: true, account: 'Abos', kind: 'sub' })
      return out
    }),
  )

  app.get(
    '/api/events',
    wrap(async (req) => {
      const from = Number(req.query.from), to = Number(req.query.to)
      const tasks: Promise<unknown[]>[] = []
      for (const a of store.accounts()) {
        tasks.push(
          (async () => {
            try {
              const c = await getClient(a)
              const cals = await loadCalendars(a)
              const lists = await Promise.all(
                cals.map(async (cal) => {
                  const objs = await c.fetchCalendarObjects({
                    calendar: cal,
                    timeRange: { start: new Date(from).toISOString(), end: new Date(to).toISOString() },
                  })
                  return objs.flatMap((o) => expand(o, cal.url, from, to))
                }),
              )
              R(a).error = undefined
              return lists.flat()
            } catch (e) {
              R(a).error = (e as Error).message
              return []
            }
          })(),
        )
      }
      for (const a of store.accounts())
        tasks.push(birthdays(a).then((l) => (l ? birthdayEvents(l, 'bday:' + a.id, from, to) : [])).catch(() => []))
      for (const s of store.subs())
        tasks.push(fetchSub(s).then((d) => expandFeed(d, 'sub:' + s.id, from, to)).catch(() => []))
      return (await Promise.all(tasks)).flat()
    }),
  )

  const fieldsOf = (b: Record<string, unknown>): Fields => ({
    title: String(b.title ?? ''),
    location: b.location as string | undefined,
    link: b.link as string | undefined,
    notes: b.notes as string | undefined,
    allDay: !!b.allDay,
    start: Number(b.start),
    end: Number(b.end),
    repeat: (b.repeat as Fields['repeat']) ?? 'none',
    repeatUntil: (b.repeatUntil as string) || undefined,
    alarms: Array.isArray(b.alarms) ? b.alarms.map(Number) : [],
    attendees: Array.isArray(b.attendees) ? (b.attendees as Fields['attendees']) : [],
    travelMin: Number(b.travelMin ?? 0),
  })

  app.post(
    '/api/events',
    wrap(async (req) => {
      const { a, cal } = await findCal(String(req.body.calendarUrl))
      const c = await getClient(a)
      const uid = randomUUID()
      const f = fieldsOf(req.body)
      const me = f.attendees.length ? await myAddress(a) : null
      const res = await c.createCalendarObject({ calendar: cal, filename: `${uid}.ics`, iCalString: newCalendar(uid, f, me) })
      if (!res.ok) throw new Error(`Anlegen fehlgeschlagen (${res.status})`)
      return { ok: true }
    }),
  )

  app.put(
    '/api/events',
    wrap(async (req) => {
      const { url, calendarUrl, occurrenceStart, recurring } = req.body
      const { a } = await findCal(String(calendarUrl))
      const c = await getClient(a)
      const obj = await getObject(a, url)
      if (!obj) throw new Error('Termin nicht mehr vorhanden')
      const comp = new ICAL.Component(ICAL.parse(obj.data))
      registerTimezones(comp)
      const master = comp.getAllSubcomponents('vevent').find((v) => !v.hasProperty('recurrence-id'))
      if (!master) throw new Error('Termin nicht lesbar')
      const f = fieldsOf(req.body)
      // Serie: ganze Serie ändern (Zeitverschiebung relativ zum bearbeiteten Vorkommen)
      applyFields(comp, master, f, await myAddress(a), recurring && master.hasProperty('rrule') ? Number(occurrenceStart) : undefined)
      const res = await c.updateCalendarObject({ calendarObject: { url, etag: obj.etag, data: comp.toString() } })
      if (!res.ok) throw new Error(`Speichern fehlgeschlagen (${res.status})`)
      return { ok: true }
    }),
  )

  app.delete(
    '/api/events',
    wrap(async (req) => {
      const url = String(req.query.url)
      const { a } = await findCal(String(req.query.calendarUrl))
      const c = await getClient(a)
      const obj = await getObject(a, url)
      if (!obj) return { ok: true }
      const res = await c.deleteCalendarObject({ calendarObject: { url, etag: obj.etag } })
      if (!res.ok && res.status !== 404) throw new Error(`Löschen fehlgeschlagen (${res.status})`)
      return { ok: true }
    }),
  )

  // ---------- Abos ----------
  app.post(
    '/api/subscriptions',
    wrap(async (req) => {
      if (!store.setSubs) throw new Error('Abos hier nicht möglich')
      const raw = String(req.body.url ?? '').trim()
      if (!/^(https?|webcals?):\/\//i.test(raw)) throw new Error('Bitte einen Link mit webcal:// oder https:// eingeben')
      const sub: Sub = {
        id: randomUUID().slice(0, 8),
        url: raw.replace(/^webcals?:\/\//i, 'https://'),
        name: String(req.body.name ?? '').trim(),
        color: String(req.body.color || '#1aa3b8'),
      }
      const data = await fetchSub(sub, true)
      if (!sub.name) sub.name = data.match(/X-WR-CALNAME:(.+)/)?.[1].trim() || 'Abo'
      store.setSubs([...store.subs(), sub])
      return sub
    }),
  )
  app.delete(
    '/api/subscriptions',
    wrap(async (req) => {
      store.setSubs?.(store.subs().filter((x) => x.id !== req.query.id))
      return { ok: true }
    }),
  )

  if (distDir && existsSync(distDir)) {
    app.use(express.static(distDir))
    app.get(/^\/(?!api\/).*/, (_req, res) => res.sendFile(path.join(distDir, 'index.html')))
  }
  return app
}
