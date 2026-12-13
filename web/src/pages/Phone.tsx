import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { PhoneIcon } from '../components/Icons'
import { api, type RemindersView, ApiError, telOf, type Factory } from '../lib/api'
import { IssueLabels, LiveEvents, ScopeLabels, type OutboundView } from '../lib/contracts'
import { timeLabel } from '../lib/format'
import { RESET_EVENT } from '../lib/reset'
import { useLiveEvent, useResync } from '../lib/live'

// The simulator drives the same intake as Applink through /api/sim/ussd and /api/sim/sms (docs/API.md).

const DEFAULT_PHONES = ['sim-01', 'sim-02', 'sim-03', 'sim-04', 'sim-05']
const SERVICE_CODE = '*213*123'
const SIM_ID = /^sim-[a-z0-9-]{1,32}$/
const STEP_PAUSE_MS = 900 // quick report: long enough to read each USSD screen on video

interface SentSms { id: string; text: string; at: string }
/** step changes on every screen shown, so the dialog starts fresh even when a screen repeats. */
interface UssdSession { sessionId: string; screen: string; final: boolean; step: number }
let ussdStep = 0

const nowHm = () => new Date().toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })

/** The phone's status-bar clock. */
function useClock() {
  const [time, setTime] = useState(nowHm)
  useEffect(() => {
    const t = setInterval(() => setTime(nowHm()), 15000)
    return () => clearInterval(t)
  }, [])
  return time
}

// Kept at module level so they survive switching pages; cleared on demo reset.
const memory = {
  extraPhones: [] as string[],
  sent: new Map<string, SentSms[]>(),
  seen: new Set<string>(),
}
window.addEventListener(RESET_EVENT, () => {
  memory.sent.clear()
  memory.seen.clear()
})

const pause = (ms: number) => new Promise((r) => setTimeout(r, ms))
const errorText = (e: unknown) =>
  e instanceof ApiError && e.status === 403
    ? 'The simulator answers only on the demo laptop.'
    : e instanceof Error
      ? e.message
      : String(e)

