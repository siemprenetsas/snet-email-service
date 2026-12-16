import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import {
  getAcceptInvitationMockHandler,
  getLookupInvitationMockHandler,
} from '@/api/generated/identity/identity.msw'
import type {
  LookupInvitationResponse,
  SessionResponse,
} from '@/api/generated/model'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { anonymousSession, makeSession } from '@/test/session'
import { AcceptInvitation } from './accept-invitation'

const pending: LookupInvitationResponse = {
  tenantName: 'Acme',
  email: 'ana@acme.test',
  role: 'Editor',
  status: 'Pending',
  accountExists: false,
}

function renderAccept(session: SessionResponse = anonymousSession) {
  const onAccepted = vi.fn()
  const onLoginRequired = vi.fn()
  renderWithProviders(
    <AcceptInvitation
      token="tok"
      session={session}
      onAccepted={onAccepted}
      onLoginRequired={onLoginRequired}
    />,
  )
  return { onAccepted, onLoginRequired, user: userEvent.setup() }
}

describe('AcceptInvitation', () => {
  it('una persona nueva crea su cuenta y entra', async () => {
    const session = makeSession()
    server.use(
      getLookupInvitationMockHandler(pending),
      getAcceptInvitationMockHandler(session),
    )
    const { onAccepted, user } = renderAccept()

    expect(await screen.findByText('Acme')).toBeInTheDocument()
    await user.type(screen.getByLabelText('Tu nombre'), 'Ana')
    await user.type(
      screen.getByLabelText('Contraseña'),
      'Contrasena-Segura-123',
    )
    await user.click(
      screen.getByRole('button', { name: 'Crear cuenta y entrar' }),
    )

    await vi.waitFor(() => expect(onAccepted).toHaveBeenCalledWith(session))
  })

  it('con cuenta existente y sin sesión pide iniciar sesión', async () => {
    server.use(
      getLookupInvitationMockHandler({ ...pending, accountExists: true }),
    )
    const { onLoginRequired, user } = renderAccept()

    await user.click(
      await screen.findByRole('button', {
        name: 'Iniciar sesión para aceptar',
      }),
    )

    expect(onLoginRequired).toHaveBeenCalled()
  })

  it('con la sesión de la cuenta invitada la acepta con un clic', async () => {
    const session = makeSession()
    server.use(
      getLookupInvitationMockHandler({ ...pending, accountExists: true }),
      getAcceptInvitationMockHandler(session),
    )
    const { onAccepted, user } = renderAccept(session)

    await user.click(
      await screen.findByRole('button', { name: 'Aceptar invitación' }),
    )

    await vi.waitFor(() => expect(onAccepted).toHaveBeenCalledWith(session))
  })

  it('con la sesión de otra cuenta explica que es para otro correo', async () => {
    server.use(
      getLookupInvitationMockHandler({ ...pending, accountExists: true }),
    )
    const other = makeSession({
      user: {
        id: 'u2',
        email: 'otra@acme.test',
        displayName: 'Otra',
        isPlatformAdmin: false,
      },
    })
    renderAccept(other)

    expect(
      await screen.findByText('La invitación es para otra cuenta'),
    ).toBeInTheDocument()
  })

  it('avisa cuando la invitación venció', async () => {
    server.use(
      getLookupInvitationMockHandler({ ...pending, status: 'Expired' }),
    )
    renderAccept()

    expect(await screen.findByText(/venció/)).toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: 'Crear cuenta y entrar' }),
    ).not.toBeInTheDocument()
  })

  it('avisa cuando el enlace no existe', async () => {
    server.use(
      http.post('*/api/v1/identity/invitations/lookup', () =>
        HttpResponse.json(
          {
            status: 404,
            detail: 'La invitación no existe o el enlace no es válido.',
          },
          { status: 404 },
        ),
      ),
    )
    renderAccept()

    expect(
      await screen.findByText(
        'La invitación no existe o el enlace no es válido.',
      ),
    ).toBeInTheDocument()
  })
})
