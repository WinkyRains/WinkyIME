/**
 * 壳（WebView2）桥接。
 * 在浏览器里预览时 inShell 为 false，界面保持原型外观（带切换条与灰底舞台）；
 * 在 WinkyIME.exe 里 inShell 为 true，界面铺满窗口并启用自绘窗口控制，
 * 同时可以通过 call() 请求宿主（安装检测、重装、写配置、部署）。
 */

interface WebViewBridge {
  postMessage(message: string): void
  addEventListener?(type: 'message', handler: (e: MessageEvent) => void): void
  removeEventListener?(type: 'message', handler: (e: MessageEvent) => void): void
}

interface WebViewHost {
  chrome?: { webview?: WebViewBridge }
}

export interface HostEvent {
  type: string
  [key: string]: unknown
}

export const inShell: boolean = (() => {
  if (typeof window === 'undefined') return false
  const host = window as unknown as WebViewHost
  return !!(host.chrome && host.chrome.webview)
})()

function bridge(): WebViewBridge | null {
  const host = window as unknown as WebViewHost
  return host.chrome?.webview ?? null
}

export function postToShell(message: string): void {
  if (!inShell) return
  bridge()?.postMessage(message)
}

type Pending = { resolve: (v: unknown) => void; reject: (e: Error) => void }

const pending = new Map<string, Pending>()
const listeners = new Set<(ev: HostEvent) => void>()
let seq = 0
let bound = false

function bind() {
  if (bound || !inShell) return
  bound = true
  const b = bridge()
  if (!b || !b.addEventListener) return
  b.addEventListener('message', (event: MessageEvent) => {
    const msg = event.data
    if (!msg || typeof msg !== 'object') return
    const ev = msg as HostEvent
    if (ev.type === 'reply') {
      const id = String(ev.id ?? '')
      const p = pending.get(id)
      if (!p) return
      pending.delete(id)
      if (ev.ok) p.resolve(ev.data)
      else p.reject(new Error(String(ev.error ?? '操作失败')))
      return
    }
    listeners.forEach((fn) => fn(ev))
  })
}

/** 调用宿主命令，await 拿回结果；浏览器原型里直接 reject。 */
export function call<T = unknown>(cmd: string, args: Record<string, unknown> = {}): Promise<T> {
  if (!inShell) return Promise.reject(new Error('仅客户端内可用'))
  bind()
  const b = bridge()
  if (!b) return Promise.reject(new Error('宿主不可用'))
  const id = String(++seq)
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve: resolve as (v: unknown) => void, reject })
    b.postMessage(JSON.stringify({ ...args, cmd, id }))
  })
}

/** 订阅宿主主动推送的事件（progress / deploy）。返回取消函数。 */
export function onHostEvent(fn: (ev: HostEvent) => void): () => void {
  bind()
  listeners.add(fn)
  return () => {
    listeners.delete(fn)
  }
}
