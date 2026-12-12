// One shared SignalR connection to /hubs/live for the whole app, plus React hooks to listen on it.
import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr'
import { useEffect, useRef, useSyncExternalStore } from 'react'
import { LiveEvents } from './contracts'

export type LiveStatus = 'connecting' | 'live' | 'reconnecting' | 'offline'
type LiveEventName = (typeof LiveEvents)[Exclude<keyof typeof LiveEvents, 'hubPath'>]

let connection: HubConnection | null = null
let status: LiveStatus = 'connecting'
const statusListeners = new Set<() => void>()

function setStatus(next: LiveStatus) {
  status = next
  statusListeners.forEach((l) => l())
}

function start(conn: HubConnection) {
  if (conn.state !== HubConnectionState.Disconnected) return
  setStatus('connecting')
  conn.start().then(
    () => setStatus('live'),
    () => {
      setStatus('offline')
      setTimeout(() => start(conn), 3000) // automatic reconnect does not cover a failed first start
    },
  )
}

function getConnection(): HubConnection {
  if (connection) return connection
  const conn = new HubConnectionBuilder()
    .withUrl(LiveEvents.hubPath)
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (ctx) => (ctx.previousRetryCount < 3 ? 1000 : 3000) })
    .configureLogging(LogLevel.Warning)
    .build()
  // A page listens only to the events it needs; no-op handlers keep SignalR from warning about the rest.
  for (const name of [LiveEvents.bucketUpdated, LiveEvents.caseOpened, LiveEvents.outbound]) conn.on(name, () => {})
  conn.onreconnecting(() => setStatus('reconnecting'))
  conn.onreconnected(() => setStatus('live'))
  conn.onclose(() => {
    setStatus('offline')
    setTimeout(() => start(conn), 3000)
  })
  connection = conn
  start(conn)
  return conn
}

/** Calls <paramref>handler</paramref> for every hub event of that name while the component is mounted. */
export function useLiveEvent<T>(event: LiveEventName, handler: (payload: T) => void) {
  const ref = useRef(handler)
  useEffect(() => {
    ref.current = handler
  })
  useEffect(() => {
    const conn = getConnection()
    const listener = (payload: T) => ref.current(payload)
    conn.on(event, listener)
    return () => conn.off(event, listener)
  }, [event])
}

export function useLiveStatus(): LiveStatus {
  return useSyncExternalStore(
    (onChange) => {
      getConnection()
      statusListeners.add(onChange)
      return () => statusListeners.delete(onChange)
    },
    () => status,
  )
}

/** Runs <paramref>load</paramref> on mount and again every time the hub (re)connects, so nothing is missed. */
export function useResync(load: () => void) {
  const live = useLiveStatus()
  const ref = useRef(load)
  useEffect(() => {
    ref.current = load
  })
  useEffect(() => {
    if (live === 'live' || live === 'connecting') ref.current()
  }, [live])
}
