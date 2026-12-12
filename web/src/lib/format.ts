import { IssueLabels, ScopeLabels, type CaseView } from './contracts'

export const issueLabel = (code: number) => IssueLabels[code] ?? `Issue ${code}`
export const scopeLabel = (code: number) => ScopeLabels[code] ?? `Scope ${code}`

/** "Factory 4821, Pay/OT, My line, 5 reports": the wording of acceptance step 6. */
export const caseSummary = (c: CaseView) =>
  `Factory ${c.factoryCode}, ${issueLabel(c.issue)}, ${scopeLabel(c.scope)}, ${c.reportCount} report${c.reportCount === 1 ? '' : 's'}`

/** "2026-12" -> "December 2026". */
export function periodLabel(period: string) {
  const m = /^(\d{4})-(\d{2})$/.exec(period)
  if (!m) return period
  return new Date(Number(m[1]), Number(m[2]) - 1, 1).toLocaleDateString('en-GB', { month: 'long', year: 'numeric' })
}

/** A bucket tag is a hex HMAC: show its first 8 characters as "3F9A C21E". */
export const shortTag = (tag: string) => {
  const t = tag.slice(0, 8).toUpperCase()
  return `${t.slice(0, 4)} ${t.slice(4)}`
}

export const timeLabel = (iso: string) =>
  new Date(iso).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', second: '2-digit' })

export const dateTimeLabel = (iso: string) =>
  new Date(iso).toLocaleString('en-GB', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' })

