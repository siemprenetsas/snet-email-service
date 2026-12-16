import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { TenantPicker } from './tenant-picker'

describe('TenantPicker', () => {
  it('elige el tenant de una membresía', async () => {
    const onPick = vi.fn()
    renderWithProviders(
      <TenantPicker
        memberships={[
          { tenantId: 't1', tenantName: 'Acme', role: 'Admin' },
          { tenantId: 't2', tenantName: 'Globex', role: 'Viewer' },
        ]}
        onPick={onPick}
      />,
    )

    expect(screen.getByText('Lector')).toBeInTheDocument()
    await userEvent
      .setup()
      .click(screen.getByRole('button', { name: 'Entrar a Globex' }))

    expect(onPick).toHaveBeenCalledWith('t2')
  })

  it('sin membresías explica cómo obtener acceso', () => {
    renderWithProviders(<TenantPicker memberships={[]} onPick={vi.fn()} />)

    expect(
      screen.getByText(/no perteneces a ningún tenant/),
    ).toBeInTheDocument()
  })
})
