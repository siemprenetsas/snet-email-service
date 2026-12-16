import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { CreateTemplateRequest } from '@/api/generated/model'
import { getCreateTemplateMockHandler } from '@/api/generated/templates/templates.msw'
import { renderWithRouter } from '@/test/render'
import { server } from '@/test/server'
import { CreateTemplateDialog } from './create-template-dialog'

describe('CreateTemplateDialog', () => {
  it('crea la plantilla con el contenido inicial y abre el editor', async () => {
    let sent: CreateTemplateRequest | undefined
    server.use(
      getCreateTemplateMockHandler(async ({ request }) => {
        sent = await request.json()
        return {
          id: 'nueva',
          revision: 1,
          draftVersionId: 'v1',
          diagnostics: [],
        }
      }),
    )
    const { router } = renderWithRouter(<CreateTemplateDialog />)
    const user = userEvent.setup()
    await user.click(await screen.findByText('Crear plantilla'))
    await user.type(screen.getByLabelText('Nombre'), 'Bienvenida')
    await user.click(screen.getByText('Crear y editar'))

    await waitFor(() =>
      expect(router.state.location.pathname).toBe('/templates/nueva'),
    )
    expect(sent).toMatchObject({ name: 'Bienvenida', description: null })
    expect(sent?.html).toContain('{{ unsubscribe_url }}')
  })

  it('muestra el error del servidor en el campo', async () => {
    server.use(
      getCreateTemplateMockHandler(() => {
        throw HttpResponse.json(
          {
            title: 'Conflicto',
            errors: { name: ['Ya existe una plantilla con ese nombre.'] },
          },
          { status: 400 },
        )
      }),
    )
    renderWithRouter(<CreateTemplateDialog />)
    const user = userEvent.setup()
    await user.click(await screen.findByText('Crear plantilla'))
    await user.type(screen.getByLabelText('Nombre'), 'Bienvenida')
    await user.click(screen.getByText('Crear y editar'))

    expect(
      await screen.findByText('Ya existe una plantilla con ese nombre.'),
    ).toBeVisible()
  })
})
