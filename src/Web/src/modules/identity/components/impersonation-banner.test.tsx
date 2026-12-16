import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { getEndImpersonationMockHandler } from '@/api/generated/identity/identity.msw'
import { renderWithRouter } from '@/test/render'
import { server } from '@/test/server'
import { makeSession } from '@/test/session'
import { ImpersonationBanner } from './impersonation-banner'

const impersonating = makeSession({
  user: {
    id: 'sa',
    email: 'root@plataforma.test',
    displayName: 'Root',
    isPlatformAdmin: true,
  },
  impersonation: {
    tenantId: 't1',
    tenantName: 'Acme',
    expiresAt: '2026-01-01T13:00:00Z',
  },
})

describe('ImpersonationBanner', () => {
  it('no se muestra sin suplantación', async () => {
    renderWithRouter(
      <>
        <p>contenido</p>
        <ImpersonationBanner />
      </>,
      { session: makeSession() },
    )

    expect(await screen.findByText('contenido')).toBeInTheDocument()
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('avisa de la suplantación y la termina', async () => {
    server.use(
      getEndImpersonationMockHandler({
        ...impersonating,
        impersonation: null,
        tenant: null,
      }),
    )
    renderWithRouter(<ImpersonationBanner />, { session: impersonating })

    expect(await screen.findByRole('status')).toHaveTextContent(
      'Estás suplantando a Acme',
    )
    await userEvent
      .setup()
      .click(screen.getByRole('button', { name: 'Terminar suplantación' }))

    await waitFor(() =>
      expect(screen.queryByRole('status')).not.toBeInTheDocument(),
    )
  })
})
