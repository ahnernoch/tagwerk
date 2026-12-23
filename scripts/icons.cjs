// Erzeugt das App-Symbol (Kalenderblatt mit Tageszahl) als SVG/PNG/ICO.

const fs = require('fs')
const path = require('path')
const { chromium } = require(process.env.PW || 'playwright')
const out = path.join(__dirname, '..', 'build-res')

// Kalenderblatt mit zwei Blättern dahinter (schwarz/weiß, 2×3 Tage), ohne Hintergrund
const page = (x, y) => `<rect x="${x}" y="${y}" width="172" height="160" rx="30" fill="#fbfaf8" stroke="#1b1b1b" stroke-width="11"/>`
const svg = () => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
  <defs><clipPath id="top"><rect x="22" y="40" width="172" height="44"/></clipPath></defs>
  <g transform="translate(10 4)">
    ${page(50, 68)}
    ${page(36, 54)}
    ${page(22, 40)}
    <rect x="22" y="40" width="172" height="160" rx="30" fill="#1b1b1b" clip-path="url(#top)"/>
    <rect x="58" y="14" width="24" height="40" rx="12" fill="#1b1b1b"/>
    <rect x="134" y="14" width="24" height="40" rx="12" fill="#1b1b1b"/>
    <rect x="62" y="44" width="16" height="30" rx="8" fill="#fbfaf8"/>
    <rect x="138" y="44" width="16" height="30" rx="8" fill="#fbfaf8"/>
    ${[0, 1].flatMap((r) => [0, 1, 2].map((c) => `<rect x="${55 + c * 40}" y="${104 + r * 44}" width="28" height="28" rx="6" fill="#1b1b1b"/>`)).join('')}
  </g>
</svg>`

function ico(pngs) {
  const head = Buffer.alloc(6 + 16 * pngs.length)
  head.writeUInt16LE(0, 0); head.writeUInt16LE(1, 2); head.writeUInt16LE(pngs.length, 4)
  let off = head.length
  pngs.forEach(([size, buf], i) => {
    const o = 6 + 16 * i
    head.writeUInt8(size >= 256 ? 0 : size, o); head.writeUInt8(size >= 256 ? 0 : size, o + 1)
    head.writeUInt16LE(1, o + 4); head.writeUInt16LE(32, o + 6)
    head.writeUInt32LE(buf.length, o + 8); head.writeUInt32LE(off, o + 12)
    off += buf.length
  })
  return Buffer.concat([head, ...pngs.map((p) => p[1])])
}

;(async () => {
  const b = await chromium.launch()
  const page = await b.newPage()
  const render = async (size) => {
    await page.setViewportSize({ width: size, height: size })
    await page.setContent(`<html><body style="margin:0;background:transparent">${svg().replace('<svg ', `<svg width="${size}" height="${size}" `)}</body></html>`)
    return page.screenshot({ omitBackground: true })
  }
  fs.writeFileSync(path.join(out, 'icon.svg'), svg())
  const pngs = []
  for (const sz of [16, 24, 32, 48, 64, 256]) {
    const buf = await render(sz)
    pngs.push([sz, buf])
    if ([16, 32, 64, 256].includes(sz)) fs.writeFileSync(path.join(out, `icon-${sz}.png`), buf)
  }
  fs.writeFileSync(path.join(out, 'icon.ico'), ico(pngs))
  await b.close()
  console.log('Symbole erzeugt')
})()
