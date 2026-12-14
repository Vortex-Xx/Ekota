import { useCallback, useEffect, useRef, useState, type Dispatch, type SetStateAction } from 'react'
import { LockIcon, OpenLockIcon } from '../components/Icons'
import { api, ApiError, type Factory } from '../lib/api'
import { LiveEvents, type BucketView, type CaseView } from '../lib/contracts'
import { caseSummary, dateTimeLabel, issueLabel, periodLabel, scopeLabel, shortTag, timeLabel } from '../lib/format'
import { announceReset, RESET_EVENT } from '../lib/reset'
import { useLiveEvent, useResync } from '../lib/live'

/** tag -> a stamp that changes each time the animation should (re)start */
type Flags = Record<string, number>

const DEFAULT_THRESHOLD = 5 // SEAL_THRESHOLD's default; shown only until the first bucket reports its own k
const POLL_MS = 5000 // safety net: catches a reset or report made outside this page (e.g. curl)

export default function Dashboard() {
  const [buckets, setBuckets] = useState<BucketView[]>([])
  const [cases, setCases] = useState<CaseView[]>([])
  const [factories, setFactories] = useState<Record<string, Factory>>({})
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [opening, setOpening] = useState<Flags>({})
  const [bumped, setBumped] = useState<Flags>({})
  const [fresh, setFresh] = useState<Flags>({})
  const [banner, setBanner] = useState<CaseView | null>(null)
  const [error, setError] = useState<string | null>(null)

  const bucketsRef = useRef<BucketView[]>([])
  const loadedRef = useRef(false)
  const lastEventRef = useRef(0)
  const timers = useRef(new Set<ReturnType<typeof setTimeout>>())

  const later = useCallback((ms: number, fn: () => void) => {
    const t = setTimeout(() => {
      timers.current.delete(t)
      fn()
    }, ms)
    timers.current.add(t)
  }, [])
  useEffect(() => {
    const pending = timers.current
    return () => pending.forEach(clearTimeout)
  }, [])

  const flag = useCallback(
    (set: Dispatch<SetStateAction<Flags>>, tag: string, ms: number) => {
      const stamp = Date.now() + Math.random()
      set((prev) => ({ ...prev, [tag]: stamp }))
      later(ms, () =>
        set((prev) => {
          if (prev[tag] !== stamp) return prev
          const next = { ...prev }
          delete next[tag]
          return next
        }),
      )
    },
    [later],
  )

  /** Merge buckets in, keeping each card where it already is, and start the matching animation. */
  const applyBuckets = useCallback(
    (incoming: BucketView[], replace: boolean, animate: boolean) => {
      const prev = bucketsRef.current
      const prevByTag = new Map(prev.map((b) => [b.tag, b]))
      const inByTag = new Map(incoming.map((b) => [b.tag, b]))
      const kept = replace ? prev.filter((b) => inByTag.has(b.tag)) : prev
      const next = [
        ...kept.map((b) => inByTag.get(b.tag) ?? b),
        ...incoming.filter((b) => !prevByTag.has(b.tag)),
      ]
      if (animate) {
        for (const b of next) {
          const old = prevByTag.get(b.tag)
          if (!old) flag(setFresh, b.tag, 600)
          else if (old.state === 'Sealed' && b.state === 'Open') flag(setOpening, b.tag, 2600)
          else if (b.count > old.count) flag(setBumped, b.tag, 900)
        }
      }
      bucketsRef.current = next
      setBuckets(next)
    },
    [flag],
  )

  const load = useCallback(() => {
    const started = Date.now()
    Promise.all([api.buckets(), api.cases()]).then(
      ([b, c]) => {
        if (started < lastEventRef.current) return // a live event is newer than this snapshot
        applyBuckets(b, true, loadedRef.current)
        setCases(c)
        setError(null)
        loadedRef.current = true
      },
      (e: unknown) => setError(e instanceof Error ? e.message : String(e)),
    )
  }, [applyBuckets])

  useResync(load)
  useEffect(() => {
    const t = setInterval(load, POLL_MS)
    return () => clearInterval(t)
  }, [load])
  useEffect(() => {
    api.factories().then(
      (list) => setFactories(Object.fromEntries(list.map((f) => [f.code, f]))),
      () => { /* names are a nicety; codes still show */ },
    )
  }, [])

  useLiveEvent<BucketView>(LiveEvents.bucketUpdated, (b) => {
    lastEventRef.current = Date.now()
    applyBuckets([b], false, true)
    // A report after the unlock only updates the count: refetch cases for the new reportCount.
    if (b.state === 'Open') api.cases().then(setCases, () => {})
  })

  useLiveEvent<CaseView>(LiveEvents.caseOpened, (c) => {
    lastEventRef.current = Date.now()
    setCases((prev) => [c, ...prev.filter((x) => x.id !== c.id)])
    setBanner(c)
    later(9000, () => setBanner((cur) => (cur?.id === c.id ? null : cur)))
  })

  const selectCase = useCallback((id: string) => {
    setSelectedId(id)
    setBanner(null)
    api.caseById(id).then(
      (c) => setCases((prev) => prev.map((x) => (x.id === c.id ? c : x))),
      () => {},
    )
  }, [])

  const onReset = useCallback(() => {
    bucketsRef.current = []
    loadedRef.current = false
    setBuckets([])
    setCases([])
    setSelectedId(null)
    setBanner(null)
    load()
  }, [load])
  // A reset from this tab or any other (lib/reset.ts) clears the board.
  useEffect(() => {
    window.addEventListener(RESET_EVENT, onReset)
    return () => window.removeEventListener(RESET_EVENT, onReset)
  }, [onReset])

  const caseByTag = new Map(cases.map((c) => [c.tag, c]))
  const sealed = buckets.filter((b) => b.state === 'Sealed')
  const waiting = sealed.reduce((n, b) => n + b.count, 0)
  const threshold = buckets[0]?.threshold ?? DEFAULT_THRESHOLD
  const selected = cases.find((c) => c.id === selectedId) ?? null

  return (
    <section>
      <div className="page-head">
        <div>
          <h1>Dashboard</h1>
          <p>
            Each report is sealed in a bucket for one factory, issue, place and month. A bucket opens only when{' '}
            {threshold} different workers report the same thing. Until then it stays sealed, and the database alone reveals nothing.
          </p>
        </div>
        <span className="spacer" />
        <ResetButton onDone={announceReset} />
      </div>

      {error && <div className="alert">{error}</div>}

      <div className="stats">
        <Stat value={sealed.length} label="Sealed buckets" />
        <Stat value={waiting} label="Reports waiting, unreadable" />
        <Stat value={cases.length} label="Cases opened" />
        <Stat value={threshold} label="Reports needed to open" />
      </div>

      <div className="dash-grid">
        <div>
          <div className="panel-title">
            <h2>Buckets</h2>
            <span className="muted small">live</span>
          </div>
          {buckets.length === 0 ? (
            <div className="card empty">No buckets yet. Send a report from the phone simulator.</div>
          ) : (
            <div className="buckets">
              {buckets.map((b) => (
                <BucketCard
                  key={b.tag}
                  bucket={b}
                  openedCase={caseByTag.get(b.tag)}
                  opening={opening[b.tag]}
                  bumped={bumped[b.tag]}
                  fresh={fresh[b.tag]}
                  onOpenCase={selectCase}
                />
              ))}
            </div>
          )}
        </div>

        <aside className="side-stack">
          <div className="card panel">
            <div className="panel-title">
              <h2>Opened cases</h2>
              <span className="muted small">{cases.length}</span>
            </div>
            {cases.length === 0 ? (
              <p className="muted small" style={{ margin: 0 }}>
                No case is open. A case appears here the moment a bucket reaches {threshold} reports.
              </p>
            ) : (
              <div className="cases">
                {cases.map((c) => (
                  <button
                    key={c.id}
                    className="case-row"
                    aria-pressed={c.id === selectedId}
                    onClick={() => selectCase(c.id)}
                  >
                    <strong>
                      Factory {c.factoryCode} · {issueLabel(c.issue)}
                    </strong>
                    <span className="muted small">
                      {scopeLabel(c.scope)} · {c.reportCount} reports · opened {timeLabel(c.openedAt)}
                    </span>
                  </button>
                ))}
              </div>
            )}
          </div>
          {selected && <CaseDetail c={selected} factory={factories[selected.factoryCode]} onClose={() => setSelectedId(null)} />}
        </aside>
      </div>

      {banner && (
        <div className="banner" role="status" onClick={() => selectCase(banner.id)}>
          <OpenLockIcon />
          <div>
            <strong>Case opened</strong>
            {caseSummary(banner)}
          </div>
        </div>
      )}
    </section>
  )
}

