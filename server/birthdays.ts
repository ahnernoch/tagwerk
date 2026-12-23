// Geburtstagskalender aus den iCloud-Kontakten (CardDAV, nur lesen).
// iCloud gibt seinen Geburtstagskalender nicht per CalDAV heraus – darum wie am iPhone aus BDAY der Kontakte erzeugen.

export type Birthday = { uid: string; name: string; month: number; day: number; year?: number }

const unxml = (s: string) =>
  s.replace(/^<!\[CDATA\[|\]\]>$/g, '')
    .replace(/&#13;|&#xD;/gi, '')
    .replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, '&')
const unesc = (s: string) => s.replace(/\\n/gi, ' ').replace(/\\([,;\\])/g, '$1').trim()

/** BDAY-Werte: 1985-03-14, 19850314, 1985-03-14T00:00:00Z, --0314, --03-14, 1604-03-14 (Apple: Jahr unbekannt) */
export function parseBday(v: string, omitYear?: number): { year?: number; month: number; day: number } | null {
  const m = v.trim().match(/^(\d{4}|--)-?(\d{2})-?(\d{2})/)
  if (!m) return null
  const month = +m[2], day = +m[3]
  if (month < 1 || month > 12 || day < 1 || day > 31) return null
  const year = m[1] === '--' ? undefined : +m[1]
  return { month, day, year: year && year !== omitYear && year > 1604 ? year : undefined }
}

export function parseVCards(cards: string[]): Birthday[] {
  const out: Birthday[] = []
  for (const raw of cards) {
    const lines = raw.replace(/\r?\n[ \t]/g, '').split(/\r?\n/)
    const prop = (name: string) => lines.find((l) => new RegExp(`^(?:[\\w-]+\\.)?${name}[;:]`, 'i').test(l))
    const val = (l?: string) => (l ? l.slice(l.indexOf(':', l.search(/[;:]/)) + 1) : '')
    const bl = prop('BDAY')
    if (!bl) continue
    const omit = bl.match(/X-APPLE-OMIT-YEAR=(\d{4})/i)?.[1]
    const b = parseBday(val(bl), omit ? +omit : undefined)
    if (!b) continue
    let name = unesc(val(prop('FN')))
    if (!name) {
      const [last = '', first = ''] = val(prop('N')).split(';').map(unesc)
      name = [first, last].filter(Boolean).join(' ')
    }
    if (!name) name = unesc(val(prop('ORG')).split(';')[0]) || 'Unbekannt'
    const uid = unesc(val(prop('UID'))) || name + b.month + b.day
    out.push({ uid, name, ...b })
  }
  return out
}

/** Ganztägige Termine im Zeitraum (lokale Zeit) */
export function birthdayEvents(list: Birthday[], calendarUrl: string, from: number, to: number) {
  const out: Record<string, unknown>[] = []
  const y0 = new Date(from).getFullYear(), y1 = new Date(to).getFullYear()
  for (const b of list) {
    for (let y = y0; y <= y1; y++) {
      const leap = (y % 4 === 0 && y % 100 !== 0) || y % 400 === 0
      const day = b.month === 2 && b.day === 29 && !leap ? 28 : b.day
      const start = new Date(y, b.month - 1, day).getTime()
      const end = new Date(y, b.month - 1, day + 1).getTime()
      if (end <= from || start >= to) continue
      const age = b.year ? y - b.year : undefined
      out.push({
        id: `${calendarUrl}:${b.uid}:${y}`,
        url: '',
        calendarUrl,
        recurring: false,
        occurrenceStart: start,
        title: `🎁 ${b.name}`,
        notes: age && age > 0 ? `wird ${age} (geboren ${b.day}.${b.month}.${b.year})` : undefined,
        allDay: true,
        start,
        end,
        repeat: 'yearly',
        alarms: [],
        attendees: [],
        travelMin: 0,
      })
    }
  }
  return out
}

