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
