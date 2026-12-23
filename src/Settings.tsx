import { desktop, type DesktopPrefs } from './desktop'
import { useEffect, useState } from 'react'
import type { State, Theme } from './store'
import type { useICloud } from './sync'
import { ALARMS_TIMED } from './Dialogs'

type IC = ReturnType<typeof useICloud>
type Tab = 'konten' | 'kalender' | 'allgemein'

/** Kleines Formular mit Ladezustand und Fehlermeldung */
function useAction() {
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')
  const run = async (fn: () => Promise<unknown>, done?: () => void) => {
    setBusy(true)
    setErr('')
    try {
      await fn()
      done?.()
    } catch (x) {
      setErr((x as Error).message)
    }
    setBusy(false)
  }
  return { busy, err, run }
}

function AddICloud({ ic, done }: { ic: IC; done: () => void }) {
  const [user, setUser] = useState('')
  const [pass, setPass] = useState('')
  const a = useAction()
  return (
    <form className="login" onSubmit={(e) => { e.preventDefault(); a.run(() => ic.loginICloud(user, pass), done) }}>
      <input type="email" placeholder="Apple-ID (E-Mail)" value={user} onChange={(e) => setUser(e.target.value)} autoComplete="username" autoFocus />
      <input type="password" placeholder="App-spezifisches Passwort" value={pass} onChange={(e) => setPass(e.target.value)} autoComplete="current-password" />
      <button className="btn-primary" disabled={a.busy || !user || !pass}>{a.busy ? 'Verbinde …' : 'iCloud verbinden'}</button>
      {a.err && <div className="hint err">{a.err}</div>}
      <div className="hint">
        Nicht dein normales Passwort: unter <a href="https://account.apple.com/account/manage" target="_blank" rel="noreferrer">account.apple.com</a> →
        „Anmelden und Sicherheit“ → „App-spezifische Passwörter“ eines erstellen. Wird verschlüsselt nur auf diesem PC gespeichert.
      </div>
    </form>
  )
}

function AddGoogle({ ic, done }: { ic: IC; done: () => void }) {
  const [id, setId] = useState('')
  const [secret, setSecret] = useState('')
  const a = useAction()
  const fromJson = async (f: File | undefined) => {
    if (!f) return
    try {
      const j = JSON.parse(await f.text())
      const c = j.installed ?? j.web ?? j
      if (!c.client_id || !c.client_secret) throw new Error()
      setId(c.client_id)
      setSecret(c.client_secret)
      a.run(() => ic.setGoogleApp(c.client_id, c.client_secret))
    } catch {
      a.run(async () => { throw new Error('Das ist keine Google-Client-Datei (client_secret_….json).') })
    }
  }
  const L = ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href} target="_blank" rel="noreferrer">{children}</a>
  if (!ic.status.googleApp)
    return (
      <form className="login" onSubmit={(e) => { e.preventDefault(); a.run(() => ic.setGoogleApp(id, secret)) }}>
        <div className="hint">
          Google lässt Kalender-Zugriff nur über einen eigenen „Schlüssel“ zu. Große Apps bringen ihren mit (von Google geprüft) –
          für Tagwerk legst du ihn <b>einmal</b> selbst an (kostenlos, ca. 5 Minuten). Danach reicht immer „Mit Google anmelden“.
        </div>
        <ol className="steps">
          <li><L href="https://console.cloud.google.com/projectcreate">Projekt anlegen</L> (Name z. B. „Tagwerk“)</li>
          <li><L href="https://console.cloud.google.com/apis/library/caldav.googleapis.com">CalDAV API aktivieren</L></li>
          <li><L href="https://console.cloud.google.com/auth/branding">Branding</L>: App-Name, Nutzersupport-E-Mail, dann
            <div className="hint">Startseite: <code>https://ahnernoch.github.io/tagwerk/</code><br />
              Datenschutzerklärung: <code>https://ahnernoch.github.io/tagwerk/datenschutz.html</code><br />
              Autorisierte Domain: <code>ahnernoch.github.io</code></div>
            ganz unten <b>Kontaktdaten des Entwicklers</b> → <b>Speichern</b></li>
          <li><L href="https://console.cloud.google.com/auth/audience">Zielgruppe</L> → <b>App veröffentlichen</b> → Bestätigen
            <div className="hint">Sonst meldet Google im Testmodus alle 7 Tage ab. Eine Prüfung durch Google ist nicht nötig.</div></li>
          <li><L href="https://console.cloud.google.com/auth/clients/create">Client erstellen</L>: Typ <b>Desktop-App</b> → <b>JSON herunterladen</b></li>
          <li>Die Datei hier auswählen:</li>
        </ol>
        <label className="btn-primary file-btn">
          client_secret_….json auswählen
          <input type="file" accept=".json,application/json" onChange={(e) => fromJson(e.target.files?.[0])} hidden />
        </label>
        <details>
          <summary className="hint">oder Client-ID und Schlüssel von Hand eingeben</summary>
          <input placeholder="Client-ID (…apps.googleusercontent.com)" value={id} onChange={(e) => setId(e.target.value)} />
          <input type="password" placeholder="Clientschlüssel" value={secret} onChange={(e) => setSecret(e.target.value)} />
          <button className="btn-primary" disabled={a.busy || !id || !secret}>Speichern</button>
        </details>
        {a.err && <div className="hint err">{a.err}</div>}
        <div className="hint">Bei der Anmeldung warnt Google „App nicht überprüft“ – das ist deine eigene App: <i>Erweitert → Weiter zu Tagwerk</i>.</div>
      </form>
    )
  return (
    <div className="login">
      <button className="btn-primary" disabled={a.busy} onClick={() => a.run(() => ic.loginGoogle(), done)}>
        {a.busy ? 'Im Browser anmelden …' : 'Mit Google anmelden'}
      </button>
      {a.busy && <div className="hint">Der Browser öffnet sich – dort anmelden und Zugriff auf den Kalender erlauben.</div>}
      {a.err && <div className="hint err">{a.err}</div>}
    </div>
  )
}