function Stat({ value, label }: { value: number; label: string }) {
  return (
    <div className="card stat">
      <div className="stat-value">{value}</div>
      <div className="stat-label">{label}</div>
    </div>
  )
}

function BucketCard(props: {
  bucket: BucketView
  openedCase?: CaseView
  opening?: number
  bumped?: number
  fresh?: number
  onOpenCase: (id: string) => void
}) {
  const { bucket: b, openedCase: c, opening, bumped, fresh, onOpenCase } = props
  const isOpen = b.state === 'Open'
  const dots = Array.from({ length: b.threshold }, (_, i) => i < b.count)

  return (
    <article
      className="bucket"
      data-state={b.state}
      data-opening={opening ? '' : undefined}
      data-bump={bumped ? '' : undefined}
      data-new={fresh ? '' : undefined}
      onClick={isOpen && c ? () => onOpenCase(c.id) : undefined}
      aria-label={isOpen ? `Open bucket, ${b.count} reports` : `Sealed bucket, ${b.count} of ${b.threshold}`}
    >
      <div className="bucket-head">
        <LockIcon className="bucket-lock" />
        <span className={`badge ${isOpen ? 'badge-open' : 'badge-sealed'}`}>{isOpen ? 'Open' : 'Sealed'}</span>
      </div>
      <div className="bucket-title">
        {isOpen ? (
          c ? (
            <>
              Factory {c.factoryCode}
              <br />
              {issueLabel(c.issue)} · {scopeLabel(c.scope)}
            </>
          ) : (
            'Opening…'
          )
        ) : (
          <>
            Sealed bucket <span className="mono">{shortTag(b.tag)}</span>
            <br />
            <span className="muted small">Factory, issue and place unreadable</span>
          </>
        )}
      </div>
      <div className="dots" aria-hidden="true">
        {dots.map((on, i) => (
          <span key={i} className="dot" data-on={on} />
        ))}
      </div>
      <div className="bucket-count" key={bumped}>
        {isOpen ? (
          <>
            {b.count} <span>reports</span>
          </>
        ) : (
          <>
            {b.count} <span>of {b.threshold}</span>
          </>
        )}
      </div>
      <div className="bucket-foot">
        {isOpen ? 'Case open with the compliance team' : `Opens at ${b.threshold} different workers`}
      </div>
    </article>
  )
}

