import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { getCompleteSetupMockHandler } from '@/api/generated/identity/identity.msw'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { makeSession } from '@/test/session'
import { SetupForm } from './setup-form'

function renderForm() {
  const onCompleted = vi.fn()
  renderWithProviders(<SetupForm onCompleted={onCompleted} />)
  return { onCompleted, user: userEvent.setup() }
}

async function fill(
  user: ReturnType<typeof userEvent.setup>,
  password = 'Contrasena-Segura-123',
) {
  await user.type(
    screen.getByLabelText('Código de configuración'),
    'ABCDE-FGHJK-MNPQR-STUVW',
  )
  await user.type(screen.getByLabelText('Nombre'), 'Administradora')
  await user.type(screen.getByLabelText('Correo'), 'admin@plataforma.test')
  await user.type(screen.getByLabelText('Contraseña'), password)
  await user.click(
    screen.getByRole('button', { name: 'Crear administrador de plataforma' }),
  )
}

describe('SetupForm', () => {
  it('crea el SuperAdmin y entrega la sesión', async () => {
    const session = makeSession({
      tenant: null,
      memberships: [],
      permissions: ['platform.tenants.read'],
    })
    server.use(getCompleteSetupMockHandler(session))
    const { onCompleted, user } = renderForm()

    await fill(user)

    await vi.waitFor(() => expect(onCompleted).toHaveBeenCalledWith(session))
  })

  it('muestra el error del código inválido', async () => {
    server.use(
      http.post('*/api/v1/identity/setup', () =>
        HttpResponse.json(
          {
            status: 400,
            title: 'Solicitud inválida',
            detail: 'El código de configuración no es válido o venció.',
          },
          { status: 400 },
        ),
      ),
    )
    const { onCompleted, user } = renderForm()

    await fill(user)

    expect(
      await screen.findByText(
        'El código de configuración no es válido o venció.',
      ),
    ).toBeInTheDocument()
    expect(onCompleted).not.toHaveBeenCalled()
  })

  it('exige una contraseña de al menos 12 caracteres', async () => {
    const { onCompleted, user } = renderForm()

    await fill(user, 'corta')

    expect(
      await screen.findByText(
        'La contraseña debe tener al menos 12 caracteres.',
      ),
    ).toBeInTheDocument()
    expect(onCompleted).not.toHaveBeenCalled()
  })
})
