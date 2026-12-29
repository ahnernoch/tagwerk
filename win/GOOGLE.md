# Google-Freigabe (OAuth-Verifizierung)

Ziel: „Mit Google anmelden“ ohne eigenen Schlüssel und ohne Warnung „App nicht überprüft“.
Geprüft 2026-12-29 anhand der Google-Hilfeseiten (Links unten).

## Was gilt
- Scope `calendar` ist nach Googles Beispiel „sensibel“ (nicht „eingeschränkt“). Eine jährliche Sicherheitsprüfung gibt es laut Google nur für eingeschränkte Scopes. Anzeige in der Console unter „Datenzugriff“ gegenprüfen.
- Dauer laut Google bis zu 10 Tage. Kosten nennen die Seiten keine.
- Ungeprüft: Warnseite und höchstens 100 neue Nutzer insgesamt.
- Startseite und Datenschutzseite müssen auf einer Domain liegen, deren Besitz in der Search Console nachgewiesen ist (dasselbe Google-Konto wie das Cloud-Projekt). `github.io` nennt Google nicht ausdrücklich;
  verboten sind Plattformen, bei denen man die eigene Subdomain nicht nachweisen kann. Im Google-Forum meldet jemand für eine github.io-Adresse „Domain not found“. Eigene Domain = sicherer.
- Google-API-Bedingungen 4.b.1: Schlüssel dürfen nicht in Open-Source-Projekten stehen. Darum nur über GitHub-Secrets in den Build. In der exe bleiben sie auslesbar (bei Desktop-Apps laut Google normal).

## Schritte
- [x] App kann einen eingebauten Schlüssel nutzen (`GoogleAuth.BuiltIn`); ein eigener Schlüssel geht vor.
- [x] Startseite und Datenschutzseite beschreiben die Google-Nutzung.
- [x] Entscheidung: zuerst `ahnernoch.github.io` versuchen (keine eigene Domain)
- Test 2026-12-29: Anmeldung klappt, Abfallkalender und Email Events kommen an, der Hauptkalender fehlte (nicht in Googles Liste). Behoben: Tagwerk fragt ihn direkt ab (`/caldav/v2/<E-Mail>/events/`). Muss der Nutzer bestätigen.
- [ ] Google in 2.0 mit echtem Konto testen (anmelden, Termin anlegen/ändern/löschen, einladen) – vorher nichts einreichen
- [ ] Testen, ob CalDAV mit `calendar.events` statt `calendar` geht (Google verlangt den kleinstmöglichen Scope und eine Begründung, warum weniger nicht reicht)
- [x] Search Console: `https://ahnernoch.github.io/` und `/tagwerk/` bestätigt (2026-12-29). Die Bestätigungsdatei liegt im Repo `ahnernoch/ahnernoch.github.io` – nicht löschen.
- [ ] Branding prüfen lassen: erster Versuch am 2026-12-29 abgelehnt, einziger Punkt „Startseite nicht auf Sie registriert“ (Bestätigung war erst Minuten alt, Google verlangt 24 h Wartezeit).
      Ab 2026-12-30: Google Auth Platform → Branding → Probleme aufrufen → „Ich habe die Probleme behoben“. Logo vorher überlegen (Änderungen brauchen evtl. eine neue Prüfung).
- [x] Google-Cloud-Projekt: das vorhandene `tagwerk-kalender` („Tagwerk Kalender“) wird genutzt; Name, Startseite, Datenschutz und Domain sind eingetragen
- [ ] Dort unter „Datenzugriff“ den Kalender-Scope eintragen (ist noch keiner angemeldet)
- [ ] GitHub → Settings → Secrets → Actions: `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET`; neu bauen
- [ ] Demo-Video (YouTube, „nicht gelistet“): Anmeldung komplett auf Englisch, Zustimmungsseite mit App-Namen, Adresszeile mit Client-ID, danach jede Funktion (anzeigen, anlegen, ändern, löschen)
- [ ] Einreichen mit Begründung (Entwurf unten), Rückfragen von Google beantworten
- [ ] Danach: Anleitung für den eigenen Schlüssel in README und App kürzen, neues Release

## Begründung (Entwurf, Englisch)
Tagwerk is a free, open-source desktop calendar for Windows. It uses the Calendar scope to show the user's Google calendars and events in its day, week and month views
and desktop widget, to create, edit, move and delete events (including invitations) when the user does so, and to show reminders. Tagwerk connects through Google's CalDAV API.
All data goes directly between Google and the user's PC; there is no server operated by the developer.
A read-only scope is not sufficient because users edit their events in Tagwerk. [Ergänzen nach dem Scope-Test: warum `calendar.events` nicht reicht – oder auf `calendar.events` umstellen.]

## Quellen
- https://developers.google.com/identity/protocols/oauth2/production-readiness/sensitive-scope-verification
- https://support.google.com/cloud/answer/13464321 (Anforderungen), /13807376 (Startseite), /13806988 (Datenschutz), /13804565 (Video), /7454865 (100 Nutzer)
- https://developers.google.com/terms (4.b.1), https://developers.google.com/identity/protocols/oauth2/native-app
