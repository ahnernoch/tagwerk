// Sprache der Oberfläche: Deutsch oder Englisch. „auto“ folgt der Windows-/Browsersprache.
// Schlüssel sind die deutschen Texte; fehlt eine Übersetzung, bleibt der deutsche Text stehen.
import { EN } from './i18n-en'

export type LangPref = 'auto' | 'de' | 'en'
const KEY = 'tagwerk-lang'

export const langPref = (): LangPref => {
  const v = localStorage.getItem(KEY)
  return v === 'de' || v === 'en' ? v : 'auto'
}
const sys = () => (navigator.languages?.[0] || navigator.language || 'de').toLowerCase()
export const lang: 'de' | 'en' = langPref() === 'auto' ? (sys().startsWith('de') ? 'de' : 'en') : (langPref() as 'de' | 'en')

/** Locale für Datum/Uhrzeit: Englisch britisch (24 h, Montag zuerst, passt zum Raster) */
export const LOCALE = lang === 'de' ? 'de-DE' : 'en-GB'

export function setLangPref(v: LangPref) {
  localStorage.setItem(KEY, v)
}

/** Text übersetzen; {name} wird durch vars.name ersetzt */
export function t(de: string, vars?: Record<string, string | number>): string {
  let s = lang === 'en' ? (EN[de] ?? de) : de
  if (vars) for (const k in vars) s = s.split('{' + k + '}').join(String(vars[k]))
  return s
}

/** Fehlermeldungen vom Hintergrunddienst (deutsch) übersetzen, soweit bekannt */
export function tErr(msg: string): string {
  if (lang === 'de') return msg
  const keys = Object.keys(EN).filter((k) => k.length > 12 && !k.includes('{')).sort((a, b) => b.length - a.length)
  for (const de of keys) if (msg.includes(de)) msg = msg.split(de).join(EN[de])
  return msg
}
