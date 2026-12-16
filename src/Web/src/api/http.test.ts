import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { server } from '@/test/server'
import { ApiError, customFetch, toFieldErrors } from './http'

describe('customFetch', () => {
  it('lanza ApiError con los datos del ProblemDetails', async () => {
    server.use(
      http.get('*/api/v1/items', () =>
        HttpResponse.json(
          { status: 409, title: 'Conflicto', detail: 'Ya existe' },
          { status: 409 },
        ),
      ),
    )

    const error = await customFetch('http://localhost/api/v1/items').catch(
      (e: unknown) => e,
    )

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({
      status: 409,
      title: 'Conflicto',
      detail: 'Ya existe',
    })
  })

  it('devuelve undefined en respuestas 204', async () => {
    server.use(
      http.delete(
        '*/api/v1/items/1',
        () => new HttpResponse(null, { status: 204 }),
      ),
    )

    await expect(
      customFetch('http://localhost/api/v1/items/1', { method: 'DELETE' }),
    ).resolves.toBeUndefined()
  })
})

describe('customFetch sin cuerpo', () => {
  it('devuelve undefined en respuestas 202 sin cuerpo', async () => {
    server.use(
      http.post(
        '*/api/v1/items',
        () => new HttpResponse(null, { status: 202 }),
      ),
    )

    await expect(
      customFetch('http://localhost/api/v1/items', { method: 'POST' }),
    ).resolves.toBeUndefined()
  })
})

describe('toFieldErrors', () => {
  it('mapea los errores del backend a campos en camelCase', () => {
    const error = new ApiError(400, {
      title: 'Validación',
      errors: { Name: ['Requerido', 'Muy corto'], DueDate: ['Fecha inválida'] },
    })

    expect(toFieldErrors(error)).toEqual({
      form: undefined,
      fields: { name: 'Requerido', dueDate: 'Fecha inválida' },
    })
  })
})
