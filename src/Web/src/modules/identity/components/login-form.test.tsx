import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { getLoginMockHandler } from '@/api/generated/identity/identity.msw'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { makeSession } from '@/test/session'
import { LoginForm } from './login-form'

const loginUrl = '*/api/v1/identity/session'

function renderForm() {
  const onSignedIn = vi.fn()
  renderWithProviders(<LoginForm onSignedIn={onSignedIn} />)
  return { onSignedIn, user: userEvent.setup() }
}

async function fill(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText('Correo'), 'ana@acme.test')
  await user.type(screen.getByLabelText('Contraseña'), 'Contrasena-Segura-123')
  await user.click(screen.getByRole('button', { name: 'Iniciar sesión' }))
}

describe('LoginForm', () => {
  it('inicia sesión y entrega la sesión nueva', async () => {
    const session = makeSession()
    server.use(getLoginMockHandler(session))
    const { onSignedIn, user } = renderForm()

    await fill(user)

    await vi.waitFor(() => expect(onSignedIn).toHaveBeenCalledWith(session))
  })

  it('muestra el error de credenciales del backend', async () => {
    server.use(
      http.post(loginUrl, () =>
        HttpResponse.json(
          {
            status: 401,
            title: 'No autorizado',
            detail: 'El correo o la contraseña no son correctos.',
          },
          { status: 401 },
        ),
      ),
    )
    const { onSignedIn, user } = renderForm()

    await fill(user)

    expect(
      await screen.findByText('El correo o la contraseña no son correctos.'),
    ).toBeInTheDocument()
    expect(onSignedIn).not.toHaveBeenCalled()
  })

  it('avisa cuando se supera el límite de intentos', async () => {
    server.use(
      http.post(loginUrl, () =>
        HttpResponse.json({ status: 429 }, { status: 429 }),
      ),
    )
    const { user } = renderForm()

    await fill(user)

    expect(await screen.findByText(/demasiados intentos/)).toBeInTheDocument()
  })

  it('valida el correo antes de enviar', async () => {
    const { onSignedIn, user } = renderForm()

    await user.type(screen.getByLabelText('Correo'), 'no-es-correo')
    await user.tab()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'El correo no es válido.',
    )
    expect(onSignedIn).not.toHaveBeenCalled()
  })
})
