// Release-Notes für eine Version aus CHANGELOG.md: node scripts/notes.cjs 1.6.6 > notes.md
const fs = require('fs')
const v = (process.argv[2] || '').replace(/^v/, '')
const md = fs.readFileSync(__dirname + '/../CHANGELOG.md', 'utf8')
const parts = md.split(/^## /m).slice(1)
const sec = parts.find((p) => p.split('\n')[0].trim() === v)
const body = sec ? sec.split('\n').slice(1).join('\n').trim().replace(/^### /gm, '#### ') : ''
if (!body) {
  console.error(`CHANGELOG.md: Eintrag für ${v} fehlt`)
  process.exit(1)
}
// ab 2.0 native Version (Tagwerk.exe, braucht .NET), davor Electron
const download = parseInt(v) >= 2
  ? `**Download:** \`Tagwerk.exe\` below – no installation needed.
Requires the free [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). If it is missing, Windows offers the download on first start.`
  : `**Download:** \`Tagwerk-${v}-portable.exe\` below – no installation needed.`
process.stdout.write(`${body}

---
${download}
Windows SmartScreen warns on first start („Unknown publisher“) → **More info → Run anyway**.
Setup for iCloud and Google: [README](https://github.com/ahnernoch/tagwerk#installation) · All changes: [CHANGELOG](https://github.com/ahnernoch/tagwerk/blob/main/CHANGELOG.md)
`)
