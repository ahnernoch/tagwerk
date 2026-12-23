// Release-Notes für eine Version aus CHANGELOG.md: node scripts/notes.cjs 1.6.6 > notes.md
const fs = require('fs')
const v = (process.argv[2] || '').replace(/^v/, '')
const md = fs.readFileSync(__dirname + '/../CHANGELOG.md', 'utf8')
const parts = md.split(/^## /m).slice(1)
const sec = parts.find((p) => p.split('\n')[0].trim() === v)
const body = sec ? sec.split('\n').slice(1).join('\n').trim().replace(/^### /gm, '#### ') : ''
process.stdout.write(`${body}

---
**Download:** \`Tagwerk-${v}-portable.exe\` below – no installation needed.
Windows SmartScreen warns on first start („Unknown publisher“) → **More info → Run anyway**.
Setup for iCloud and Google: [README](https://github.com/ahnernoch/tagwerk#installation) · All changes: [CHANGELOG](https://github.com/ahnernoch/tagwerk/blob/main/CHANGELOG.md)
`)
