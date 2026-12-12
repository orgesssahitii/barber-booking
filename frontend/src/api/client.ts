// A tiny typed wrapper around fetch. Every call either returns the parsed JSON body or throws one of
// two errors, so screens only need to tell three cases apart:
//   - ApiError:     the server answered with an error status (400, 404, 409, 429, ...) + ProblemDetails
//   - NetworkError: no answer at all (offline, server down, CORS) -> show a retry button
//   - anything else is a bug.

/** RFC 9457 problem details, as the backend returns them (see Web/Api/ResultExtensions.cs). */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  /** Machine-readable error code, e.g. "booking.slot_taken". */
  code?: string
  /** Validation errors: field name (as the client sent it, camelCase) -> messages. */
  errors?: Record<string, string[]>
  /** Extra members, e.g. availableSlots on a 409. */
  [extension: string]: unknown
}

export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails

  constructor(status: number, problem: ProblemDetails) {
    super(problem.title ?? `Request failed with status ${status}`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }

  get code(): string | undefined {
    return this.problem.code
  }

  get fieldErrors(): Record<string, string[]> {
    return this.problem.errors ?? {}
  }
}

export class NetworkError extends Error {
  constructor(cause: unknown) {
    super('The server could not be reached.', { cause })
    this.name = 'NetworkError'
  }
}

export type QueryParams = Record<string, string | number | null | undefined>

export interface SendOptions {
  body?: unknown
  headers?: Record<string, string>
  signal?: AbortSignal
}

export interface UploadOptions {
  headers?: Record<string, string>
  /** 0..1 while the file is sent (XMLHttpRequest: fetch cannot report upload progress). */
  onProgress?: (fraction: number) => void
  signal?: AbortSignal
}

export interface ApiClient {
  get<T>(path: string, params?: QueryParams, signal?: AbortSignal): Promise<T>
  post<T>(path: string, body?: unknown, signal?: AbortSignal): Promise<T>
  /** Any method (PUT, PATCH, DELETE...), with extra headers: the staff API adds its antiforgery header. */
  send<T>(method: string, path: string, options?: SendOptions): Promise<T>
  /** POST a multipart form (file upload), reporting progress; same errors as the other calls. */
  upload<T>(path: string, form: FormData, options?: UploadOptions): Promise<T>
}

export function createApiClient(baseUrl: string, fetchImpl: typeof fetch = (...args) => fetch(...args)): ApiClient {
  async function send<T>(
    method: string,
    path: string,
    init: Omit<RequestInit, 'headers'> & { headers?: Record<string, string> },
  ): Promise<T> {
    let response: Response
    try {
      response = await fetchImpl(baseUrl + path, {
        method,
        ...init,
        headers: { Accept: 'application/json', ...init.headers },
      })
    } catch (error) {
      // An aborted request (TanStack Query cancels outdated ones) is not a network problem: rethrow as is.
      if (error instanceof DOMException && error.name === 'AbortError') throw error
      throw new NetworkError(error)
    }

    const body: unknown = await readBody(response)
    if (!response.ok) {
      const problem = isObject(body) ? (body as ProblemDetails) : { status: response.status }
      throw new ApiError(response.status, problem)
    }
    return body as T
  }

  function upload<T>(path: string, form: FormData, options: UploadOptions = {}): Promise<T> {
    return new Promise<T>((resolve, reject) => {
      if (options.signal?.aborted) { reject(new DOMException('Aborted', 'AbortError')); return }
      const xhr = new XMLHttpRequest()
      xhr.open('POST', baseUrl + path)
      xhr.setRequestHeader('Accept', 'application/json')
      for (const [name, value] of Object.entries(options.headers ?? {})) xhr.setRequestHeader(name, value)
      xhr.upload.onprogress = (event) => { if (event.lengthComputable) options.onProgress?.(event.loaded / event.total) }
      xhr.onload = () => {
        const body = parseJson(xhr.responseText)
        if (xhr.status >= 200 && xhr.status < 300) resolve(body as T)
        else reject(new ApiError(xhr.status, isObject(body) ? body : { status: xhr.status }))
      }
      xhr.onerror = () => { reject(new NetworkError(new Error('Upload failed'))) }
      xhr.onabort = () => { reject(new DOMException('Aborted', 'AbortError')) }
      options.signal?.addEventListener('abort', () => { xhr.abort() })
      xhr.send(form)
    })
  }

  return {
    upload,
    send: (method, path, options = {}) =>
      send(method, path, {
        headers: {
          ...(options.body === undefined ? {} : { 'Content-Type': 'application/json' }),
          ...options.headers,
        },
        ...(options.body === undefined ? {} : { body: JSON.stringify(options.body) }),
        ...(options.signal ? { signal: options.signal } : {}),
      }),
    get: (path, params, signal) => send('GET', path + toQueryString(params), signal ? { signal } : {}),
    post: (path, body, signal) =>
      send('POST', path, {
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body ?? {}),
        ...(signal ? { signal } : {}),
      }),
  }
}

/** { serviceId: 3, staffId: null } -> "?serviceId=3" (null/undefined values are left out). */
export function toQueryString(params?: QueryParams): string {
  if (!params) return ''
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value !== null && value !== undefined) search.set(key, String(value))
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}

function parseJson(text: string): unknown {
  if (!text) return null
  try {
    return JSON.parse(text) as unknown
  } catch {
    return null
  }
}

async function readBody(response: Response): Promise<unknown> {
  const text = await response.text()
  if (!text) return null
  try {
    return JSON.parse(text) as unknown
  } catch {
    return text
  }
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}
