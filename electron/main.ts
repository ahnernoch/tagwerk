// Tagwerk Desktop: kleines Kalenderprogramm für den iCloud-Kalender (Windows)
import { app, BrowserWindow, ipcMain, Menu, nativeImage, nativeTheme, Notification, safeStorage, screen, session, shell, Tray } from 'electron'
import { existsSync, readFileSync, writeFileSync, rmSync } from 'node:fs'
import { randomBytes } from 'node:crypto'
import type { AddressInfo } from 'node:net'
import path from 'node:path'
import { createApp, type Account, type GoogleApp, type Sub } from '../server/app.ts'

if (!app.requestSingleInstanceLock()) app.quit()
const APP_ID = 'de.tagwerk.kalender'
app.setAppUserModelId(APP_ID) // nötig für Windows-Benachrichtigungen
app.commandLine.appendSwitch('lang', 'de-DE') // Datum/Uhrzeit-Felder auf Deutsch

const res = (f: string) => path.join(__dirname, '..', 'build-res', f)
const userFile = (f: string) => path.join(app.getPath('userData'), f)

// ---------- Konten & Schlüssel (Windows: verschlüsselt mit dem Benutzerkonto / DPAPI) ----------
type Secrets = { accounts: Account[]; googleApp: GoogleApp | null }
let secrets: Secrets = { accounts: [], googleApp: null }
function loadSecrets() {
  try {
    if (!existsSync(userFile('konten.bin'))) return
    const raw = readFileSync(userFile('konten.bin'))
    secrets = { ...secrets, ...JSON.parse(safeStorage.isEncryptionAvailable() ? safeStorage.decryptString(raw) : raw.toString('utf8')) }
  } catch {
    /* unlesbar → neu anmelden */
  }
}
function saveSecrets() {
  const json = JSON.stringify(secrets)
  writeFileSync(userFile('konten.bin'), safeStorage.isEncryptionAvailable() ? safeStorage.encryptString(json) : json)
}

// ---------- Einstellungen ----------
type Prefs = {
  remindMin: number // 0 = aus
  widget: boolean
  widgetOnTop: boolean
  widgetBounds?: { x: number; y: number; width: number; height: number }
  hiddenCals?: string[]
  subs?: Sub[]
  theme?: 'system' | 'light' | 'dark'
  /** beim Windows-Start nur das Widget zeigen (Fenster bleibt zu) */
  startHidden?: boolean
  /** Sprache der Oberfläche: auto = wie Windows */
  lang?: 'auto' | 'de' | 'en'
  /** fester Port: die Oberfläche speichert Farben, Namen usw. pro Adresse – bei wechselndem Port gingen sie verloren */
  port?: number
}
let prefs: Prefs = { remindMin: 10, widget: true, widgetOnTop: false, startHidden: true }
try {
  prefs = { ...prefs, ...JSON.parse(readFileSync(userFile('prefs.json'), 'utf8')) }
} catch {
  /* erste Nutzung */
}
const savePrefs = () => writeFileSync(userFile('prefs.json'), JSON.stringify(prefs, null, 2))
// Sprache für Infobereich-Menü und Benachrichtigungen (die Oberfläche selbst regelt das in src/i18n.ts)
const en = () => (prefs.lang && prefs.lang !== 'auto' ? prefs.lang === 'en' : !app.getLocale().toLowerCase().startsWith('de'))
const L = (de: string, english: string) => (en() ? english : de)
const loc = () => (en() ? 'en-GB' : 'de-DE')

let baseUrl = ''
let token = ''
let quitting = false
let win: BrowserWindow | null = null
let widget: BrowserWindow | null = null
let tray: Tray | null = null
let hiddenCals = new Set<string>(prefs.hiddenCals ?? [])

const webPreferences = () => ({ contextIsolation: true, sandbox: true, preload: path.join(__dirname, 'preload.cjs') })

function guard(w: BrowserWindow) {
  w.webContents.setWindowOpenHandler(({ url }) => {
    if (/^https:/.test(url)) shell.openExternal(url)
    return { action: 'deny' }
  })
  w.webContents.on('will-navigate', (e, u) => {
    if (!u.startsWith(baseUrl)) e.preventDefault()
  })
}

