import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Permissions } from '@/lib/permissions'
import { renderWithProviders } from '@/test/render'
import { makeSession } from '@/test/session'
import { Can } from './can'

describe('Can', () => {
  it('muestra el contenido con el permiso', () => {
    renderWithProviders(
      <Can permission={Permissions.membersInvite}>Invitar</Can>,
      { session: makeSession() },
    )

    expect(screen.getByText('Invitar')).toBeInTheDocument()
  })

  it('oculta el contenido sin el permiso y muestra el alternativo', () => {
    renderWithProviders(
      <Can permission={Permissions.membersInvite} fallback="Sin acceso">
        Invitar
      </Can>,
      { session: makeSession({ permissions: [Permissions.membersRead] }) },
    )

    expect(screen.queryByText('Invitar')).not.toBeInTheDocument()
    expect(screen.getByText('Sin acceso')).toBeInTheDocument()
  })
})
