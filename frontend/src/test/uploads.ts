import { vi } from 'vitest'

/** One upload as the page sent it: the form's text fields, and the chosen file's name. */
export interface SentUpload {
  fields: Record<string, string>
  fileName: string | null
}

/**
 * Records every multipart upload at the moment the page calls XMLHttpRequest.send(form), without touching the
 * request body afterwards. The spy calls through: the real request still goes out and MSW still answers it
 * (which also proves the address: an unhandled request fails the test). Call the returned function to read
 * what was sent so far.
 *
 * Why not read the body in an MSW handler (request.formData())? jsdom sends XHR through Node's http module.
 * MSW intercepts it at the socket and hands the handler a request as soon as the headers are parsed; the body
 * arrives as a stream that only ends once Node has written the whole request into the socket. A handler that
 * waits for that body before answering can wait forever, depending on how the Node version buffers writes on a
 * socket that is not "connected" yet. Node 22 delivered it, Node 24 did not: the tests timed out on CI only.
 * The spy is restored after each test (vite.config: restoreMocks).
 */
export function recordUploads(): () => SentUpload[] {
  const send = vi.spyOn(XMLHttpRequest.prototype, 'send')
  return () => send.mock.calls.flatMap(([body]) => {
    if (!(body instanceof FormData)) return []
    const fields: Record<string, string> = {}
    let fileName: string | null = null
    body.forEach((value, key) => {
      if (typeof value === 'string') fields[key] = value
      else fileName = value.name
    })
    return [{ fields, fileName }]
  })
}