function CaseDetail({ c, factory, onClose }: { c: CaseView; factory?: Factory; onClose: () => void }) {
  return (
    <div className="card panel case-detail">
      <div className="panel-title">
        <span className="badge badge-open">Case</span>
        <h2 style={{ flex: 1 }}>{caseSummary(c)}</h2>
        <button className="btn btn-sm" onClick={onClose} aria-label="Close case">
          ✕
        </button>
      </div>
      <dl>
        <dt>Factory</dt>
        <dd>
          {c.factoryCode}
          {factory && ` · ${factory.name}, ${factory.district}`}
        </dd>
        <dt>Issue</dt>
        <dd>{issueLabel(c.issue)}</dd>
        <dt>Where</dt>
        <dd>{scopeLabel(c.scope)}</dd>
        <dt>Month</dt>
        <dd>{periodLabel(c.period)}</dd>
        <dt>Reports</dt>
        <dd>{c.reportCount} different workers</dd>
        <dt>Opened</dt>
        <dd>{dateTimeLabel(c.openedAt)}</dd>
        <dt>Status</dt>
        <dd>{c.status}</dd>
        <dt>Bucket</dt>
        <dd className="mono">{shortTag(c.tag)}</dd>
      </dl>
      <p className="muted small" style={{ marginBottom: 0 }}>
        Who reported is never shown. Each reporter got an SMS that their report is part of this case.
      </p>
    </div>
  )
}

function ResetButton({ onDone }: { onDone: () => void }) {
  const [armed, setArmed] = useState(false)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState<string | null>(null)

  useEffect(() => {
    if (!armed) return
    const t = setTimeout(() => setArmed(false), 4000)
    return () => clearTimeout(t)
  }, [armed])

  const click = async () => {
    if (!armed) {
      setArmed(true)
      setMsg(null)
      return
    }
    setArmed(false)
    setBusy(true)
    try {
      await api.resetDemo()
      onDone()
    } catch (e) {
      const status = e instanceof ApiError ? e.status : 0
      setMsg(
        status === 403
          ? 'Reset works only on the demo laptop.'
          : status === 404 || status === 405
            ? 'Reset exists only in Development builds.'
            : e instanceof Error
              ? e.message
              : String(e),
      )
    } finally {
      setBusy(false)
    }
  }

  return (
    <div style={{ textAlign: 'right' }}>
      <button className="btn btn-danger btn-sm" data-armed={armed} disabled={busy} onClick={click}>
        {busy ? 'Resetting…' : armed ? 'Click again to clear all reports' : 'Reset demo'}
      </button>
      {msg && <div className="muted small" style={{ marginTop: 4 }}>{msg}</div>}
    </div>
  )
}