export type Contact = { name: string; email: string }
/** Name + E-Mail-Adressen (für Vorschläge beim Einladen) */
export function parseEmails(cards: string[]): Contact[] {
  const out: Contact[] = []
  for (const raw of cards) {
    const lines = raw.replace(/\r?\n[ \t]/g, '').split(/\r?\n/)
    const fn = lines.find((l) => /^(?:[\w-]+\.)?FN[;:]/i.test(l))
    let name = fn ? unesc(fn.slice(fn.indexOf(':') + 1)) : ''
    if (!name) {
      const n = lines.find((l) => /^(?:[\w-]+\.)?N[;:]/i.test(l))
      const [last = '', first = ''] = (n ? n.slice(n.indexOf(':') + 1) : '').split(';').map(unesc)
      name = [first, last].filter(Boolean).join(' ')
    }
    for (const l of lines) {
      if (!/^(?:[\w-]+\.)?EMAIL[;:]/i.test(l)) continue
      const email = unesc(l.slice(l.indexOf(':', l.search(/[;:]/)) + 1)).replace(/^mailto:/i, '')
      if (/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email)) out.push({ name, email })
    }
  }
  return out
}

/** Alle Kontakte mit Geburtstag aus dem CardDAV-Konto holen */
export async function fetchBirthdays(base: string, auth: string): Promise<Birthday[]> {
  return parseVCards(await fetchCards(base, auth))
}

/** Alle vCards aus dem CardDAV-Konto holen */
export async function fetchCards(base: string, auth: string): Promise<string[]> {
  const req = async (url: string, method: string, depth: string, body: string) => {
    const r = await fetch(url, { method, headers: { Authorization: auth, Depth: depth, 'Content-Type': 'application/xml; charset=utf-8' }, body })
    if (r.status === 401) throw new Error('Kontakte: Anmeldung abgelehnt')
    if (!r.ok && r.status !== 207) throw new Error(`Kontakte nicht erreichbar (${r.status})`)
    return { text: await r.text(), url: r.url || url }
  }
  const href = (x: string, tag: string) => x.match(new RegExp(`${tag}[^>]*>\\s*<(?:\\w+:)?href[^>]*>([^<]+)<`))?.[1]?.trim()

  const p = await req(base, 'PROPFIND', '0', '<d:propfind xmlns:d="DAV:"><d:prop><d:current-user-principal/></d:prop></d:propfind>')
  const principal = href(p.text, 'current-user-principal')
  if (!principal) throw new Error('Kontakte: kein Benutzer gefunden')
  const purl = new URL(principal, p.url).href
  const h = await req(purl, 'PROPFIND', '0',
    '<d:propfind xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav"><d:prop><card:addressbook-home-set/></d:prop></d:propfind>')
  const home = href(h.text, 'addressbook-home-set')
  if (!home) throw new Error('Kontakte: kein Adressbuch gefunden')
  const hurl = new URL(home, purl).href
  const l = await req(hurl, 'PROPFIND', '1', '<d:propfind xmlns:d="DAV:"><d:prop><d:resourcetype/></d:prop></d:propfind>')
  const books = [...l.text.matchAll(/<(?:\w+:)?response\b[\s\S]*?<\/(?:\w+:)?response>/g)]
    .map((m) => m[0])
    .filter((r) => /<(?:\w+:)?addressbook[\s/>]/.test(r))
    .map((r) => new URL(r.match(/<(?:\w+:)?href[^>]*>([^<]+)</)![1].trim(), hurl).href)

  const all: string[] = []
  for (const book of books) {
    const q = await req(book, 'REPORT', '1',
      '<card:addressbook-query xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav"><d:prop><d:getetag/><card:address-data/></d:prop></card:addressbook-query>')
    const cards = [...q.text.matchAll(/<(?:\w+:)?address-data[^>]*>([\s\S]*?)<\/(?:\w+:)?address-data>/g)].map((m) => unxml(m[1]))
    all.push(...cards)
  }
  return all
}
