// Typed calls to the Ekota API (docs/API.md). The frozen DTOs live in ./contracts; the two shapes below are
// page-only views that are not part of the frozen contract.
import type { BucketView, CaseView, OutboundView } from './contracts'

export interface Factory { code: string; name: string; district: string }

/** One row of GET /api/db/sealed. Byte fields are hex; x and y are cut short by the API on purpose. */
export interface SealedRow {
  id: number; tag: string; x: string; y: string; wrappedDk: string; nonce: string; ciphertext: string
  createdDay: string; channel: string; opened: boolean
}

/** GET /api/reminders: the monthly reminder (Applink Subscription). Counts only; no subscriber is listed. */
export interface RemindersView {
  enabled: boolean
  simulatorSubscribers: number
  lastRun: { month: string; baseSize: number | null; simulatorRecipients: number; outcome: string } | null
}

export type UssdOp = 'mo-init' | 'mo-cont'
export interface SimReply { messages: OutboundView[] }
export interface UssdReply extends SimReply { sessionId: string }

export class ApiError extends Error {
  readonly status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

async function request<T>(method: 'GET' | 'POST', path: string, body?: unknown): Promise<T> {
  let res: Response
  try {
    res = await fetch(path, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError(0, 'Cannot reach the Ekota API. Is it running on :5080?')
  }
  if (!res.ok) {
    let detail = `${res.status} ${res.statusText}`.trim()
    try {
      const err = (await res.json()) as { error?: string }
      if (err?.error) detail = err.error
    } catch { /* not JSON */ }
    throw new ApiError(res.status, detail)
  }
  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}

export const api = {
  buckets: () => request<BucketView[]>('GET', '/api/buckets'),
  cases: () => request<CaseView[]>('GET', '/api/cases'),
  caseById: (id: string) => request<CaseView>('GET', `/api/cases/${encodeURIComponent(id)}`),
  factories: () => request<Factory[]>('GET', '/api/factories'),
  sealedRows: () => request<SealedRow[]>('GET', '/api/db/sealed'),
  outbox: () => request<OutboundView[]>('GET', '/api/outbox'),
  simSms: (from: string, text: string) => request<SimReply>('POST', '/api/sim/sms', { from, text }),
  simUssd: (phone: string, sessionId: string, input: string, op: UssdOp) =>
    request<UssdReply>('POST', '/api/sim/ussd', { phone, sessionId, input, op }),
  resetDemo: () => request<void>('POST', '/api/demo/reset'),
  reminders: () => request<RemindersView>('GET', '/api/reminders'),
  /** This month's reminder to the simulator phones that joined; never the Applink broadcast. */
  sendReminder: () => request<{ sent: number }>('POST', '/api/demo/reminder'),
}

/** "sim-01" -> "tel:sim-01", the address the API uses in OutboundView.to. */
export const telOf = (phone: string) => `tel:${phone.trim().toLowerCase().replace(/^tel:/, '')}`
