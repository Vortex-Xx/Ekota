import { useEffect, useState } from 'react'
import Dashboard from './pages/Dashboard'
import DbView from './pages/DbView'
import Phone from './pages/Phone'

const routes: Record<string, () => React.JSX.Element> = {
  '#/dashboard': Dashboard,
  '#/phone': Phone,
  '#/db': DbView,
}

export default function App() {
  const [hash, setHash] = useState(window.location.hash || '#/dashboard')
  useEffect(() => {
    const onHash = () => setHash(window.location.hash || '#/dashboard')
    window.addEventListener('hashchange', onHash)
    return () => window.removeEventListener('hashchange', onHash)
  }, [])
  const Page = routes[hash] ?? Dashboard
  return (
    <main>
      <nav>
        <a href="#/dashboard">Dashboard</a> · <a href="#/phone">Phone</a> · <a href="#/db">Database</a>
      </nav>
      <Page />
    </main>
  )
}
