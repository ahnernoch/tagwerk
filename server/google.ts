// Google-Anmeldung (OAuth 2 für Desktop-Programme: Browser + lokale Rücksprungadresse + PKCE)
import http from 'node:http'
import { createHash, randomBytes } from 'node:crypto'
import type { AddressInfo } from 'node:net'

type App = { clientId: string; clientSecret: string }
const SCOPE = 'openid email https://www.googleapis.com/auth/calendar'
const b64url = (b: Buffer) => b.toString('base64').replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')

const page = (msg: string) =>
  `<!doctype html><meta charset="utf-8"><title>Tagwerk</title><body style="font-family:system-ui;display:grid;place-items:center;height:90vh;color:#22252b">` +
  `<div style="text-align:center"><div style="font-size:40px">📅</div><h2>${msg}</h2><p>Du kannst dieses Fenster schließen und zu Tagwerk zurückkehren.</p></div>`

export function googleAuth(app: App, openExternal: (url: string) => void): Promise<{ email: string; refreshToken: string }> {
  return new Promise((resolve, reject) => {
    const verifier = b64url(randomBytes(32))
    const challenge = b64url(createHash('sha256').update(verifier).digest())
    const state = b64url(randomBytes(16))
    let redirect = ''
    const timer = setTimeout(() => {
      server.close()
      reject(new Error('Google-Anmeldung abgebrochen (Zeit abgelaufen)'))
    }, 5 * 60_000)

    const server = http.createServer(async (req, res) => {
      const u = new URL(req.url ?? '/', redirect)
      if (u.pathname !== '/') return res.writeHead(404).end()
      const code = u.searchParams.get('code')
      const err = u.searchParams.get('error')
      if (u.searchParams.get('state') !== state || (!code && !err)) return res.writeHead(400).end()
      clearTimeout(timer)
      server.close()
      if (err || !code) {
        res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' }).end(page('Anmeldung abgebrochen'))
        return reject(new Error('Google-Anmeldung abgebrochen'))
      }
      try {
        const r = await fetch('https://oauth2.googleapis.com/token', {
          method: 'POST',
          headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
          body: new URLSearchParams({
            code,
            client_id: app.clientId,
            client_secret: app.clientSecret,
            redirect_uri: redirect,
            grant_type: 'authorization_code',
            code_verifier: verifier,
          }),
        })
        const tok = await r.json()
        if (!r.ok || !tok.refresh_token) throw new Error(tok.error_description || tok.error || 'kein Refresh-Token erhalten')
        const payload = JSON.parse(Buffer.from(String(tok.id_token).split('.')[1], 'base64url').toString('utf8'))
        res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' }).end(page('Google-Kalender verbunden ✓'))
        resolve({ email: payload.email, refreshToken: tok.refresh_token })
      } catch (e) {
        res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' }).end(page('Anmeldung fehlgeschlagen'))
        reject(new Error('Google-Anmeldung fehlgeschlagen: ' + (e as Error).message))
      }
    })
    server.listen(0, '127.0.0.1', () => {
      redirect = `http://127.0.0.1:${(server.address() as AddressInfo).port}/`
      const url =
        'https://accounts.google.com/o/oauth2/v2/auth?' +
        new URLSearchParams({
          client_id: app.clientId,
          redirect_uri: redirect,
          response_type: 'code',
          scope: SCOPE,
          access_type: 'offline',
          prompt: 'consent',
          code_challenge: challenge,
          code_challenge_method: 'S256',
          state,
        })
      openExternal(url)
    })
  })
}

export async function googleAccessToken(app: App, refreshToken: string) {
  const r = await fetch('https://oauth2.googleapis.com/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ client_id: app.clientId, client_secret: app.clientSecret, refresh_token: refreshToken, grant_type: 'refresh_token' }),
  })
  const tok = await r.json()
  if (!r.ok) {
    if (tok.error === 'invalid_grant') throw new Error('GOOGLE_RELOGIN: Google-Anmeldung abgelaufen')
    throw new Error('Google: ' + (tok.error_description || tok.error || r.status) + ' – bitte Google-Konto neu verbinden')
  }
  return { token: String(tok.access_token), exp: Date.now() + Number(tok.expires_in ?? 3600) * 1000 }
}
