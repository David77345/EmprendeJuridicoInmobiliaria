let csrfToken = ''

export function setCsrfToken(value: string) { csrfToken = value }

export class ApiError extends Error {
  constructor(message: string, public status: number, public details?: unknown) { super(message) }
}

export function errorMessage(data: unknown, status: number): string {
  if (typeof data !== 'object' || data === null) return `Error HTTP ${status}`
  const problem = data as Record<string, unknown>
  if (typeof problem.message === 'string') return problem.message
  if (problem.errors && typeof problem.errors === 'object') {
    const messages = Object.values(problem.errors).flatMap(value =>
      Array.isArray(value) ? value.filter((message): message is string => typeof message === 'string') : [])
    if (messages.length) return messages.join(' ')
  }
  if (typeof problem.detail === 'string') return problem.detail
  if (typeof problem.title === 'string') return problem.title
  return `Error HTTP ${status}`
}

export async function api<T>(path: string, options: RequestInit = {}): Promise<T> {
  const headers = new Headers(options.headers)
  const isForm = options.body instanceof FormData
  if (options.body && !isForm && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  // Another tab or /me request can renew the cookie. Read its latest value for each write.
  const cookieToken = typeof document === 'undefined' ? '' : document.cookie.split('; ')
    .find(cookie => cookie.startsWith('XSRF-TOKEN='))?.slice('XSRF-TOKEN='.length)
  const token = cookieToken || csrfToken
  if (options.method && !['GET', 'HEAD', 'OPTIONS'].includes(options.method.toUpperCase()) && token)
    headers.set('X-CSRF-TOKEN', token)
  const response = await fetch(path, { ...options, headers, credentials: 'same-origin' })
  if (response.status === 204) return undefined as T
  const contentType = response.headers.get('content-type') || ''
  const data: unknown = contentType.includes('json') ? await response.json() : await response.text()
  if (!response.ok) {
    if (response.status === 401 && path !== '/api/auth/login' && typeof window !== 'undefined')
      window.dispatchEvent(new Event('api:unauthorized'))
    throw new ApiError(errorMessage(data, response.status), response.status, data)
  }
  return data as T
}

export const money = (value: number | undefined) => new Intl.NumberFormat('es-CO', {
  style: 'currency', currency: 'COP', minimumFractionDigits: 2, maximumFractionDigits: 2
}).format(value || 0)
export const date = (value: string | undefined) => value ? new Intl.DateTimeFormat('es-CO', { dateStyle: 'medium' }).format(new Date(value + 'T00:00:00')) : '—'
export const dateTime = (value: string | undefined) => value ? new Intl.DateTimeFormat('es-CO', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value)) : '—'