function showMain(gotoTime?: number) {
  if (!win) {
    win = new BrowserWindow({
      width: 1280,
      height: 820,
      minWidth: 420,
      minHeight: 400,
      title: 'Tagwerk',
      icon: process.platform === 'win32' ? icoPath() : dayIcon(),
      backgroundColor: nativeTheme.shouldUseDarkColors ? '#17181b' : '#f7f6f3',
      autoHideMenuBar: true,
      show: false,
      webPreferences: webPreferences(),
    })
    guard(win)
    if (process.platform === 'win32')
      win.setAppDetails({ appId: APP_ID, appIconPath: icoPath(), appIconIndex: 0, relaunchCommand: `"${exePath()}"`, relaunchDisplayName: 'Tagwerk' })
    win.on('close', (e) => {
      // Schließen = in den Hintergrund (Erinnerungen + Widget laufen weiter)
      if (!quitting) {
        e.preventDefault()
        win?.hide()
      }
    })
    win.on('closed', () => (win = null))
    const userResize = () => {
      if (grown && Date.now() - ownResize > 800) {
        grown = null
        win?.webContents.send('editor-unlocked')
      }
    }
    win.on('resized', userResize)
    win.on('maximize', userResize)
    win.loadURL(baseUrl)
    win.once('ready-to-show', () => {
      win?.show()
      if (gotoTime) win?.webContents.send('goto', gotoTime)
    })
    return
  }
  if (win.isMinimized()) win.restore()
  win.show()
  win.focus()
  if (gotoTime) win.webContents.send('goto', gotoTime)
}

function showWidget() {
  if (widget) return widget.showInactive()
  const wa = screen.getPrimaryDisplay().workArea
  const b = prefs.widgetBounds ?? { width: 300, height: 380, x: wa.x + wa.width - 316, y: wa.y + wa.height - 396 }
  widget = new BrowserWindow({
    ...b,
    minWidth: 220,
    minHeight: 160,
    frame: false,
    transparent: true,
    resizable: true,
    skipTaskbar: true,
    alwaysOnTop: prefs.widgetOnTop,
    title: 'Tagwerk',
    icon: res('icon-256.png'),
    show: false,
    webPreferences: webPreferences(),
  })
  guard(widget)
  const remember = () => {
    if (widget) {
      prefs.widgetBounds = widget.getBounds()
      savePrefs()
    }
  }
  widget.on('moved', remember)
  widget.on('resized', remember)
  widget.on('closed', () => (widget = null))
  widget.loadURL(baseUrl + '#widget')
  widget.once('ready-to-show', () => widget?.showInactive())
}

function setWidget(on: boolean) {
  prefs.widget = on
  savePrefs()
  if (on) showWidget()
  else widget?.close()
  buildTray()
}

// ---------- Erinnerungen ----------
type Ev = { id: string; title: string; start: number; end: number; allDay: boolean; calendarUrl: string; alarms?: number[]; location?: string }
let upcoming: Ev[] = []
const notified = new Set<string>()

async function fetchUpcoming() {
  if (!secrets.accounts.length && !prefs.subs?.length) return
  try {
    const from = Date.now() - 3600_000, to = Date.now() + 8 * 86_400_000
    const r = await fetch(`${baseUrl}api/events?from=${from}&to=${to}`, { headers: { cookie: 'tk=' + token } })
    if (r.ok) upcoming = await r.json()
    // Google-Anmeldung abgelaufen (Test-Apps: alle 7 Tage) → einmal am Tag Bescheid geben
    const st = await (await fetch(`${baseUrl}api/status`, { headers: { cookie: 'tk=' + token } })).json()
    const g = st.accounts?.find((a: { kind: string; error?: string }) => a.kind === 'google' && /GOOGLE_RELOGIN/.test(a.error ?? ''))
    if (g && Notification.isSupported() && Date.now() - reloginNotified > 20 * 3600_000) {
      reloginNotified = Date.now()
      const n = new Notification({ title: L('Google-Kalender neu anmelden', 'Sign in to Google Calendar again'), body: L(`${g.label}: Anmeldung abgelaufen – klicken und „Mit Google neu anmelden“.`, `${g.label}: sign-in expired – click and choose „Sign in with Google again“.`), icon: res('icon-256.png') })
      n.on('click', () => showMain())
      n.show()
    }
  } catch {
    /* offline – nächster Versuch */
  }
}
let reloginNotified = 0

function checkReminders() {
  if (!Notification.isSupported()) return
  const now = Date.now()
  for (const e of upcoming) {
    if (hiddenCals.has(e.calendarUrl)) continue
    // Hinweise aus dem Termin (wie am iPhone); ohne eigene Hinweise die Standard-Vorlaufzeit (nicht bei ganztägig)
    const triggers = e.alarms?.length ? e.alarms : e.allDay || !prefs.remindMin ? [] : [prefs.remindMin]
    for (const min of triggers) {
      const at = e.start - min * 60_000
      const key = `${e.id}@${e.start}@${min}`
      // fällig und höchstens 5 min verpasst (z. B. PC kurz im Standby)
      if (now >= at && now < at + 5 * 60_000 && !notified.has(key)) {
        notified.add(key)
        const time = new Date(e.start).toLocaleTimeString(loc(), { hour: '2-digit', minute: '2-digit' })
        const mins = Math.round((e.start - now) / 60_000)
        const when = e.allDay
          ? new Date(e.start).toLocaleDateString(loc(), { weekday: 'long', day: 'numeric', month: 'long' }) + L(' (ganztägig)', ' (all day)')
          : mins > 90
            ? new Date(e.start).toLocaleDateString(loc(), { weekday: 'short', day: 'numeric', month: 'short' }) + ', ' + time
            : mins > 0
              ? L(`um ${time} (in ${mins} min)`, `at ${time} (in ${mins} min)`)
              : L(`jetzt (${time})`, `now (${time})`)
        const n = new Notification({
          title: e.title,
          body: when + (e.location ? '\n📍 ' + e.location : ''),
          icon: res('icon-256.png'),
        })
        n.on('click', () => showMain(e.start))
        n.show()
      }
    }
  }
}

