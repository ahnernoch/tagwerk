# Tagwerk

- Veröffentlicht ist seit 2.0.0 die native Version (C#/WPF, `win/`). Electron 1.x (`src/`, `server/`, `electron/`) ist nur noch Altbestand.
- **Release:** Version in `win/Tagwerk/Tagwerk.csproj` (Version + InformationalVersion), Eintrag in CHANGELOG.md, `nativ` nach `main` vorspulen, Tag `vX.Y.Z` pushen → GitHub Actions baut `Tagwerk.exe`.
- **Release Notes immer ordentlich schreiben** (dem Nutzer wichtig): Englisch, aus Nutzersicht, New/Changed/Fixed, bekannte Probleme nennen. Sie kommen aus CHANGELOG.md. Die Testversion `nativ-test` listet Commits mit „Native: …“ seit dem letzten Release, darum Commit-Titel verständlich formulieren.
- Entwickelt wird auf Branch `nativ`. **Zuerst `win/PLAN.md` lesen** (Entscheidungen, Phasen, Stand) und den Stand dort nach jeder Sitzung abhaken.
- .NET: `~/.dotnet/dotnet` (nicht im PATH), bauen mit `-p:EnableWindowsTargeting=true`.
- `gh` ist nicht installiert; Actions-Status per `curl https://api.github.com/repos/ahnernoch/tagwerk/actions/runs`.
