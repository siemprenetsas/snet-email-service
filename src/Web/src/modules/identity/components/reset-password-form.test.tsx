import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { getResetPasswordMockHandler } from '@/api/generated/identity/identity.msw'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { ResetPasswordForm } from './reset-password-form'

function renderForm() {
  const onReset = vi.fn()
  renderWithProviders(
    <ResetPasswordForm userId="u1" token="t1" onReset={onReset} />,
  )
  return { onReset, user: userEvent.setup() }
}

describe('ResetPasswordForm', () => {
  it('cambia la contraseña con el token del enlace', async () => {
    let body: unknown
    server.use(
      http.post('*/api/v1/identity/password/reset', async ({ request }) => {
        body = await request.json()
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const { onReset, user } = renderForm()

    await user.type(
      screen.getByLabelText('Nueva contraseña'),
      'Contrasena-Nueva-123',
    )
    await user.type(
      screen.getByLabelText('Confirma la contraseña'),
      'Contrasena-Nueva-123',
    )
    await user.click(screen.getByRole('button', { name: 'Cambiar contraseña' }))

    await vi.waitFor(() => expect(onReset).toHaveBeenCalled())
    expect(body).toEqual({
      userId: 'u1',
      token: 't1',
      newPassword: 'Contrasena-Nueva-123',
    })
  })

  it('exige que las contraseñas coincidan', async () => {
    server.use(getResetPasswordMockHandler())
    const { onReset, user } = renderForm()

    await user.type(
      screen.getByLabelText('Nueva contraseña'),
      'Contrasena-Nueva-123',
    )
    await user.type(
      screen.getByLabelText('Confirma la contraseña'),
      'Otra-Contrasena-123',
    )
    await user.click(screen.getByRole('button', { name: 'Cambiar contraseña' }))

    expect(
      await screen.findByText('Las contraseñas no coinciden.'),
    ).toBeInTheDocument()
    expect(onReset).not.toHaveBeenCalled()
  })

  it('muestra el error del enlace vencido', async () => {
    server.use(
      http.post('*/api/v1/identity/password/reset', () =>
        HttpResponse.json(
          {
            status: 400,
            detail:
              'El enlace para restablecer la contraseña no es válido o venció.',
          },
          { status: 400 },
        ),
      ),
    )
    const { onReset, user } = renderForm()

    await user.type(
      screen.getByLabelText('Nueva contraseña'),
      'Contrasena-Nueva-123',
    )
    await user.type(
      screen.getByLabelText('Confirma la contraseña'),
      'Contrasena-Nueva-123',
    )
    await user.click(screen.getByRole('button', { name: 'Cambiar contraseña' }))

    expect(await screen.findByText(/no es válido o venció/)).toBeInTheDocument()
    expect(onReset).not.toHaveBeenCalled()
  })
})
