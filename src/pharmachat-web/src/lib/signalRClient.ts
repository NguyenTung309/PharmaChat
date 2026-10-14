import * as signalR from '@microsoft/signalr'

let connection: signalR.HubConnection | null = null

export function getConnection(): signalR.HubConnection {
  if (connection) return connection

  connection = new signalR.HubConnectionBuilder()
    .withUrl('/hubs/chat', {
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

  return connection
}

export async function startConnection(): Promise<void> {
  const conn = getConnection()
  if (conn.state === signalR.HubConnectionState.Connected) return

  try {
    await conn.start()
  } catch (err) {
    console.warn('SignalR connection failed, will retry...', err)
  }
}

export async function stopConnection(): Promise<void> {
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

export async function invoke(method: string, ...args: unknown[]): Promise<void> {
  const conn = getConnection()
  await conn.invoke(method, ...args)
}
