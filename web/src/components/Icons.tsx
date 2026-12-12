// Small inline SVG icons. The padlock's shackle is its own path (class "shackle") so CSS can open it.

export function LockIcon({ className }: { className?: string }) {
  return (
    <svg className={className} viewBox="0 0 32 32" fill="none" aria-hidden="true">
      <path className="shackle" d="M10 14V10a6 6 0 0 1 12 0v4" stroke="currentColor" strokeWidth="2.6" strokeLinecap="round" />
      <rect x="6" y="14" width="20" height="14" rx="3.5" fill="currentColor" />
      <circle cx="16" cy="20" r="2" fill="var(--surface, #fff)" />
      <rect x="15" y="20" width="2" height="4" rx="1" fill="var(--surface, #fff)" />
    </svg>
  )
}

export function OpenLockIcon({ className }: { className?: string }) {
  return (
    <svg className={className} viewBox="0 0 32 32" fill="none" aria-hidden="true">
      <path d="M10 14V9.5a6 6 0 0 1 11.6-2.2" stroke="currentColor" strokeWidth="2.6" strokeLinecap="round" />
      <rect x="6" y="14" width="20" height="14" rx="3.5" fill="currentColor" />
      <circle cx="16" cy="20" r="2" fill="rgba(0,0,0,.25)" />
    </svg>
  )
}

export function CheckIcon({ className }: { className?: string }) {
  return (
    <svg className={className} viewBox="0 0 24 24" fill="none" aria-hidden="true">
      <circle cx="12" cy="12" r="10" fill="currentColor" opacity="0.15" />
      <path d="M7 12.5l3.2 3.2L17 9" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  )
}

export function WarnIcon({ className }: { className?: string }) {
  return (
    <svg className={className} viewBox="0 0 24 24" fill="none" aria-hidden="true">
      <path d="M12 3l10 18H2L12 3z" fill="currentColor" opacity="0.15" />
      <path d="M12 10v5M12 18v.01" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" />
    </svg>
  )
}

export function PhoneIcon({ className }: { className?: string }) {
  return (
    <svg className={className} viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
      <path d="M6.6 10.8a15.1 15.1 0 0 0 6.6 6.6l2.2-2.2a1 1 0 0 1 1-.25 11.4 11.4 0 0 0 3.6.57 1 1 0 0 1 1 1V20a1 1 0 0 1-1 1A17 17 0 0 1 3 4a1 1 0 0 1 1-1h3.5a1 1 0 0 1 1 1c0 1.25.2 2.46.57 3.6a1 1 0 0 1-.25 1L6.6 10.8z" />
    </svg>
  )
}

export function BrandMark({ className }: { className?: string }) {
  // Five dots closing into a ring: k reports that only together open a case.
  return (
    <svg className={className} viewBox="0 0 32 32" aria-hidden="true">
      <circle cx="16" cy="16" r="11" fill="none" stroke="var(--sealed)" strokeWidth="2.5" strokeDasharray="5 3.6" />
      <circle cx="16" cy="16" r="4.5" fill="var(--open)" />
    </svg>
  )
}
