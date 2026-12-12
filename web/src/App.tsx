import { useEffect, useState } from 'react'
import { BrandMark } from './components/Icons'
import { useLiveStatus } from './lib/live'
import Dashboard from './pages/Dashboard'
import DbView from './pages/DbView'
import Phone from './pages/Phone'

const routes = [
  { hash: '#/dashboard', label: 'Dashboard', Page: Dashboard },
  { hash: '#/phone', label: 'Phone simulator', Page: Phone },
  { hash: '#/db', label: 'Database', Page: DbView },
] as const

const statusText = { live: 'Live', connecting: 'Connecting', reconnecting: 'Reconnecting', offline: 'Offline' } as const

export default function App() {
  const [hash, setHash] = useState(window.location.hash || '#/dashboard')
  useEffect(() => {
    const onHash = () => setHash(window.location.hash || '#/dashboard')
    window.addEventListener('hashchange', onHash)
    return () => window.removeEventListener('hashchange', onHash)
  }, [])
  const live = useLiveStatus()
  const route = routes.find((r) => r.hash === hash) ?? routes[0]

  return (
    <>
      <header className="topbar">
        <div className="topbar-inner">
          <a className="brand" href="#/dashboard">
            <BrandMark className="brand-mark" />
            <span>
              Ekota <small>sealed until corroborated</small>
            </span>
          </a>
          <nav className="tabs" aria-label="Pages">
            {routes.map((r) => (
              <a key={r.hash} href={r.hash} aria-current={r.hash === route.hash ? 'page' : undefined}>
                {r.label}
              </a>
            ))}
          </nav>
          <span className="spacer" />
          <span className="live-pill" data-status={live} title="Live updates from /hubs/live">
            <span className="live-dot" />
            {statusText[live]}
          </span>
        </div>
      </header>
      <main>
        <route.Page />
      </main>
    </>
  )
}
