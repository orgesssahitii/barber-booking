import { describe, expect, it, vi } from 'vitest'
import { ApiError, NetworkError, createApiClient, toQueryString } from './client'

function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

describe('api client', () => {
  it('returns the parsed body and builds the URL from base + path + query', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(200, { name: 'Olluri Hair' }))
    const api = createApiClient('/api/public', fetchMock)

    const result = await api.get<{ name: string }>('/olluri-hair/slots', { serviceId: 1, staffId: null })

    expect(result).toEqual({ name: 'Olluri Hair' })
    expect(fetchMock).toHaveBeenCalledWith('/api/public/olluri-hair/slots?serviceId=1', expect.objectContaining({ method: 'GET' }))
  })

  it('throws ApiError with the problem details on an error status', async () => {
    const problem = { status: 409, code: 'booking.slot_taken', errors: { startLocal: ['Taken'] } }
    const api = createApiClient('', vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(409, problem)))

    const error = await api.post('/x', {}).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).status).toBe(409)
    expect((error as ApiError).code).toBe('booking.slot_taken')
    expect((error as ApiError).fieldErrors).toEqual({ startLocal: ['Taken'] })
  })

  it('throws NetworkError when the server cannot be reached', async () => {
    const api = createApiClient('', vi.fn<typeof fetch>().mockRejectedValue(new TypeError('Failed to fetch')))

    await expect(api.get('/x')).rejects.toBeInstanceOf(NetworkError)
  })

  it('leaves out null and undefined query values', () => {
    expect(toQueryString({ a: 1, b: null, c: undefined, d: 'x y' })).toBe('?a=1&d=x+y')
    expect(toQueryString({})).toBe('')
  })
})