function AddSub({ ic, done }: { ic: IC; done: () => void }) {
  const [url, setUrl] = useState('')
  const [name, setName] = useState('')
  const [color, setColor] = useState('#1aa3b8')
  const a = useAction()
  return (
    <form className="login" onSubmit={(e) => { e.preventDefault(); a.run(() => ic.addSubscription(url, name, color), done) }}>
      <input placeholder="webcal://… oder https://….ics" value={url} onChange={(e) => setUrl(e.target.value)} autoFocus />
      <div className="row-inline">
        <input placeholder="Name (optional)" value={name} onChange={(e) => setName(e.target.value)} />
        <input type="color" value={color} onChange={(e) => setColor(e.target.value)} title="Farbe" />
      </div>
      <button className="btn-primary" disabled={a.busy || !url}>{a.busy ? 'Lade …' : 'Abonnieren'}</button>
      {a.err && <div className="hint err">{a.err}</div>}
      <div className="hint">
        Nur zum Ansehen. Tipp Google: Einstellungen → Kalender → „Geheime Adresse im iCal-Format“.
      </div>
    </form>
  )
}

/** Windows-Optionen (nur im Desktop-Programm) */
function WindowsPrefs() {
  const [p, setP] = useState<DesktopPrefs | null>(null)
  useEffect(() => { desktop?.getPrefs?.().then(setP) }, [])
  if (!p) return null
  const set = <K extends keyof DesktopPrefs>(k: K, v: DesktopPrefs[K]) => {
    setP({ ...p, [k]: v })
    desktop?.setPref?.(k, v).then(() => desktop?.getPrefs?.().then(setP))
  }
  const sw = (k: 'autostart' | 'startHidden' | 'widget' | 'widgetOnTop', label: string, disabled = false) => (
    <label className={'f-row' + (disabled ? ' off' : '')}>
      <span>{label}</span>
      <input type="checkbox" className="switch" checked={p[k]} disabled={disabled} onChange={(e) => set(k, e.target.checked)} />
    </label>
  )
  return (
    <>
      <div className="set-sub">Windows</div>
      <div className="group">
        {sw('autostart', 'Mit Windows starten')}
        {sw('startHidden', 'Minimiert starten (nur Widget)', !p.autostart)}
      </div>
      <div className="group">
        {sw('widget', 'Desktop-Widget anzeigen')}
        {sw('widgetOnTop', 'Widget immer im Vordergrund', !p.widget)}
        <label className="f-row">
          <span>Erinnerung für Termine ohne eigene Erinnerung</span>
          <select value={p.remindMin} onChange={(e) => set('remindMin', +e.target.value)}>
            <option value={0}>Keine</option>
            <option value={5}>5 Minuten vorher</option>
            <option value={10}>10 Minuten vorher</option>
            <option value={15}>15 Minuten vorher</option>
            <option value={30}>30 Minuten vorher</option>
            <option value={60}>1 Stunde vorher</option>
          </select>
        </label>
      </div>
      <p className="hint">Schließen (✕) beendet Tagwerk nicht: es läuft unten rechts im Infobereich weiter, damit Erinnerungen und Widget funktionieren. Beenden per Rechtsklick auf das Symbol.</p>
    </>
  )
}

