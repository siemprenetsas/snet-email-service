import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { ForgotPasswordForm } from './forgot-password-form'

const forgotUrl = '*/api/v1/identity/password/forgot'

describe('ForgotPasswordForm', () => {
  it('confirma el envío con la respuesta 202 sin cuerpo', async () => {
    server.use(
      http.post(forgotUrl, () => new HttpResponse(null, { status: 202 })),
    )
    renderWithProviders(<ForgotPasswordForm />)
    const user = userEvent.setup()

    await user.type(screen.getByLabelText('Correo'), 'ana@acme.test')
    await user.click(screen.getByRole('button', { name: 'Enviar enlace' }))

    expect(await screen.findByText('Revisa tu correo')).toBeInTheDocument()
    expect(
      screen.getByText(/Si ana@acme.test tiene una cuenta/),
    ).toBeInTheDocument()
  })

  it('avisa cuando se supera el límite de intentos', async () => {
    server.use(
      http.post(forgotUrl, () =>
        HttpResponse.json({ status: 429 }, { status: 429 }),
      ),
    )
    renderWithProviders(<ForgotPasswordForm />)
    const user = userEvent.setup()

    await user.type(screen.getByLabelText('Correo'), 'ana@acme.test')
    await user.click(screen.getByRole('button', { name: 'Enviar enlace' }))

    expect(await screen.findByText(/demasiados intentos/)).toBeInTheDocument()
  })
})
