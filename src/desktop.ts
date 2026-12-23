/** Brücke zum Windows-Programm (nur im Desktop-Modus vorhanden) */
type Desktop = {
  openMain: (eventStart?: number) => void
  hideWidget: () => void
  setHiddenCalendars: (urls: string[]) => void
  onGoto: (fn: (t: number) => void) => void
  setTheme?: (t: string) => void
  setEditor?: (open: boolean) => Promise<boolean>
  onEditorUnlocked?: (fn: () => void) => void
  getPrefs?: () => Promise<DesktopPrefs>
  setPref?: <K extends keyof DesktopPrefs>(k: K, v: DesktopPrefs[K]) => Promise<void>
}
export type DesktopPrefs = { autostart: boolean; startHidden: boolean; widget: boolean; widgetOnTop: boolean; remindMin: number; lang?: string }
export const desktop = (window as unknown as { tagwerk?: Desktop }).tagwerk
