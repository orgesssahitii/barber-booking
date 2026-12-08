import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect, useRef, useState } from 'react'
import type { CalendarChangedEvent } from '../api/staffTypes'

// Live calendar updates over SignalR (/hubs/calendar).
//
// How the login gets there: the hub is on the same site as the page, so the browser sends the login
// cookie with SignalR's first request (negotiate) and with the WebSocket handshake, like with any other
// request. No token in the URL, nothing stored in JavaScript. The server puts the connection in a group
// for the user's shop (from the cookie's shop_id claim) and only sends that shop's events to it.
//
// The event is small on purpose ("something changed for these staff on these dates"): the dashboard then
// reloads what it shows through the normal API, which applies the normal permission checks. A missed event
// is therefore harmless: after a reconnect we simply reload everything.

export type HubStatus = 'connecting' | 'live' | 'reconnecting' | 'offline'

/** The part of a SignalR HubConnection we use; tests pass a fake. */
export interface HubConnectionLike {
  on(method: 'calendarChanged', handler: (event: CalendarChangedEvent) => void): void
  onreconnecting(callback: () => void): void
  onreconnected(callback: () => void): void
  onclose(callback: () => void): void
  start(): Promise<void>
  stop(): Promise<void>
}

export type HubFactory = (url: string) => HubConnectionLike

/** Waits between reconnect attempts: quickly at first, then every 30 s, and never gives up. */
const retryDelays = [0, 2_000, 5_000, 10_000, 30_000]

export function retryDelay(attempt: number): number {
  return retryDelays[Math.min(attempt, retryDelays.length - 1)] ?? 30_000
}

export const createSignalRHub: HubFactory = (url) =>
  new HubConnectionBuilder()
    .withUrl(url) // WebSockets first, falling back to other transports; cookies go along (same origin)
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (context) => retryDelay(context.previousRetryCount) })
    .configureLogging(LogLevel.Warning)
    .build()

interface Handlers {
  onEvent: (event: CalendarChangedEvent) => void
  /** After a reconnect: events may have been missed, reload everything. */
  onResync: () => void
}

/**
 * Keeps one connection open while the dashboard is shown. Automatic reconnect covers a dropped connection;
 * the first start is retried here (SignalR's automatic reconnect only starts after a first success), and
 * the browser's "online" event triggers an immediate attempt.
 */
export function useCalendarHub(factory: HubFactory, url: string, handlers: Handlers): HubStatus {
  const [status, setStatus] = useState<HubStatus>('connecting')
  // The latest handlers, without reconnecting whenever the component re-renders.
  const handlersRef = useRef(handlers)
  useEffect(() => { handlersRef.current = handlers })

  useEffect(() => {
    // Flags in one object: they change in callbacks, which TypeScript's narrowing cannot see.
    const flags = { stopped: false, started: false }
    const isStopped = () => flags.stopped // read after an await: the effect may have been cleaned up meanwhile
    let timer: ReturnType<typeof setTimeout> | undefined
    let attempt = 0
    const connection = factory(url)

    connection.on('calendarChanged', (event) => { handlersRef.current.onEvent(event) })
    connection.onreconnecting(() => { setStatus('reconnecting') })
    connection.onreconnected(() => {
      setStatus('live')
      handlersRef.current.onResync()
    })
    connection.onclose(() => {
      if (flags.stopped) return
      // Automatic reconnect never gives up, so this is rare (e.g. the server closed it for an expired
      // login). Start over; a real expiry is caught by the next API call, which goes to the login page.
      flags.started = false
      setStatus('offline')
      schedule()
    })

    function schedule() {
      clearTimeout(timer)
      timer = setTimeout(() => { void start() }, retryDelay(attempt++))
    }

    async function start() {
      if (flags.stopped || flags.started) return
      try {
        await connection.start()
        if (isStopped()) return
        flags.started = true
        if (attempt > 0) handlersRef.current.onResync()
        attempt = 0
        setStatus('live')
      } catch {
        if (isStopped()) return
        setStatus('offline')
        schedule()
      }
    }

    const retryNow = () => {
      if (flags.started) return
      attempt = 0
      schedule()
    }
    window.addEventListener('online', retryNow)
    void start()

    return () => {
      flags.stopped = true
      clearTimeout(timer)
      window.removeEventListener('online', retryNow)
      void connection.stop().catch(() => undefined)
    }
  }, [factory, url])

  return status
}
