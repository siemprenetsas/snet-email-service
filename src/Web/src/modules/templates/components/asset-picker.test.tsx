import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { AssetPicker } from './asset-picker'

const mocks = vi.hoisted(() => ({ upload: vi.fn() }))
vi.mock(import('../hooks/templates-queries'), async (original) => ({
  ...(await original()),
  useUploadAsset: () =>
    ({ mutate: mocks.upload, isPending: false }) as unknown as ReturnType<
      Awaited<ReturnType<typeof original>>['useUploadAsset']
    >,
}))

const asset = {
  id: 'img-1',
  url: 'https://media.test/templates/2026/12/abc.png',
  fileName: 'logo.png',
  contentType: 'image/png',
  size: 2048,
  createdAt: '2026-12-01T10:00:00Z',
}

describe('AssetPicker', () => {
  it('inserta una imagen de la biblioteca', async () => {
    server.use(
      http.get('*/api/v1/templates/assets', () =>
        HttpResponse.json({ items: [asset], nextCursor: null }),
      ),
    )
    const onInsert = vi.fn()
    renderWithProviders(<AssetPicker onInsert={onInsert} />)
    const user = userEvent.setup()
    await user.click(screen.getByRole('button', { name: 'Insertar imagen' }))
    expect(await screen.findByAltText('logo.png')).toHaveAttribute(
      'src',
      asset.url,
    )

    await user.click(screen.getByRole('button', { name: 'Insertar' }))
    expect(onInsert).toHaveBeenCalledWith(asset)
  })

  // Vitest no puede leer los bytes de un Blob de jsdom al enviar FormData: se verifica que el archivo elegido
  // llegue a la mutación (el contrato multipart lo cubren los tests de integración del backend).
  it('sube una imagen nueva', async () => {
    server.use(
      http.get('*/api/v1/templates/assets', () =>
        HttpResponse.json({ items: [], nextCursor: null }),
      ),
    )
    renderWithProviders(<AssetPicker onInsert={vi.fn()} />)
    const user = userEvent.setup()
    await user.click(screen.getByRole('button', { name: 'Insertar imagen' }))
    expect(
      await screen.findByText('Todavía no hay imágenes. Sube la primera.'),
    ).toBeVisible()

    const file = new File([new Uint8Array([137, 80, 78, 71])], 'logo.png', {
      type: 'image/png',
    })
    await user.upload(screen.getByLabelText('Subir imagen'), file)
    await waitFor(() =>
      expect(mocks.upload).toHaveBeenCalledWith({ data: { file } }),
    )
  })
})
