# Changelog

## 2.0.0
**Tagwerk is now a native Windows app.** It has been rewritten from scratch and no longer contains a built-in browser: the download shrinks from 111 MB to 1.4 MB.

### Upgrading from 1.x
- **Sign in to iCloud and Google once more.** Passwords and sign-ins can't be carried over because they are encrypted differently.
- **Your settings are imported on first start:** subscriptions, calendar colors and names, hidden calendars, theme, language, widget position, default alert and remembered invitees.
- **Quit 1.x and turn off its "Start with Windows" option.** 2.0 has its own autostart entry; with both versions running you get every reminder twice.
- Tagwerk now needs the free .NET 10 Desktop Runtime (see below).

### New
- **Search** for events up to one year back and ahead (`Ctrl+F`).
- **The window remembers its size and position,** also after restarting Windows with Tagwerk still open. Version 1.x always started at the same size.
- **Default alert "1 day before"** for events without an alert of their own.

### Changed
- **Less memory in the background.** Closing the window really frees it; only the widget and reminders keep running.
- **Shortcuts:** new event is now `Ctrl+N` (was `N`), sync is `F5` (was `R`), and `Ctrl+,` opens the settings.

### Known issues
- **Google: your main calendar can be missing** from the list, while your other Google calendars are shown. A fix is being tested. Until then, 1.6.8 remains available.
- If iCloud and Google use the same email address, their calendars appear in one group.
- The pop-up calendar in the date fields is still light in dark mode.

## 1.6.8
### Fixed
- **Dragging in the month view no longer covers other events.** When you drag an event onto a day that already has entries, those entries move down a line to make room for the preview.

## 1.6.7
### Fixed
- **Settings are now also backed up in Tagwerk's program folder.** Calendar colors and names, theme, language and remembered invitees are restored automatically if the app's internal browser storage is ever empty, for example after an update.
- Note for 1.6.6 users: the update to 1.6.6 reset these settings once (e.g. a dark theme became light, which also made the widget light). Set them again once – from now on they stay.

## 1.6.6
**Tagwerk now speaks English.**

### New
- **English interface.** Tagwerk follows your Windows language automatically. You can also pick *Deutsch* or *English* under ⚙ → General → Language.
  - Covers the whole app: calendar views, event panel, settings, desktop widget, tray menu and Windows notifications.
  - Dates and times follow the chosen language (English uses 24-hour time and weeks starting on Monday).

### Fixed
- **Local settings are kept after a restart.** Calendar colors, renamed calendars, theme, week numbers and remembered invitees could be lost after restarting Tagwerk. Tagwerk now always uses the same internal address, so the settings stay.

## 1.6.5
### New
- The version number is shown at the bottom of the settings sidebar and links to the releases page.

## 1.6.4
### Changed
- **Alerts work like on the iPhone.** Instead of entering a unit and a number, you choose from a fixed list:
  - Timed events: none, at time of event, 5 / 10 / 15 / 30 minutes, 1 / 2 hours, 1 / 2 days or 1 week before.
  - All-day events: on the day, 1 / 2 days or 1 week before, at 9:00.
  - Alerts set elsewhere with other values (e.g. 45 minutes) are kept and shown as they are.
- Calendar groups in the settings are titled **iCloud** and **Google** instead of the account's email address. The address only appears if you have several accounts of the same kind.

## 1.6.3
**First public release on GitHub.**

### New
- **Google sign-in stays valid.** The setup guide now walks you through publishing your own Google client, so Google no longer signs you out every 7 days. The guide includes the home page and privacy policy URLs Google asks for.
- If a Google sign-in still expires, Tagwerk shows a notification and a **Sign in with Google again** button in the sidebar.
- Windows builds are created automatically by GitHub Actions for every release.

## 1.6.2 and earlier
Everything Tagwerk can do so far:

- **iCloud and Google Calendar, two-way:** view, create, edit, move and resize by drag, delete. Several accounts at the same time.
- **Fast paging:** one year back and forward is preloaded. Tagwerk syncs every 60 seconds and when the window gets focus.
- **Views:** day, 3 days, week, month. Mini month in the sidebar and optional week numbers.
- **Multi-day events** (e.g. vacations) are shown as one continuous bar in the month view and in the all-day row.
- **Event panel on the right** (like Notion Calendar): the window grows for it, so the calendar keeps its size. It has the same fields as on the iPhone: title, location, all-day, start and end, travel time, repeat and its end, calendar, invitees, two alerts, URL and notes.
- **Invitees** are suggested from your iCloud contacts and from addresses you invited before.
- **Birthday calendar** from your iCloud contacts („🎁 Name“, with the age in the notes), like on the iPhone.
- **Subscriptions** by link (webcal/https .ics), e.g. holidays or waste collection.
- **Windows notifications** for alerts, plus a default alert for events without one.
- **Desktop widget** with upcoming events. It can be moved and resized, can stay always on top, and scrolls one event at a time.
- **Start with Windows**, optionally minimized (widget only). Tagwerk keeps running in the tray.
- **Rename and recolor calendars** locally. Nothing changes on your iPhone.
- **Themes:** light, dark, or follow Windows.
- Right-click menus, keyboard shortcuts (`T`, `N`, `←/→`, `D/3/W/M`, `R`) and a month view where the mouse wheel changes months and dragging keeps the time.
- Apple credentials are only an app-specific password, stored encrypted with Windows DPAPI on your PC.
