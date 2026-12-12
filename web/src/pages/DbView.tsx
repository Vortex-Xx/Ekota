import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { CheckIcon, WarnIcon } from '../components/Icons'
import { api, type SealedRow } from '../lib/api'
import { LiveEvents } from '../lib/contracts'
import { RESET_EVENT } from '../lib/reset'
import { useLiveEvent, useResync } from '../lib/live'

// The "even we can't read it" view: GET /api/db/sealed, exactly as stored (byte fields as hex).
// Search for words, not bare factory codes: the hex columns hold only 0-9 and A-F, so "Pay" or "line" can
// never match by chance, while a 4-digit code turns up in about 1 row in 100 at random (plan, step 3).

const SUGGESTIONS = ['Pay', 'line', 'sim-01', 'Harassment', 'Safety']

const COLUMNS: { key: keyof SealedRow; label: string; cipher?: boolean }[] = [
  { key: 'id', label: 'id' },
  { key: 'tag', label: 'tag (HMAC of bucket)', cipher: true },
  { key: 'x', label: 'share x' },
  { key: 'y', label: 'share y' },
  { key: 'wrappedDk', label: 'wrapped key', cipher: true },
  { key: 'nonce', label: 'nonce', cipher: true },
  { key: 'ciphertext', label: 'ciphertext', cipher: true },
  { key: 'createdDay', label: 'day' },
  { key: 'channel', label: 'channel' },
  { key: 'opened', label: 'opened' },
]

const cell = (r: SealedRow, key: keyof SealedRow) => String(r[key])

export default function DbView() {
  const [rows, setRows] = useState<SealedRow[]>([])
  const [query, setQuery] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [newIds, setNewIds] = useState<Set<number>>(new Set())
  const knownIds = useRef<Set<number> | null>(null)
  const reloadTimer = useRef<ReturnType<typeof setTimeout> | null>(null)

  const load = useCallback(() => {
    api.sealedRows().then(
      (list) => {
        const known = knownIds.current
        setNewIds(known ? new Set(list.filter((r) => !known.has(r.id)).map((r) => r.id)) : new Set())
        knownIds.current = new Set(list.map((r) => r.id))
        setRows(list)
        setError(null)
      },
      (e: unknown) => setError(e instanceof Error ? e.message : String(e)),
    )
  }, [])

  useResync(load)
  // A report changes a bucket's count: refetch shortly after, once per burst.
  useLiveEvent(LiveEvents.bucketUpdated, () => {
    if (reloadTimer.current) clearTimeout(reloadTimer.current)
    reloadTimer.current = setTimeout(load, 250)
  })
  useEffect(() => {
    const onReset = () => {
      knownIds.current = null
      load()
    }
    window.addEventListener(RESET_EVENT, onReset)
    return () => {
      window.removeEventListener(RESET_EVENT, onReset)
      if (reloadTimer.current) clearTimeout(reloadTimer.current)
    }
  }, [load])

  // Search highlights instead of filtering: the ciphertext stays on screen next to the "not found" verdict.
  const q = query.trim().toLowerCase()
  const hits = useMemo(
    () => new Set(q ? rows.filter((r) => COLUMNS.some((c) => cell(r, c.key).toLowerCase().includes(q))).map((r) => r.id) : []),
    [rows, q],
  )

  return (
    <section>
      <div className="page-head">
        <div>
          <h1>What the database holds</h1>
          <p>
            Every report, exactly as stored: a bucket tag, one Shamir share and an AES-GCM ciphertext. No factory, no
            issue, no phone number. Search it.
          </p>
        </div>
      </div>

      {error && <div className="alert">{error}</div>}

      <div className="db-tools">
        <input
          className="input db-search"
          placeholder='Search the sealed rows, e.g. "Pay", "line" or "sim-01"'
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          aria-label="Search sealed rows"
        />
        {SUGGESTIONS.map((s) => (
          <button key={s} className="btn btn-sm" onClick={() => setQuery(s)}>
            {s}
          </button>
        ))}
        {query && (
          <button className="btn btn-sm" onClick={() => setQuery('')}>
            Clear
          </button>
        )}
      </div>

      {q &&
        (hits.size === 0 ? (
          <div className="verdict verdict-clean" role="status">
            <CheckIcon />
            No sealed row contains “{query.trim()}”. Searched {rows.length} row{rows.length === 1 ? '' : 's'}, every column.
          </div>
        ) : (
          <div className="verdict verdict-hit" role="status">
            <WarnIcon />
            {hits.size} of {rows.length} rows contain “{query.trim()}”
            {/^[0-9a-f]+$/i.test(query.trim()) && ' (hex digits occur at random in ciphertext; search for words)'}
          </div>
        ))}

      <div className="card table-wrap">
        {rows.length === 0 ? (
          <div className="empty">No sealed reports yet.</div>
        ) : (
          <table className="db">
            <thead>
              <tr>
                {COLUMNS.map((c) => (
                  <th key={c.key}>{c.label}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr
                  key={r.id}
                  className={[newIds.has(r.id) ? 'row-new' : '', hits.has(r.id) ? 'row-hit' : ''].join(' ').trim() || undefined}
                >
                  {COLUMNS.map((c) => (
                    <td key={c.key} className={c.cipher ? 'cipher' : undefined} title={c.cipher ? cell(r, c.key) : undefined}>
                      <Highlight text={cell(r, c.key)} q={q} />
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
      <p className="muted small">
        Shares x and y are cut to 12 digits in this view: once a bucket opens, its k full shares would rebuild the bucket
        secret. The <code>Factories</code> table lists factory codes in plain text by design, so this view shows only the
        sealed rows.
      </p>
    </section>
  )
}

function Highlight({ text, q }: { text: string; q: string }) {
  if (!q) return <>{text}</>
  const i = text.toLowerCase().indexOf(q)
  if (i < 0) return <>{text}</>
  return (
    <>
      {text.slice(0, i)}
      <mark>{text.slice(i, i + q.length)}</mark>
      {text.slice(i + q.length)}
    </>
  )
}
