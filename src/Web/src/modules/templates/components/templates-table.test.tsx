import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderWithRouter } from '@/test/render'
import { TemplatesTable } from './templates-table'

describe('TemplatesTable', () => {
  it('invita a crear la primera plantilla cuando no hay ninguna', async () => {
    renderWithRouter(<TemplatesTable templates={[]} filtered={false} />)
    expect(
      await screen.findByText('Todavía no hay plantillas. Crea la primera.'),
    ).toBeVisible()
  })

  it('distingue una búsqueda sin resultados', async () => {
    renderWithRouter(<TemplatesTable templates={[]} filtered />)
    expect(
      await screen.findByText('Ninguna plantilla coincide con la búsqueda.'),
    ).toBeVisible()
  })

  it('muestra la versión publicada, el borrador y el enlace al editor', async () => {
    renderWithRouter(
      <TemplatesTable
        filtered={false}
        templates={[
          {
            id: 'a1',
            name: 'Bienvenida',
            description: 'Primer correo',
            status: 'Active',
            publishedNumber: 2,
            hasDraft: true,
            updatedAt: '2026-12-01T10:00:00Z',
          },
          {
            id: 'a2',
            name: 'Promoción',
            description: null,
            status: 'Archived',
            publishedNumber: null,
            hasDraft: true,
            updatedAt: '2026-12-01T10:00:00Z',
          },
        ]}
      />,
    )
    expect(
      await screen.findByRole('link', { name: 'Bienvenida' }),
    ).toHaveAttribute('href', '/templates/a1')
    expect(screen.getByText('Publicada v2')).toBeVisible()
    expect(screen.getByText('Borrador')).toBeVisible()
    expect(screen.getByText('Archivada')).toBeVisible()
  })
})