export default function Phone() {
  const [phones, setPhones] = useState(() => [...DEFAULT_PHONES, ...memory.extraPhones])
  const [phone, setPhone] = useState(DEFAULT_PHONES[0])
  const [mode, setMode] = useState<'ussd' | 'sms'>('ussd')
  const [messages, setMessages] = useState<OutboundView[]>([]) // everything sent to sim-* phones, oldest first
  const [sent, setSent] = useState<SentSms[]>(() => memory.sent.get(DEFAULT_PHONES[0]) ?? [])
  const [seen, setSeen] = useState(() => new Set(memory.seen))
  const [dial, setDial] = useState(`${SERVICE_CODE}*4821#`)
  const [session, setSession] = useState<UssdSession | null>(null)
  const [busy, setBusy] = useState(false) // one request in flight
  const [flowing, setFlowing] = useState(false) // a quick report is running, including the pauses between screens
  const locked = busy || flowing
  const [error, setError] = useState<string | null>(null)
  const [factories, setFactories] = useState<Factory[]>([])
  const clock = useClock()

  const addMessages = useCallback((incoming: OutboundView[]) => {
    const sims = incoming.filter((m) => m.to.startsWith('tel:sim-'))
    if (sims.length === 0) return
    setMessages((prev) => {
      const ids = new Set(prev.map((m) => m.id))
      const merged = [...prev, ...sims.filter((m) => !ids.has(m.id))]
      return merged.length === prev.length ? prev : merged.sort((a, b) => a.createdAt.localeCompare(b.createdAt))
    })
  }, [])

  useResync(() => {
    api.outbox().then((list) => {
      // Messages that were already there when the page opened count as read.
      list.forEach((m) => memory.seen.add(m.id))
      setSeen(new Set(memory.seen))
      addMessages(list)
    }, () => {})
  })
  const markSeen = (list: OutboundView[]) => {
    const unseen = list.filter((m) => !memory.seen.has(m.id))
    if (unseen.length === 0) return
    unseen.forEach((m) => memory.seen.add(m.id))
    setSeen(new Set(memory.seen))
  }
  /** Messages for the phone whose SMS tab is open are read the moment they arrive. */
  const receive = (list: OutboundView[]) => {
    addMessages(list)
    if (mode === 'sms') markSeen(list.filter((m) => m.kind === 'sms' && m.to === telOf(phone)))
  }
  useLiveEvent<OutboundView>(LiveEvents.outbound, (m) => receive([m]))
  useEffect(() => {
    api.factories().then(setFactories, () => {})
    const onReset = () => {
      setMessages([])
      setSent([])
      setSession(null)
      setSeen(new Set())
    }
    window.addEventListener(RESET_EVENT, onReset)
    return () => window.removeEventListener(RESET_EVENT, onReset)
  }, [])

  const tel = telOf(phone)
  const smsFor = useCallback(
    (p: string) => messages.filter((m) => m.kind === 'sms' && m.to === telOf(p)),
    [messages],
  )
  const inbox = smsFor(phone)

  const openSms = () => {
    setMode('sms')
    markSeen(inbox)
  }

  const switchPhone = (p: string) => {
    if (locked) return
    memory.sent.set(phone, sent)
    setPhone(p)
    setSent(memory.sent.get(p) ?? [])
    setSession(null)
    setError(null)
    if (mode === 'sms') markSeen(smsFor(p))
  }

  const addPhone = (raw: string) => {
    const p = raw.trim().toLowerCase()
    if (!SIM_ID.test(p)) {
      setError('Simulator phones look like sim-06.')
      return false
    }
    if (!phones.includes(p)) {
      memory.extraPhones.push(p)
      setPhones((prev) => [...prev, p])
    }
    switchPhone(p)
    return true
  }

  // ---------- USSD ----------
  const showUssd = (sessionId: string, replies: OutboundView[]): UssdSession | null => {
    receive(replies)
    const screen = replies.filter((m) => m.kind === 'ussd').at(-1)
    if (!screen) {
      setSession(null)
      setError('No USSD screen came back. Check the API window.')
      return null
    }
    const next = { sessionId, screen: screen.message, final: screen.final, step: ++ussdStep }
    setSession(next)
    return next
  }

  const startUssd = async (dialled: string): Promise<UssdSession | null> => {
    setError(null)
    setBusy(true)
    setSession({ sessionId: '', screen: '', final: false, step: ++ussdStep }) // "running" dialog
    try {
      const r = await api.simUssd(phone, '', dialled, 'mo-init')
      return showUssd(r.sessionId, r.messages)
    } catch (e) {
      setSession(null)
      setError(errorText(e))
      return null
    } finally {
      setBusy(false)
    }
  }

  const replyUssd = async (s: UssdSession, input: string): Promise<UssdSession | null> => {
    setError(null)
    setBusy(true)
    try {
      const r = await api.simUssd(phone, s.sessionId, input, 'mo-cont')
      return showUssd(r.sessionId, r.messages)
    } catch (e) {
      setSession(null)
      setError(errorText(e))
      return null
    } finally {
      setBusy(false)
    }
  }

  // ---------- SMS ----------
  const sendSms = async (text: string) => {
    const body = text.trim()
    if (!body) return
    setError(null)
    setBusy(true)
    const item = { id: crypto.randomUUID(), text: body, at: new Date().toISOString() }
    setSent((prev) => {
      const next = [...prev, item]
      memory.sent.set(phone, next)
      return next
    })
    try {
      const r = await api.simSms(phone, body)
      addMessages(r.messages)
      markSeen(r.messages.filter((m) => m.kind === 'sms' && m.to === telOf(phone))) // the SMS tab is open
    } catch (e) {
      setError(errorText(e))
    } finally {
      setBusy(false)
    }
  }

  // ---------- Quick report: the same screens a worker would press, one by one ----------
  const quickReport = async (q: QuickChoice) => {
    if (locked) return
    setFlowing(true) // hold the phone for the whole flow, so nobody switches phones between screens
    try {
      if (q.channel === 'sms') {
        openSms()
        await sendSms(`ekota ${q.factory} ${q.issue} ${q.scope}`)
        return
      }
      setMode('ussd')
      const dialled = `${SERVICE_CODE}*${q.factory}#`
      setDial(dialled)
      const s1 = await startUssd(dialled)
      if (!s1 || s1.final) return
      await pause(STEP_PAUSE_MS)
      const s2 = await replyUssd(s1, String(q.issue + 1)) // screen 1: "1 No", then issues 1-4 as options 2-5
      if (!s2 || s2.final) return
      await pause(STEP_PAUSE_MS)
      await replyUssd(s2, String(q.scope))
    } finally {
      setFlowing(false)
    }
  }

  const thread = useMemo(() => {
    const items = [
      ...sent.map((s) => ({ id: s.id, dir: 'out' as const, text: s.text, at: s.at })),
      ...inbox.map((m) => ({ id: m.id, dir: 'in' as const, text: m.message, at: m.createdAt })),
    ]
    return items.sort((a, b) => a.at.localeCompare(b.at))
  }, [sent, inbox])

  const activity = useMemo(() => [...messages].reverse().slice(0, 40), [messages])

  return (
    <section>
      <div className="page-head">
        <div>
          <h1>Phone simulator</h1>
          <p>
            A worker's basic phone. USSD and SMS go through the same intake as Banglalink Applink; only the
            simulator's <code>sim-*</code> numbers are allowed here, so it can never text a real phone.
          </p>
        </div>
      </div>

      {error && <div className="alert">{error}</div>}

      <div className="phone-layout">
        <div>
          <PhoneChips
            phones={phones}
            current={phone}
            unread={(p) => smsFor(p).filter((m) => !seen.has(m.id)).length}
            disabled={locked}
            onPick={switchPhone}
            onAdd={addPhone}
          />
          <div className="phone">
            <div className="phone-screen">
              <div className="phone-status">
                <span>{clock}</span>
                <span>SIM · {phone}</span>
              </div>
              <div className="phone-header">
                <span className="who">{mode === 'ussd' ? 'Phone' : 'Messages · Ekota'}</span>
              </div>

              {mode === 'ussd' ? (
                <Dialer dial={dial} setDial={setDial} busy={locked} onCall={() => startUssd(dial)} />
              ) : (
                <SmsThread thread={thread} busy={locked} onSend={sendSms} />
              )}

              <div className="phone-tabs">
                <button aria-pressed={mode === 'ussd'} onClick={() => setMode('ussd')}>
                  Dial (USSD)
                </button>
                <button aria-pressed={mode === 'sms'} onClick={openSms}>
                  SMS {inbox.some((m) => !seen.has(m.id)) && mode !== 'sms' ? '•' : ''}
                </button>
              </div>

              {session && mode === 'ussd' && (
                <UssdDialog
                  key={session.step}
                  session={session}
                  busy={locked}
                  onSend={(input) => replyUssd(session, input)}
                  onClose={() => setSession(null)}
                />
              )}
            </div>
          </div>
        </div>

        <div className="side-stack">
          <QuickReport phone={phone} factories={factories} busy={locked} onRun={quickReport} />
          <MonthlyReminder
            phone={phone}
            busy={locked}
            refreshKey={messages.length}
            onText={(text) => {
              if (locked) return
              openSms()
              void sendSms(text)
            }}
            onError={setError}
          />
          <div className="card panel">
            <div className="panel-title">
              <h2>Messages to simulator phones</h2>
              <span className="muted small">live, newest first</span>
            </div>
            {activity.length === 0 ? (
              <p className="muted small" style={{ margin: 0 }}>Nothing sent yet.</p>
            ) : (
              <div className="log">
                {activity.map((m) => (
                  <div className="log-row" key={m.id} style={m.to === tel ? { fontWeight: 600 } : undefined}>
                    <span>{timeLabel(m.createdAt)}</span>
                    <span>{m.to.replace('tel:', '')}</span>
                    <span>
                      {m.kind === 'ussd' ? '[USSD] ' : ''}
                      {m.message}
                    </span>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      </div>
    </section>
  )
}

function PhoneChips(props: {
  phones: string[]
  current: string
  unread: (p: string) => number
  disabled: boolean
  onPick: (p: string) => void
  onAdd: (p: string) => boolean
}) {
  const [adding, setAdding] = useState('')
  return (
    <div className="phone-chips">
      {props.phones.map((p) => {
        const n = props.unread(p)
        return (
          <button
            key={p}
            className="chip"
            aria-pressed={p === props.current}
            disabled={props.disabled && p !== props.current}
            onClick={() => props.onPick(p)}
          >
            {p}
            {n > 0 && <span className="unread" key={n}>{n}</span>}
          </button>
        )
      })}
      <form
        onSubmit={(e) => {
          e.preventDefault()
          if (props.onAdd(adding)) setAdding('')
        }}
      >
        <input
          className="input mono"
          style={{ width: 96, padding: '4px 10px', fontSize: '0.85rem' }}
          placeholder="sim-06"
          value={adding}
          onChange={(e) => setAdding(e.target.value)}
          aria-label="Add a simulator phone"
        />
      </form>
    </div>
  )
}

const KEYS = ['1', '2', '3', '4', '5', '6', '7', '8', '9', '*', '0', '#']

function Dialer({ dial, setDial, busy, onCall }: { dial: string; setDial: (v: string) => void; busy: boolean; onCall: () => void }) {
  return (
    <div className="dialer">
      <input
        className="dial-display"
        value={dial}
        onChange={(e) => setDial(e.target.value.replace(/[^0-9*#]/g, ''))}
        onKeyDown={(e) => e.key === 'Enter' && dial && !busy && onCall()}
        aria-label="Number to dial"
      />
      <div className="muted small" style={{ textAlign: 'center', color: '#5b6470' }}>
        {SERVICE_CODE}*&lt;factory&gt;# or {SERVICE_CODE}#
      </div>
      <div className="keypad">
        {KEYS.map((k) => (
          <button key={k} className="key" onClick={() => setDial(dial + k)}>
            {k}
          </button>
        ))}
      </div>
      <div className="call-row">
        <span style={{ width: 60 }} />
        <button className="call-btn" onClick={onCall} disabled={busy || !dial} aria-label="Call">
          <PhoneIcon />
        </button>
        <button className="back-btn" onClick={() => setDial(dial.slice(0, -1))} aria-label="Delete">
          ⌫
        </button>
      </div>
    </div>
  )
}

function UssdDialog({ session, busy, onSend, onClose }: {
  session: UssdSession
  busy: boolean
  onSend: (input: string) => void
  onClose: () => void
}) {
  const [input, setInput] = useState('') // the dialog is keyed by step, so each screen starts empty

  // Menu lines look like "2 Pay/OT": offer their numbers as one-tap buttons.
  const options = session.screen.split('\n').map((l) => /^(\d)\s/.exec(l)?.[1]).filter((x): x is string => !!x)
  const submit = () => {
    if (input.trim() && !busy) onSend(input.trim())
  }

  return (
    <div className="ussd-overlay">
      <div className="ussd-dialog" role="dialog" aria-label="USSD">
        {session.screen === '' ? (
          <p className="ussd-busy">USSD code running…</p>
        ) : (
          <>
            <p className="ussd-text">{session.screen}</p>
            {!session.final && (
              <>
                <input
                  autoFocus
                  className="ussd-input"
                  value={input}
                  inputMode="numeric"
                  onChange={(e) => setInput(e.target.value)}
                  onKeyDown={(e) => e.key === 'Enter' && submit()}
                  aria-label="Reply"
                />
                {options.length > 0 && (
                  <div className="ussd-quick">
                    {options.map((o) => (
                      <button key={o} disabled={busy} onClick={() => onSend(o)}>
                        {o}
                      </button>
                    ))}
                  </div>
                )}
              </>
            )}
            <div className="ussd-actions">
              {session.final ? (
                <button onClick={onClose}>OK</button>
              ) : (
                <>
                  <button onClick={onClose}>Cancel</button>
                  <button onClick={submit} disabled={busy}>
                    {busy ? '…' : 'Send'}
                  </button>
                </>
              )}
            </div>
          </>
        )}
      </div>
    </div>
  )
}

interface ThreadItem { id: string; dir: 'in' | 'out'; text: string; at: string }

function SmsThread({ thread, busy, onSend }: { thread: ThreadItem[]; busy: boolean; onSend: (text: string) => void }) {
  const [text, setText] = useState('ekota 4821 1 1')
  const endRef = useRef<HTMLDivElement>(null)
  const [mountedAt] = useState(() => new Date().toISOString()) // only messages after this slide in
  useEffect(() => {
    // Block body on purpose: newer browsers return a Promise from scrollIntoView, which React would take as cleanup.
    endRef.current?.scrollIntoView({ block: 'end' })
  }, [thread.length])

  return (
    <>
      <div className="thread">
        {thread.length === 0 && (
          <p style={{ color: '#5b6470', fontSize: '0.85rem', textAlign: 'center', marginTop: 40 }}>
            Text <code>ekota &lt;factory&gt; &lt;issue 1-4&gt; &lt;where 1-3&gt;</code>
            <br />
            to report. Example: ekota 4821 1 1
          </p>
        )}
        {thread.map((m) => (
          <div
            key={m.id}
            className={[
              'bubble',
              m.dir === 'in' ? 'bubble-in' : 'bubble-out',
              m.dir === 'in' && m.at > mountedAt ? 'fresh' : '',
              m.dir === 'in' && m.text.includes('case is open') ? 'bubble-case' : '',
            ].join(' ')}
          >
            {m.text}
            <time>{timeLabel(m.at)}</time>
          </div>
        ))}
        <div ref={endRef} />
      </div>
      <form
        className="compose"
        onSubmit={(e) => {
          e.preventDefault()
          if (!busy) onSend(text)
        }}
      >
        <input value={text} onChange={(e) => setText(e.target.value)} aria-label="SMS text" />
        <button type="submit" disabled={busy || !text.trim()}>
          Send
        </button>
      </form>
    </>
  )
}

interface QuickChoice { factory: string; issue: number; scope: number; channel: 'ussd' | 'sms' }

function QuickReport({ phone, factories, busy, onRun }: {
  phone: string
  factories: Factory[]
  busy: boolean
  onRun: (q: QuickChoice) => void
}) {
  const [q, setQ] = useState<QuickChoice>({ factory: '4821', issue: 1, scope: 1, channel: 'ussd' })
  const codes = factories.length ? factories.map((f) => f.code) : ['4821', '5307', '6150']
  return (
    <div className="card panel">
      <div className="panel-title">
        <h2>Quick report</h2>
        <span className="muted small">presses the keys for you, screen by screen</span>
      </div>
      <div className="form-row">
        <label className="field">
          Factory
          <select className="input" value={q.factory} onChange={(e) => setQ({ ...q, factory: e.target.value })}>
            {codes.map((c) => (
              <option key={c} value={c}>
                {c}
              </option>
            ))}
          </select>
        </label>
        <label className="field">
          Issue
          <select className="input" value={q.issue} onChange={(e) => setQ({ ...q, issue: Number(e.target.value) })}>
            {Object.entries(IssueLabels).map(([k, v]) => (
              <option key={k} value={k}>
                {k} {v}
              </option>
            ))}
          </select>
        </label>
        <label className="field">
          Where
          <select className="input" value={q.scope} onChange={(e) => setQ({ ...q, scope: Number(e.target.value) })}>
            {Object.entries(ScopeLabels).map(([k, v]) => (
              <option key={k} value={k}>
                {k} {v}
              </option>
            ))}
          </select>
        </label>
        <label className="field">
          By
          <select className="input" value={q.channel} onChange={(e) => setQ({ ...q, channel: e.target.value as QuickChoice['channel'] })}>
            <option value="ussd">USSD</option>
            <option value="sms">SMS</option>
          </select>
        </label>
        <button className="btn btn-primary" disabled={busy} onClick={() => onRun(q)}>
          Report from {phone}
        </button>
      </div>
    </div>
  )
}

/**
 * Applink Subscription in the simulator: a phone texts "ekota join" or "ekota stop", and the demo button sends this
 * month's reminder to the simulator phones that joined. Real subscribers get it from Applink's monthly broadcast.
 */
function MonthlyReminder({ phone, busy, refreshKey, onText, onError }: {
  phone: string
  busy: boolean
  refreshKey: number
  onText: (text: string) => void
  onError: (message: string | null) => void
}) {
  const [view, setView] = useState<RemindersView | null>(null)
  const [sending, setSending] = useState(false)
  const load = useCallback(() => {
    api.reminders().then(setView, () => setView(null))
  }, [])
  useEffect(load, [load, refreshKey]) // every new message may be a join or stop reply
  useEffect(() => {
    window.addEventListener(RESET_EVENT, load)
    return () => window.removeEventListener(RESET_EVENT, load)
  }, [load])

  const send = async () => {
    onError(null)
    setSending(true)
    try {
      await api.sendReminder()
      load()
    } catch (e) {
      onError(errorText(e))
    } finally {
      setSending(false)
    }
  }

  const joined = view?.simulatorSubscribers ?? 0
  const last = view?.lastRun
  return (
    <div className="card panel">
      <div className="panel-title">
        <h2>Monthly reminder</h2>
        <span className="muted small">Applink Subscription, free to the worker</span>
      </div>
      <p className="muted small" style={{ marginTop: 0 }}>
        A worker texts <code>ekota join</code> for one free reminder SMS a month, and <code>ekota stop</code> to
        leave. Ekota keeps no list of who joined: Applink does.
      </p>
      <div className="form-row">
        <button className="btn" disabled={busy} onClick={() => onText('ekota join')}>
          Join from {phone}
        </button>
        <button className="btn" disabled={busy} onClick={() => onText('ekota stop')}>
          Stop
        </button>
        <button className="btn btn-primary" disabled={busy || sending || joined === 0} onClick={send}>
          Send this month's reminder
        </button>
      </div>
      <p className="muted small" style={{ marginBottom: 0 }}>
        {joined === 1 ? '1 simulator phone has' : `${joined} simulator phones have`} joined. Applink broadcast on
        the 1st: {view?.enabled ? 'on' : 'off'}
        {last ? ` · last ${last.month}: ${last.outcome}` : ''}
      </p>
    </div>
  )
}
