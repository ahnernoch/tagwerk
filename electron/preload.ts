import { contextBridge, ipcRenderer } from 'electron'

contextBridge.exposeInMainWorld('tagwerk', {
  openMain: (eventStart?: number) => ipcRenderer.send('open-main', eventStart),
  hideWidget: () => ipcRenderer.send('hide-widget'),
  setHiddenCalendars: (urls: string[]) => ipcRenderer.send('hidden-calendars', urls),
  onGoto: (fn: (t: number) => void) => ipcRenderer.on('goto', (_e, t: number) => fn(t)),
  setTheme: (t: string) => ipcRenderer.send('theme', t),
  setEditor: (open: boolean): Promise<boolean> => ipcRenderer.invoke('editor', open),
  onEditorUnlocked: (fn: () => void) => ipcRenderer.on('editor-unlocked', () => fn()),
  getPrefs: () => ipcRenderer.invoke('prefs-get'),
  setPref: (k: string, v: boolean | number | string) => ipcRenderer.invoke('prefs-set', k, v),
})

// Lokale Einstellungen (Farben, Namen, Design, Sprache, Gäste …) zusätzlich im Programmordner sichern.
// Der Browser-Speicher hängt an der internen Adresse – ändert die sich, werden sie von hier wiederhergestellt.
try {
  const saved: Record<string, string> = ipcRenderer.sendSync('ui-store-get') ?? {}
  for (const [k, v] of Object.entries(saved)) if (localStorage.getItem(k) == null) localStorage.setItem(k, v)
} catch {
  /* nichts gesichert */
}
let last = ''
const backup = () => {
  const o: Record<string, string> = {}
  for (let i = 0; i < localStorage.length; i++) {
    const k = localStorage.key(i)
    if (k?.startsWith('tagwerk-')) o[k] = localStorage.getItem(k) ?? ''
  }
  const j = JSON.stringify(o)
  if (j !== last && j !== '{}') { last = j; ipcRenderer.send('ui-store-set', j) }
}
setInterval(backup, 5000)
window.addEventListener('beforeunload', backup)
