// Mirrors src/Ekota.Core/Contracts/Contracts.cs (FROZEN). Change only by team agreement.

export const IssueLabels: Record<number, string> = { 1: 'Pay/OT', 2: 'Harassment', 3: 'Safety', 4: 'Leave/other' }
export const ScopeLabels: Record<number, string> = { 1: 'My line', 2: 'My floor', 3: 'Whole factory' }

export type BucketState = 'Sealed' | 'Open'
export interface BucketView { tag: string; count: number; threshold: number; state: BucketState }

export interface CaseView {
  id: string; tag: string; factoryCode: string; issue: number; scope: number
  period: string; reportCount: number; openedAt: string; status: string
}

export interface OutboundView {
  id: string; to: string; message: string
  transport: 'Applink' | 'Simulator'; kind: 'sms' | 'ussd'; final: boolean; createdAt: string
}

export const LiveEvents = {
  hubPath: '/hubs/live',
  bucketUpdated: 'bucketUpdated',
  caseOpened: 'caseOpened',
  outbound: 'outbound',
} as const
