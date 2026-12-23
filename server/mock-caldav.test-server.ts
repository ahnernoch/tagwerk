// Minimaler CalDAV-Server nur für Tests (verhält sich in den genutzten Teilen wie iCloud)
import http from 'node:http'

const objs = new Map<string, { data: string; etag: number }>()
let etagN = 1
let calColor = '#FF9500FF'
const CAL = '/123/calendars/home/'
const xml = (body: string) => `<?xml version="1.0" encoding="UTF-8"?><d:multistatus xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav" xmlns:cs="http://calendarserver.org/ns/" xmlns:a="http://apple.com/ns/ical/">${body}</d:multistatus>`
const resp = (href: string, props: string) => `<d:response><d:href>${href}</d:href><d:propstat><d:prop>${props}</d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>`
const esc = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;')
export const log: string[] = []
const VCARDS = [
  'BEGIN:VCARD\r\nVERSION:3.0\r\nUID:c1\r\nN:Rossi;Sandro;;;\r\nFN:Sandro Rossi\r\nitem1.EMAIL;type=INTERNET;type=pref:sandro@example.com\r\nEMAIL;type=WORK:s.rossi@firma.example\r\nBDAY;VALUE=date:1985-01-21\r\nEND:VCARD\r\n',
  'BEGIN:VCARD\r\nVERSION:3.0\r\nUID:c2\r\nN:Fonseca;Toni;;;\r\nFN:Toni Fonseca\r\nBDAY;X-APPLE-OMIT-YEAR=1604:1604-12-24\r\nEND:VCARD\r\n',
  'BEGIN:VCARD\r\nVERSION:3.0\r\nUID:c3\r\nFN:Ohne Geburtstag\r\nEND:VCARD\r\n',
]

export function startMock(port: number, seed: Record<string, string> = {}) {
  for (const [k, v] of Object.entries(seed)) objs.set(CAL + k, { data: v, etag: etagN++ })
  const srv = http.createServer((req, res) => {
    let body = ''
    req.on('data', (c) => (body += c))
    req.on('end', () => {
      const url = decodeURIComponent(new URL(req.url ?? '/', 'http://x').pathname)
      log.push(req.method + ' ' + url)
      if (req.headers.authorization !== 'Basic ' + Buffer.from('ich@icloud.com:pw').toString('base64')) return res.writeHead(401).end()
      const ms = (s: string) => res.writeHead(207, { 'Content-Type': 'application/xml; charset=utf-8' }).end(xml(s))
      if (req.method === 'PROPFIND') {
        if (/current-user-principal/.test(body) && !url.startsWith(CAL)) return ms(resp(url, '<d:current-user-principal><d:href>/123/principal/</d:href></d:current-user-principal>'))
        if (/addressbook-home-set/.test(body)) return ms(resp(url, '<card:addressbook-home-set xmlns:card="urn:ietf:params:xml:ns:carddav"><d:href>/123/carddav/</d:href></card:addressbook-home-set>'))
        if (url === '/123/carddav/')
          return ms(resp('/123/carddav/', '<d:resourcetype><d:collection/></d:resourcetype>') +
            resp('/123/carddav/card/', '<d:resourcetype><d:collection/><card:addressbook xmlns:card="urn:ietf:params:xml:ns:carddav"/></d:resourcetype>'))
        if (/calendar-home-set/.test(body)) return ms(resp(url, '<c:calendar-home-set><d:href>/123/calendars/</d:href></c:calendar-home-set>'))
        if (/calendar-user-address-set/.test(body)) return ms(resp(url, '<c:calendar-user-address-set><d:href>mailto:ich@icloud.com</d:href></c:calendar-user-address-set>'))
        if (url === '/123/calendars/')
          return ms(
            resp('/123/calendars/', '<d:resourcetype><d:collection/></d:resourcetype>') +
              resp(CAL, `<d:resourcetype><d:collection/><c:calendar/></d:resourcetype><d:displayname>Privat</d:displayname><a:calendar-color>${calColor}</a:calendar-color><c:supported-calendar-component-set><c:comp name="VEVENT"/></c:supported-calendar-component-set><cs:getctag>1</cs:getctag><d:sync-token>1</d:sync-token>`),
          )
        return ms(resp(url, '<d:resourcetype><d:collection/></d:resourcetype>'))
      }
      if (req.method === 'REPORT' && url === '/123/carddav/card/')
        return ms(VCARDS.map((v, i) => resp(`/123/carddav/card/c${i}.vcf`, `<d:getetag>"v${i}"</d:getetag><card:address-data xmlns:card="urn:ietf:params:xml:ns:carddav">${esc(v)}</card:address-data>`)).join(''))
      if (req.method === 'REPORT') {
        const list = /calendar-multiget/.test(body)
          ? [...body.matchAll(/<d:href>([^<]+)<\/d:href>/g)].map((m) => decodeURIComponent(m[1]))
          : [...objs.keys()]
        return ms(list.filter((k) => objs.has(k)).map((k) => resp(k, `<d:getetag>"${objs.get(k)!.etag}"</d:getetag><c:calendar-data>${esc(objs.get(k)!.data)}</c:calendar-data>`)).join(''))
      }
      if (req.method === 'GET') {
        const o = objs.get(url)
        if (!o) return res.writeHead(404).end()
        return res.writeHead(200, { 'Content-Type': 'text/calendar', ETag: `"${o.etag}"` }).end(o.data)
      }
      if (req.method === 'PUT') {
        const o = objs.get(url)
        const ifMatch = req.headers['if-match']
        if (req.headers['if-none-match'] === '*' && o) return res.writeHead(412).end()
        if (ifMatch && (!o || ifMatch !== `"${o.etag}"`)) return res.writeHead(412).end()
        objs.set(url, { data: body, etag: etagN++ })
        return res.writeHead(o ? 204 : 201, { ETag: `"${etagN - 1}"` }).end()
      }
      if (req.method === 'DELETE') {
        objs.delete(url)
        return res.writeHead(204).end()
      }
      res.writeHead(405).end()
    })
  })
  srv.listen(port, '127.0.0.1')
  return { srv, objs, CAL }
}