// ---------- App-Symbol (Fenster, Taskleiste, Infobereich) ----------
// .ico als echte Datei (nicht im asar) – Windows nimmt sie für Fenster und Taskleisten-Knopf
const icoPath = () => (app.isPackaged ? path.join(process.resourcesPath, 'icon.ico') : res('icon.ico'))
const dayIcon = (small = false) => nativeImage.createFromPath(res(small ? 'icon-32.png' : 'icon-256.png'))

// ---------- Taskleisten-Symbol ----------
function buildTray() {
  if (!tray) {
    tray = new Tray(dayIcon(true))
    tray.setToolTip('Tagwerk')
    tray.on('click', () => showMain())
  }
  const remind = (m: number) => () => {
    prefs.remindMin = m
    savePrefs()
    buildTray()
  }
  const login = autostart()
  tray.setContextMenu(
    Menu.buildFromTemplate([
      { label: L('Kalender öffnen', 'Open calendar'), click: () => showMain() },
      { label: L('Widget anzeigen', 'Show widget'), type: 'checkbox', checked: prefs.widget, click: (i) => setWidget(i.checked) },
      {
        label: L('Widget immer im Vordergrund', 'Widget always on top'),
        type: 'checkbox',
        checked: prefs.widgetOnTop,
        click: (i) => {
          prefs.widgetOnTop = i.checked
          savePrefs()
          widget?.setAlwaysOnTop(i.checked)
        },
      },
      {
        label: L('Standard-Erinnerung (Termine ohne eigene Erinnerung)', 'Default reminder (events without a reminder)'),
        submenu: [0, 5, 10, 15, 30, 60].map((m) => ({
          label: m ? L(`${m} min vorher`, `${m} min before`) : L('Aus', 'Off'),
          type: 'radio' as const,
          checked: prefs.remindMin === m,
          click: remind(m),
        })),
      },
      {
        label: L('Mit Windows starten', 'Start with Windows'),
        type: 'checkbox',
        checked: login,
        click: (i) => setAutostart(i.checked),
      },
      { type: 'separator' },
      { label: L('Beenden', 'Quit'), click: () => { quitting = true; app.quit() } },
    ]),
  )
}

// ---------- Autostart ----------
// Portable-Version: die echte .exe (nicht die entpackte Kopie im Temp-Ordner) eintragen
const exePath = () => process.env.PORTABLE_EXECUTABLE_FILE || process.execPath
const loginArgs = () => (prefs.startHidden !== false ? ['--hidden'] : [])
const autostart = () => app.getLoginItemSettings({ path: exePath(), args: loginArgs() }).openAtLogin
function setAutostart(on: boolean) {
  // alten Eintrag (andere Argumente) zuerst entfernen
  for (const args of [['--hidden'], []]) app.setLoginItemSettings({ openAtLogin: false, path: exePath(), args })
  if (on) app.setLoginItemSettings({ openAtLogin: true, path: exePath(), args: loginArgs() })
  buildTray()
}

type DesktopPrefs = { autostart: boolean; startHidden: boolean; widget: boolean; widgetOnTop: boolean; remindMin: number }
ipcMain.handle('prefs-get', (): DesktopPrefs => ({
  autostart: autostart(),
  startHidden: prefs.startHidden !== false,
  widget: prefs.widget,
  widgetOnTop: prefs.widgetOnTop,
  remindMin: prefs.remindMin,
}))
ipcMain.handle('prefs-set', (_e, k: keyof DesktopPrefs | 'lang', v: boolean | number | string) => {
  if (k === 'lang') {
    prefs.lang = v === 'de' || v === 'en' ? v : 'auto'
    savePrefs()
    widget?.webContents.reload()
  }
  if (k === 'autostart') setAutostart(!!v)
  if (k === 'startHidden') {
    const was = autostart()
    prefs.startHidden = !!v
    savePrefs()
    if (was) setAutostart(true)
  }
  if (k === 'widget') setWidget(!!v)
  if (k === 'widgetOnTop') {
    prefs.widgetOnTop = !!v
    widget?.setAlwaysOnTop(!!v)
    savePrefs()
  }
  if (k === 'remindMin') {
    prefs.remindMin = Number(v)
    savePrefs()
  }
  buildTray()
})

