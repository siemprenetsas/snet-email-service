import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { makeSession } from '@/test/session'
import { CreateKeyDialog } from './api-keys'

const session = makeSession({
  permissions: [
    'identity.apikeys.manage',
    'identity.integration.read',
    'templates.read',
    'templates.write',
  ],
})

it('descarta el secreto al cerrar el diálogo', async () => {
  server.use(
    http.post('*/api/v1/identity/api-keys', () =>
      HttpResponse.json(
        { id: crypto.randomUUID(), secret: 'sk_test_only' },
        { status: 201 },
      ),
    ),
  )
  renderWithProviders(<CreateKeyDialog />, { session })
  const user = userEvent.setup()
  await user.click(screen.getByText('Crear clave'))
  await user.type(screen.getByLabelText('Nombre'), 'ERP')
  await user.click(screen.getByText('Generar clave'))
  expect(await screen.findByText('sk_test_only')).toBeVisible()
  await user.click(screen.getByText('Listo'))
  await user.click(screen.getByText('Crear clave'))
  expect(screen.queryByText('sk_test_only')).not.toBeInTheDocument()
})

it('muestra la validación de la fecha del servidor', async () => {
  server.use(
    http.post('*/api/v1/identity/api-keys', () =>
      HttpResponse.json(
        { errors: { expiresAt: ['Vencimiento inválido'] } },
        { status: 400 },
      ),
    ),
  )
  renderWithProviders(<CreateKeyDialog />, { session })
  const user = userEvent.setup()
  await user.click(screen.getByText('Crear clave'))
  await user.type(screen.getByLabelText('Nombre'), 'ERP')
  await user.click(screen.getByText('Generar clave'))
  expect(await screen.findByText('Vencimiento inválido')).toBeVisible()
})

it('ofrece solo los permisos delegables de quien crea la clave', async () => {
  let sent: unknown
  server.use(
    http.post('*/api/v1/identity/api-keys', async ({ request }) => {
      sent = await request.json()
      return HttpResponse.json(
        { id: crypto.randomUUID(), secret: 'sk_test_only' },
        { status: 201 },
      )
    }),
  )
  renderWithProviders(<CreateKeyDialog />, {
    session: makeSession({
      permissions: ['identity.integration.read', 'templates.read'],
    }),
  })
  const user = userEvent.setup()
  await user.click(screen.getByText('Crear clave'))
  expect(
    screen.queryByLabelText('Crear, editar y publicar plantillas'),
  ).not.toBeInTheDocument()
  await user.type(screen.getByLabelText('Nombre'), 'ERP')
  await user.click(
    screen.getByLabelText('Consultar y previsualizar plantillas'),
  )
  await user.click(screen.getByText('Generar clave'))
  await screen.findByText('sk_test_only')
  expect(sent).toMatchObject({
    permissions: ['identity.integration.read', 'templates.read'],
  })
})
