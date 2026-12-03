import * as signalR from '@microsoft/signalr'

export interface AiUsageChanged {
  eventId: string
  attemptId: string
  committedAt: string
}

let connection: signalR.HubConnection | null = null
let starting: Promise<void> | null = null
let retryTimer: ReturnType<typeof setTimeout> | null = null
let stopped = false
const reconnectListeners = new Set<() => void>()
const stateListeners = new Set<(state: signalR.HubConnectionState) => void>()
const emitState = () => stateListeners.forEach(callback => callback(connection?.state ?? signalR.HubConnectionState.Disconnected))

export function getConnection(): signalR.HubConnection {
  if (connection) return connection

  connection = new signalR.HubConnectionBuilder()
    .withUrl('/hubs/chat', {
      transport: signalR.HttpTransportType.WebSockets,
      skipNegotiation: true,
      accessTokenFactory: () => localStorage.getItem('pharmachat_token') || '',
    })
    .withAutomaticReconnect({
      nextRetryDelayInMilliseconds: (retryContext) => {
        const delays = [1000, 2000, 4000, 8000, 15000, 30000]
        return delays[Math.min(retryContext.previousRetryCount, delays.length - 1)]
      },
    })
    .configureLogging(signalR.LogLevel.Warning)
    .build()

  connection.onreconnecting(emitState)
  connection.onclose(emitState)
  connection.onreconnected(() => { emitState(); reconnectListeners.forEach(callback => callback()) })

  return connection
}

export async function startConnection(): Promise<void> {
  stopped = false
  const conn = getConnection()
  if (starting) return starting
  if (conn.state !== signalR.HubConnectionState.Disconnected) return

  starting = conn.start()
  emitState()
  try {
    await starting
    emitState()
    reconnectListeners.forEach(callback => callback())
  } catch (err) {
    emitState()
    console.warn('SignalR connection failed', err)
    if (!stopped && !retryTimer) retryTimer = setTimeout(() => {
      retryTimer = null
      if (!stopped) void startConnection()
    }, 2000)
  } finally {
    starting = null
  }
}

export async function stopConnection(): Promise<void> {
  stopped = true
  if (retryTimer) clearTimeout(retryTimer)
  retryTimer = null
  if (connection) {
    await connection.stop()
    connection = null
  }
}

export function onEvent<T>(event: string, callback: (data: T) => void): () => void {
  const conn = getConnection()
  conn.on(event, callback)
  return () => conn.off(event, callback)
}

export function onReconnected(callback: () => void): () => void {
  reconnectListeners.add(callback)
  return () => { reconnectListeners.delete(callback) }
}

export function onConnectionStateChange(callback: (state: signalR.HubConnectionState) => void): () => void {
  stateListeners.add(callback)
  callback(connection?.state ?? signalR.HubConnectionState.Disconnected)
  return () => { stateListeners.delete(callback) }
}

export async function invoke(method: string, ...args: unknown[]): Promise<void> {
  const conn = getConnection()
  await conn.invoke(method, ...args)
}
