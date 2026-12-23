import { startOfDay, addDays, fmtMonth, isoWeek, sameDay, startOfWeek, weekdays } from './date'
import { t, tErr } from './i18n'
import type { State } from './store'
import type { useICloud } from './sync'

type Props = {
  state: State
  setState: (fn: (s: State) => State) => void
  cursor: number
  setCursor: (t: number) => void
  ic: ReturnType<typeof useICloud>
  onNew: () => void
  onConnect: () => void
}

function MiniMonth({ cursor, setCursor, kw }: { cursor: number; setCursor: (t: number) => void; kw: boolean }) {
  const first = new Date(cursor)
  first.setDate(1)
  const gridStart = startOfWeek(first.getTime())
  const cells = Array.from({ length: 42 }, (_, i) => addDays(gridStart, i))
  const shift = (n: number) => {
    const d = new Date(cursor)
    d.setMonth(d.getMonth() + n, 1)
    setCursor(d.getTime())
  }
  return (
    <div className="mini">
      <div className="mini-head">
        <button onClick={() => shift(-1)}>‹</button>
        <span>{fmtMonth(cursor)}</span>
        <button onClick={() => shift(1)}>›</button>
      </div>
      <div className={'mini-grid' + (kw ? ' with-kw' : '')}>
        {kw && <span className="mini-wd mini-kw">{t('KW')}</span>}
        {weekdays(true).map((d) => <span key={d} className="mini-wd">{d}</span>)}
        {cells.map((c, i) => [
          kw && i % 7 === 0 ? <span key={'kw' + c} className="mini-kw">{isoWeek(c)}</span> : null,
          <button
            key={c}
            className={'mini-day' + (new Date(c).getMonth() !== first.getMonth() ? ' other' : '') + (sameDay(c, Date.now()) ? ' today' : '') + (sameDay(c, cursor) ? ' sel' : '')}
            onClick={() => setCursor(c)}
          >
            {new Date(c).getDate()}
          </button>,
        ])}
      </div>
    </div>
  )
}

export default function Sidebar({ state, setState, cursor, setCursor, ic, onNew, onConnect }: Props) {
  const st = ic.status
  const toggle = (id: string) => setState((s) => ({ ...s, calendars: s.calendars.map((c) => (c.id === id ? { ...c, visible: !c.visible } : c)) }))
  const only = (id: string) => setState((s) => ({ ...s, calendars: s.calendars.map((c) => ({ ...c, visible: c.id === id })) }))
  const all = () => setState((s) => ({ ...s, calendars: s.calendars.map((c) => ({ ...c, visible: true })) }))
  // oben die eigenen Kalender, darunter die Abos (ohne E-Mail-Adressen)
  const isSub = (c: State['calendars'][number]) => c.account === 'Abos' || c.kind === 'sub'
  const groups: [string, State['calendars']][] = (
    [['Kalender', state.calendars.filter((c) => !isSub(c))], ['Abos', state.calendars.filter(isSub)]] as [string, State['calendars']][]
  ).filter(([, l]) => l.length > 0)

  return (
    <aside className="side">
      <div className="brand">
        <img className="logo" src="/favicon.svg" alt="" /> Tagwerk
      </div>
      <div className="side-btns">
        <button className="btn-primary" onClick={onNew} title={t('Neuer Termin (N)')}>{t('＋ Termin')}</button>
        <button onClick={() => setCursor(startOfDay(Date.now()))} title={t('Heute (T)')}>{t('Heute')}</button>
      </div>
      <MiniMonth cursor={cursor} setCursor={setCursor} kw={!!state.settings.weekNumbers} />

      <div className="side-section">
        {!st.configured && (
          <button className="connect" onClick={onConnect}>{t('Kalender verbinden …')}</button>
        )}
        {groups.map(([head, cals]) => (
          <div key={head} className="acc">
            <div className="acc-head">{t(head)}</div>
            {cals.map((c) => (
              <label key={c.id} className="cal-item" onDoubleClick={() => only(c.id)} title={(c.account && c.account !== 'Abos' ? c.account + ' · ' : '') + t('Doppelklick: nur diesen anzeigen')}>
                <input type="checkbox" checked={c.visible} onChange={() => toggle(c.id)} style={{ accentColor: c.color }} />
                <span className="dot" style={{ background: c.color }} />
                <span className="cal-name">{c.name}</span>
              </label>
            ))}
          </div>
        ))}
        {state.calendars.some((c) => !c.visible) && <button className="ghost small-link" onClick={all}>{t('alle anzeigen')}</button>}
        {st.accounts.some((a) => a.kind === 'google' && /GOOGLE_RELOGIN/.test(a.error ?? '')) ? (
          <div className="relogin">
            <div className="hint">{t('Google-Anmeldung abgelaufen. Bitte neu anmelden.')}</div>
            <button className="btn-primary" onClick={() => ic.loginGoogle().then(() => ic.refresh(true)).catch(() => {})}>{t('Mit Google neu anmelden')}</button>
          </div>
        ) : (
          st.state === 'error' && st.error && <div className="hint err">{tErr(st.error)}</div>
        )}
      </div>
    </aside>
  )
}
