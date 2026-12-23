// Server-Modus (z. B. Homeserver): iCloud-Zugangsdaten aus .env, Abos in data/subscriptions.json
import { readFileSync, writeFileSync, existsSync, mkdirSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import path from 'node:path'
import { createApp, type Account, type Sub } from './app.ts'

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const envFile = path.join(root, '.env')
if (existsSync(envFile)) {
  for (const line of readFileSync(envFile, 'utf8').split('\n')) {
    const m = line.match(/^\s*([A-Z_]+)\s*=\s*(.*)\s*$/)
    if (m && !process.env[m[1]]) process.env[m[1]] = m[2].replace(/^["']|["']$/g, '')
  }
}
const user = process.env.ICLOUD_USER ?? ''
const pass = process.env.ICLOUD_APP_PASSWORD ?? ''
const PORT = Number(process.env.PORT ?? 8787)
const accounts: Account[] = user && pass ? [{ id: 'env', kind: 'icloud', user, pass }] : []

const dataDir = path.join(root, 'data')
mkdirSync(dataDir, { recursive: true })
const subsFile = path.join(dataDir, 'subscriptions.json')
let subs: Sub[] = existsSync(subsFile) ? JSON.parse(readFileSync(subsFile, 'utf8')) : []

createApp(
  {
    accounts: () => accounts,
    subs: () => subs,
    setSubs: (s) => {
      subs = s
      writeFileSync(subsFile, JSON.stringify(s, null, 2))
    },
  },
  path.join(root, 'dist'),
).listen(PORT, '0.0.0.0', () => console.log(`Tagwerk läuft auf http://0.0.0.0:${PORT}`))
