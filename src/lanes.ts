import { addDays } from './date'

export type Bar<T> = {
  item: T
  /** erster Tag (Index in der Zeile) */
  col: number
  span: number
  lane: number
  /** geht links / rechts über die Zeile hinaus */
  contL: boolean
  contR: boolean
}

/**
 * Termine einer Zeile (aufeinanderfolgende Tage) in Spuren legen:
 * mehrtägige Termine werden ein durchgehender Streifen, nichts überlappt.
 */
export function layoutBars<T extends { start: number; end: number; allDay?: boolean; ghost?: boolean }>(items: T[], days: number[]): Bar<T>[] {
  if (!days.length) return []
  // Tagesgrenzen über addDays (Sommer-/Winterzeit-Tage sind 23/25 h lang)
  const first = days[0], last = addDays(days[days.length - 1], 1)
  const idx = (t: number) => days.findIndex((d, i) => t >= d && t < (days[i + 1] ?? last))
  const bars: Omit<Bar<T>, 'lane'>[] = []
  for (const item of items) {
    if (!(item.start < last && item.end > first)) continue
    const s = Math.max(item.start, first)
    const e = Math.min(item.end, last) - 1 // Ende exklusiv
    const c0 = idx(s), c1 = idx(Math.max(e, s))
    if (c0 < 0 || c1 < 0) continue
    bars.push({ item, col: c0, span: c1 - c0 + 1, contL: item.start < first, contR: item.end > last })
  }
  // Zieh-Vorschau (ghost) zuerst, damit sie sichtbar bleibt und andere ausweichen
  bars.sort((a, b) => a.col - b.col || Number(!!b.item.ghost) - Number(!!a.item.ghost) || b.span - a.span || Number(!!b.item.allDay) - Number(!!a.item.allDay) || a.item.start - b.item.start)
  const used: boolean[][] = []
  return bars.map((b) => {
    let lane = 0
    for (; ; lane++) {
      const row = (used[lane] ??= [])
      let free = true
      for (let c = b.col; c < b.col + b.span; c++) if (row[c]) { free = false; break }
      if (free) {
        for (let c = b.col; c < b.col + b.span; c++) row[c] = true
        break
      }
    }
    return { ...b, lane }
  })
}
