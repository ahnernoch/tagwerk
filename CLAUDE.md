# Tagwerk

- Electron-Version (aktuell veröffentlicht): `src/`, `server/`, `electron/`. Release = Version in package.json + CHANGELOG.md, Tag `vX.Y.Z` pushen → GitHub Actions baut die exe.
- **Nativer Neubau in C#/WPF läuft im Ordner `win/` auf Branch `nativ`. Zuerst `win/PLAN.md` lesen** (Entscheidungen, Phasen, Stand) und den Stand dort nach jeder Sitzung abhaken.
- .NET: `~/.dotnet/dotnet` (nicht im PATH), bauen mit `-p:EnableWindowsTargeting=true`.
- `gh` ist nicht installiert; Actions-Status per `curl https://api.github.com/repos/ahnernoch/tagwerk/actions/runs`.
