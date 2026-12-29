# Tagwerk

- Windows-Kalender in C#/WPF, alles in `win/`. Die alte Electron-Version (1.x) ist entfernt und liegt nur noch im Tag `v1.6.8`.
- **Release:** Version in `win/Tagwerk/Tagwerk.csproj` (Version + InformationalVersion), Eintrag in CHANGELOG.md, auf `main` pushen, Tag `vX.Y.Z` pushen → GitHub Actions baut `Tagwerk.exe`.
- **Release Notes immer ordentlich schreiben** (dem Nutzer wichtig): Englisch, aus Nutzersicht, New/Changed/Fixed, bekannte Probleme nennen. Sie kommen aus CHANGELOG.md. Die Testversion `nativ-test` listet Commits mit „Native: …“ seit dem letzten Release, darum Commit-Titel verständlich formulieren.
- Entwickelt wird auf `main` (jeder Push mit App-Änderung baut die Testversion `nativ-test`). **Zuerst `win/PLAN.md` lesen** (Entscheidungen, Phasen, Stand) und den Stand dort nach jeder Sitzung abhaken.
- .NET: `~/.dotnet/dotnet` (nicht im PATH), bauen mit `-p:EnableWindowsTargeting=true`.
- `gh` ist nicht installiert; Actions-Status per `curl https://api.github.com/repos/ahnernoch/tagwerk/actions/runs`.
- Bilder für README und Webseite: Workflow `bilder.yml` (startet bei Änderung an `win/Tagwerk/Shots.cs`, erfundene Termine) legt sie auf den Branch `bilder`; ansehen, dann nach `docs/bilder` auf main übernehmen.
- Google-Freigabe: Ablauf und Stand in `win/GOOGLE.md`. Der eingebaute Schlüssel kommt aus den GitHub-Secrets `GOOGLE_CLIENT_ID`/`GOOGLE_CLIENT_SECRET`, nie ins Repo schreiben (Google-Bedingungen).