// Termin-Spalte rechts: Fenster wird breiter, der Kalender behält seine Größe
const EDITOR_W = 360
let grown: { add: number; x: number } | null = null
let ownResize = 0
/** true = Fenster wurde verbreitert (Spalte liegt im neuen Bereich) */
ipcMain.handle('editor', (_e, open: boolean): boolean => {
  if (!win) return false
  if (open) {
    if (grown) return true
    if (win.isMaximized() || win.isFullScreen()) return false
    const b = win.getBounds()
    const wa = screen.getDisplayMatching(b).workArea
    if (b.width + EDITOR_W > wa.width) return false // kein Platz → Spalte nimmt sich den Platz im Fenster
    const x = Math.max(wa.x, Math.min(b.x, wa.x + wa.width - b.width - EDITOR_W))
    grown = { add: EDITOR_W, x: b.x }
    ownResize = Date.now()
    win.setBounds({ x, y: b.y, width: b.width + EDITOR_W, height: b.height })
    return true
  }
  if (grown && !win.isMaximized() && !win.isFullScreen()) {
    const b = win.getBounds()
    ownResize = Date.now()
    win.setBounds({ x: grown.x, y: b.y, width: Math.max(420, b.width - grown.add), height: b.height })
  }
  grown = null
  return false
})

// ---------- Start ----------
ipcMain.on('open-main', (_e, t?: number) => showMain(t))
ipcMain.on('hide-widget', () => setWidget(false))
// Sicherung der Oberflächen-Einstellungen (siehe preload.ts)
ipcMain.on('ui-store-get', (e) => {
  try { e.returnValue = JSON.parse(readFileSync(userFile('oberflaeche.json'), 'utf8')) } catch { e.returnValue = {} }
})
ipcMain.on('ui-store-set', (_e, j: string) => {
  try { JSON.parse(j); writeFileSync(userFile('oberflaeche.json'), j) } catch { /* ungültig */ }
})
ipcMain.on('theme', (_e, t: 'system' | 'light' | 'dark') => {
  nativeTheme.themeSource = t
  prefs.theme = t
  savePrefs()
})
ipcMain.on('hidden-calendars', (_e, urls: string[]) => {
  hiddenCals = new Set(urls)
  prefs.hiddenCals = urls
  savePrefs()
})

app.whenReady().then(async () => {
  loadSecrets()
  nativeTheme.themeSource = prefs.theme ?? 'system'
  token = randomBytes(24).toString('hex')
  const server = createApp(
    {
      accounts: () => secrets.accounts,
      setAccounts: (a) => {
        secrets.accounts = a
        saveSecrets()
        fetchUpcoming()
      },
      subs: () => prefs.subs ?? [],
      setSubs: (x) => {
        prefs.subs = x
        savePrefs()
        fetchUpcoming()
      },
      googleApp: () => secrets.googleApp,
      setGoogleApp: (g) => {
        secrets.googleApp = g
        saveSecrets()
      },
      openExternal: (u) => shell.openExternal(u),
    },
    path.join(__dirname, '..', 'dist'),
    token,
  )
  const listen = (port: number) => new Promise<number>((ok, fail) => {
    const s = server.listen(port, '127.0.0.1')
    s.once('listening', () => ok((s.address() as AddressInfo).port))
    s.once('error', fail)
  })
  const port = await listen(prefs.port ?? 0).catch(() => listen(0))
  if (prefs.port !== port) { prefs.port = port; savePrefs() }
  baseUrl = `http://127.0.0.1:${port}/`
  await session.defaultSession.cookies.set({ url: baseUrl, name: 'tk', value: token, httpOnly: true, sameSite: 'strict', expirationDate: Date.now() / 1000 + 10 * 365 * 86400 })

  Menu.setApplicationMenu(null)
  buildTray()
  const hidden = process.argv.includes('--hidden')
  if (!hidden) showMain()
  // minimiert gestartet: nur das Widget (sonst wäre gar nichts zu sehen)
  if (prefs.widget || hidden) showWidget()

  await fetchUpcoming()
  setInterval(fetchUpcoming, 3 * 60_000)
  setInterval(checkReminders, 15_000)
  checkReminders()
})

app.on('second-instance', () => showMain())
app.on('before-quit', () => (quitting = true))
app.on('window-all-closed', () => {
  /* im Hintergrund weiterlaufen (Taskleisten-Symbol) */
})
