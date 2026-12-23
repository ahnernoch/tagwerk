// Setzt Symbol und Versionsinfo in Tagwerk.exe (ohne wine/rcedit)
const fs = require('fs')
const path = require('path')

exports.default = async function (ctx) {
  if (ctx.electronPlatformName !== 'win32') return
  const ResEdit = await import('resedit')
  const { NtExecutable, NtExecutableResource, Resource, Data } = ResEdit
  const exe = path.join(ctx.appOutDir, `${ctx.packager.appInfo.productFilename}.exe`)
  const bin = NtExecutable.from(fs.readFileSync(exe), { ignoreCert: true })
  const res = NtExecutableResource.from(bin)
  const ico = Data.IconFile.from(fs.readFileSync(path.join(__dirname, '..', 'build-res', 'icon.ico')))
  const groups = Resource.IconGroupEntry.fromEntries(res.entries)
  const id = groups.length ? groups[0].id : 1
  const lang = groups.length ? groups[0].lang : 1033
  Resource.IconGroupEntry.replaceIconsForResource(res.entries, id, lang, ico.icons.map((i) => i.data))
  const v = Resource.VersionInfo.fromEntries(res.entries)[0]
  if (v) {
    const version = ctx.packager.appInfo.version
    const [a, b, c] = version.split('.').map(Number)
    v.setFileVersion(a, b, c, 0)
    v.setProductVersion(a, b, c, 0)
    for (const l of v.getAllLanguagesForStringValues())
      v.setStringValues(l, { FileDescription: 'Tagwerk Kalender', ProductName: 'Tagwerk', CompanyName: 'Tagwerk', OriginalFilename: 'Tagwerk.exe', InternalName: 'Tagwerk', FileVersion: version, ProductVersion: version })
    v.outputToResourceEntries(res.entries)
  }
  res.outputResource(bin)
  fs.writeFileSync(exe, Buffer.from(bin.generate()))
  console.log('  • Symbol gesetzt', exe)
}