/** Name zum Umbenennen (Enter/Verlassen speichert, leer = Originalname) */
function CalName({ name, original, onRename }: { name: string; original: string; onRename: (n: string | undefined) => void }) {
  const [v, setV] = useState(name)
  const commit = () => {
    const n = v.trim()
    if (!n || n === original) { setV(original); if (name !== original) onRename(undefined) }
    else if (n !== name) onRename(n)
  }
  return (
    <>
      <input className="cal-rename" value={v} onChange={(e) => setV(e.target.value)} onBlur={commit}
        onKeyDown={(e) => { if (e.key === 'Enter') (e.target as HTMLInputElement).blur(); if (e.key === 'Escape') { e.stopPropagation(); setV(name) } }}
        title={name !== original ? `Original: ${original}` : 'Umbenennen'} />
      <button className={'link small-link reset' + (name !== original ? '' : ' hide')} title={`Originalname „${original}“`} onClick={() => onRename(undefined)} tabIndex={name !== original ? 0 : -1}>↺</button>
    </>
  )
}

const PALETTE = ['#e5484d', '#f76b15', '#ffb224', '#30a46c', '#12a594', '#0090ff', '#3d5afe', '#8e4ec6', '#d6409f', '#a18072', '#8b8d98']

export default function Settings({ state, setState, ic, initialTab, onClose, onToast }: {
  state: State
  setState: (fn: (s: State) => State) => void
  ic: IC
  initialTab?: Tab
  onClose: () => void
  onToast: (m: string) => void
}) {
  const [tab, setTab] = useState<Tab>(initialTab ?? 'konten')
  const [adding, setAdding] = useState<'' | 'icloud' | 'google' | 'sub'>('')
  const st = ic.status
  const setSetting = <K extends keyof State['settings']>(k: K, v: State['settings'][K]) =>
    setState((s) => ({ ...s, settings: { ...s.settings, [k]: v } }))
  const setColor = (id: string, color: string | undefined, remote?: string) =>
    setState((s) => ({
      ...s,
      calendars: s.calendars.map((c) => (c.id === id ? { ...c, colorOverride: color, color: color ?? remote ?? c.color } : c)),
    }))
  const rename = (id: string, name: string | undefined) =>
    setState((s) => ({
      ...s,
      calendars: s.calendars.map((c) => (c.id === id ? { ...c, nameOverride: name, name: name ?? c.remoteName ?? c.name } : c)),
    }))
  const remoteColor = (id: string) => ic.calendars.find((c) => 'ical:' + c.url === id)?.color
  const done = () => {
    setAdding('')
    onToast('Verbunden ✓')
  }
  const subs = state.calendars.filter((c) => c.readOnly)

  // Kalender nach Konto gruppieren
  const groups = new Map<string, State['calendars']>()
  for (const c of state.calendars) groups.set(c.account ?? '', [...(groups.get(c.account ?? '') ?? []), c])

  // Überschrift: „iCloud“ / „Google“, die Adresse nur bei mehreren Konten derselben Art
  const head = (acc: string) => {
    const a = st.accounts.find((x) => x.label === acc)
    if (!a) return acc || 'Kalender'
    const kind = a.kind === 'google' ? 'Google' : 'iCloud'
    return st.accounts.filter((x) => x.kind === a.kind).length > 1 ? `${kind} · ${acc}` : kind
  }

  return (
    <div className="modal-bg" onClick={(e) => e.target === e.currentTarget && onClose()}>
      <div className="settings" onKeyDown={(e) => e.key === 'Escape' && onClose()}>
        <nav className="set-nav">
          <div className="set-head">Einstellungen</div>
          {([['konten', '👤 Konten'], ['kalender', '🎨 Kalender'], ['allgemein', '⚙ Allgemein']] as [Tab, string][]).map(([t, l]) => (
            <button key={t} className={tab === t ? 'on' : ''} onClick={() => { setTab(t); setAdding('') }}>{l}</button>
          ))}
          <a className="set-version" href="https://github.com/ahnernoch/tagwerk/releases" target="_blank" rel="noreferrer"
            title="Versionen auf GitHub">Tagwerk {__APP_VERSION__}</a>
        </nav>
        <div className="set-body">
          <button className="set-close link" onClick={onClose} title="Schließen">✕</button>

          {tab === 'konten' && (
            <>
              <h3>Konten</h3>
              {st.accounts.length === 0 && subs.length === 0 && <p className="hint">Noch kein Kalender verbunden.</p>}
              <div className="group">
                {st.accounts.map((a) => (
                  <div key={a.id} className="f-row">
                    <span className="acc-line">
                      <span className={'acc-kind ' + a.kind}>{a.kind === 'google' ? 'G' : ''}</span>
                      <span>
                        <b>{a.kind === 'google' ? 'Google' : 'iCloud'}</b>
                        <span className="muted"> · {a.label}</span>
                        {a.error && <div className="hint err">{a.error}</div>}
                      </span>
                    </span>
                    {st.canLogin && (
                      <button className="link danger" onClick={() => confirm(`Konto ${a.label} von diesem PC entfernen?`) && ic.removeAccount(a.id)}>Entfernen</button>
                    )}
                  </div>
                ))}
                {subs.map((c) => (
                  <div key={c.id} className="f-row">
                    <span className="acc-line">
                      <span className="acc-kind sub">⟲</span>
                      <span><b>Abo</b><span className="muted"> · {c.name}</span></span>
                    </span>
                    <button className="link danger" onClick={() => confirm(`Abo „${c.name}“ entfernen?`) && ic.removeSubscription(c.id.replace(/^ical:sub:/, ''))}>Entfernen</button>
                  </div>
                ))}
              </div>
              {st.canLogin !== false && (
                !adding ? (
                  <div className="add-btns">
                    <button onClick={() => setAdding('icloud')}>＋ iCloud</button>
                    {st.canGoogle && <button onClick={() => setAdding('google')}>＋ Google</button>}
                    <button onClick={() => setAdding('sub')}>＋ Abo (Link)</button>
                  </div>
                ) : (
                  <div className="group pad">
                    <div className="add-title">
                      <b>{adding === 'icloud' ? 'iCloud verbinden' : adding === 'google' ? 'Google verbinden' : 'Kalender abonnieren'}</b>
                      <button className="link" onClick={() => setAdding('')}>Abbrechen</button>
                    </div>
                    {adding === 'icloud' && <AddICloud ic={ic} done={done} />}
                    {adding === 'google' && <AddGoogle ic={ic} done={done} />}
                    {adding === 'sub' && <AddSub ic={ic} done={done} />}
                  </div>
                )
              )}
            </>
          )}

          {tab === 'kalender' && (
            <>
              <h3>Kalender</h3>
              {state.calendars.length === 0 && <p className="hint">Erst unter „Konten“ einen Kalender verbinden.</p>}
              {[...groups].map(([acc, cals]) => (
                <div key={acc}>
                  <div className="set-sub">{head(acc)}</div>
                  <div className="group">
                    {cals.map((c) => (
                      <div key={c.id} className="f-row cal-set">
                        <span className="cal-set-name">
                          <input type="checkbox" checked={c.visible} style={{ accentColor: c.color }} title="Anzeigen"
                            onChange={() => setState((s) => ({ ...s, calendars: s.calendars.map((x) => (x.id === c.id ? { ...x, visible: !x.visible } : x)) }))} />
                          <CalName key={c.name} name={c.name} original={c.remoteName ?? c.name} onRename={(n) => rename(c.id, n)} />
                        </span>
                        <span className="swatches">
                          {PALETTE.map((p) => (
                            <button key={p} className={'sw' + (c.color.toLowerCase() === p ? ' on' : '')} style={{ background: p }} title={p}
                              onClick={() => setColor(c.id, p)} />
                          ))}
                          <label className="sw sw-custom" title="Eigene Farbe" style={{ background: c.color }}>
                            <input type="color" value={c.color.slice(0, 7)} onChange={(e) => setColor(c.id, e.target.value)} />
                          </label>
                          <button className={'link small-link reset' + (c.colorOverride ? '' : ' hide')} title="Originalfarbe" tabIndex={c.colorOverride ? 0 : -1}
                            onClick={() => setColor(c.id, undefined, remoteColor(c.id))}>↺</button>
                        </span>
                      </div>
                    ))}
                  </div>
                </div>
              ))}
              {state.calendars.length > 0 && <p className="hint">Auf den Namen klicken zum Umbenennen. Namen und Farben gelten nur in Tagwerk, am iPhone bleibt alles wie es ist.</p>}
            </>
          )}

          {tab === 'allgemein' && (
            <>
              <h3>Allgemein</h3>
              <div className="group">
                <label className="f-row">
                  <span>Design</span>
                  <select value={state.settings.theme} onChange={(e) => setSetting('theme', e.target.value as Theme)}>
                    <option value="system">wie Windows</option>
                    <option value="light">Hell</option>
                    <option value="dark">Dunkel</option>
                  </select>
                </label>
              </div>
              <div className="set-sub">Neue Termine</div>
              <div className="group">
                <label className="f-row">
                  <span>Kalender</span>
                  <select value={state.settings.defaultCalendarId} onChange={(e) => setSetting('defaultCalendarId', e.target.value)}
                    disabled={!state.calendars.some((c) => !c.readOnly)}>
                    {!state.calendars.some((c) => !c.readOnly) && <option>– noch kein Konto –</option>}
                    {state.calendars.filter((c) => !c.readOnly).map((c) => <option key={c.id} value={c.id}>{c.name} · {c.account}</option>)}
                  </select>
                </label>
                <label className="f-row">
                  <span>Erinnerung</span>
                  <select value={state.settings.defaultAlarm ?? ''} onChange={(e) => setSetting('defaultAlarm', e.target.value === '' ? null : +e.target.value)}>
                    <option value="">Ohne</option>
                    {ALARMS_TIMED.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
                  </select>
                </label>
              </div>
              <div className="set-sub">Ansicht</div>
              <div className="group">
                <label className="f-row">
                  <span>Kalenderwoche anzeigen</span>
                  <input type="checkbox" className="switch" checked={!!state.settings.weekNumbers} onChange={(e) => setSetting('weekNumbers', e.target.checked)} />
                </label>
                <div className="f-row">
                  <span>Tageszeit hervorheben</span>
                  <span className="f-dt">
                    <input type="number" min={0} max={23} value={state.settings.workStart} onChange={(e) => setSetting('workStart', +e.target.value)} />
                    bis
                    <input type="number" min={1} max={24} value={state.settings.workEnd} onChange={(e) => setSetting('workEnd', +e.target.value)} />
                    Uhr
                  </span>
                </div>
              </div>
              <WindowsPrefs />
            </>
          )}
        </div>
      </div>
    </div>
  )
}
