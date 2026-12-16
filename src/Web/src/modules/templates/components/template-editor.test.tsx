import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { Suspense, useImperativeHandle, type Ref } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { TemplatePreview } from '@/api/generated/model'
import { renderWithRouter } from '@/test/render'
import { server } from '@/test/server'
import { makeSession } from '@/test/session'
import type { CodeEditorHandle } from './code-editor'
import { TemplateEditor } from './template-editor'
import { makeTemplate, renderedPreview, templateId } from './test-fixtures'

// CodeMirror necesita mediciones de layout que jsdom no tiene: se reemplaza por un textarea con la misma API.
const mocks = vi.hoisted(() => ({ goTo: vi.fn() }))
vi.mock('./code-editor', () => ({
  CodeEditor: ({
    value,
    onChange,
    label,
    readOnly,
    ref,
  }: {
    value: string
    onChange: (value: string) => void
    label: string
    readOnly?: boolean
    ref?: Ref<CodeEditorHandle>
  }) => {
    useImperativeHandle(ref, () => ({
      goTo: (line: number, column?: number) => mocks.goTo(label, line, column),
      insert: (text: string) => onChange(value + text),
    }))
    return (
      <textarea
        aria-label={label}
        value={value}
        readOnly={readOnly}
        onChange={(event) => onChange(event.target.value)}
      />
    )
  },
}))

const writer = makeSession({
  permissions: ['templates.read', 'templates.write'],
})
const viewer = makeSession({ permissions: ['templates.read'] })
const url = `*/api/v1/templates/${templateId}`

function renderEditor(session = writer) {
  return renderWithRouter(
    <Suspense fallback="Cargando">
      <TemplateEditor
        templateId={templateId}
        onPartChange={vi.fn()}
        onDeviceChange={vi.fn()}
      />
    </Suspense>,
    { session },
  )
}

function usePreview(preview: TemplatePreview = renderedPreview) {
  server.use(
    http.post('*/api/v1/templates/preview', () => HttpResponse.json(preview)),
  )
}

beforeEach(() => {
  mocks.goTo.mockReset()
  server.use(http.get(url, () => HttpResponse.json(makeTemplate())))
})

describe('TemplateEditor', () => {
  it('muestra la vista previa en un iframe con sandbox vacío y lleva a la línea de cada problema', async () => {
    usePreview()
    renderEditor()

    const frame = await screen.findByTitle(
      'Vista previa del correo',
      {},
      { timeout: 3000 },
    )
    expect(frame.getAttribute('sandbox')).toBe('')
    expect(frame).toHaveAttribute('srcdoc', '<p>Hola Ana, v2</p>')
    expect(screen.getByText('Hola Ana')).toBeVisible()

    const problems = screen.getByRole('list', {
      name: 'Problemas de la plantilla',
    })
    expect(within(problems).getByText('Impide publicar')).toBeVisible()
    await userEvent.setup().click(within(problems).getByRole('button'))
    await waitFor(() => expect(mocks.goTo).toHaveBeenCalledWith('HTML', 3, 5))
  })

  it('guarda con la revisión vista y avisa si otra persona guardó antes', async () => {
    usePreview()
    let sent: Record<string, unknown> | undefined
    server.use(
      http.put(url, async ({ request }) => {
        sent = (await request.json()) as Record<string, unknown>
        return HttpResponse.json(
          {
            title: 'Conflicto',
            code: 'templates.template.stale',
            detail: 'Otra persona…',
          },
          { status: 409 },
        )
      }),
    )
    renderEditor()
    const user = userEvent.setup()
    const html = await screen.findByRole('textbox', { name: 'HTML' })
    await user.type(html, '!')
    await user.click(screen.getByRole('button', { name: 'Guardar' }))

    expect(await screen.findByText(/Otra persona guardó cambios/)).toBeVisible()
    expect(screen.getByRole('button', { name: 'Recargar' })).toBeVisible()
    expect(sent).toMatchObject({
      revision: 3,
      name: 'Bienvenida',
      html: '<p>Hola {{ contact.first_name }}, v2</p>!',
      text: null,
      sampleData: null,
    })
  })

  it('muestra en el campo el error de sintaxis del servidor', async () => {
    usePreview()
    server.use(
      http.put(url, () =>
        HttpResponse.json(
          {
            title: 'Inválida',
            errors: {
              html: ['HTML, línea 1, columna 4: Error de sintaxis Liquid.'],
            },
          },
          { status: 400 },
        ),
      ),
    )
    renderEditor()
    const user = userEvent.setup()
    await user.type(await screen.findByRole('textbox', { name: 'HTML' }), '!')
    await user.click(screen.getByRole('button', { name: 'Guardar' }))

    expect(
      await screen.findByText(
        'HTML, línea 1, columna 4: Error de sintaxis Liquid.',
      ),
    ).toBeVisible()
  })

  it('publica el borrador tras confirmar, solo sin cambios pendientes', async () => {
    usePreview()
    let sent: unknown
    server.use(
      http.post(`${url}/publish`, async ({ request }) => {
        sent = await request.json()
        return HttpResponse.json({
          id: templateId,
          revision: 4,
          versionId: 'v2',
          number: 2,
        })
      }),
    )
    renderEditor()
    const user = userEvent.setup()
    const publish = await screen.findByRole('button', { name: 'Publicar' })
    expect(publish).toBeEnabled()

    await user.click(publish)
    await user.click(await screen.findByRole('button', { name: 'Publicar' }))
    await waitFor(() => expect(sent).toEqual({ revision: 3 }))

    await user.type(screen.getByLabelText('Asunto'), '!')
    expect(screen.getByRole('button', { name: 'Publicar' })).toBeDisabled()
  })

  it('en solo lectura no ofrece acciones y muestra la versión guardada', async () => {
    let previewed = false
    server.use(
      http.post(`${url}/preview`, () => {
        previewed = true
        return HttpResponse.json(renderedPreview)
      }),
    )
    renderEditor(viewer)

    expect(
      await screen.findByText(
        'Tienes acceso de solo lectura a las plantillas.',
      ),
    ).toBeVisible()
    expect(
      screen.queryByRole('button', { name: 'Guardar' }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: 'Publicar' }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: 'Archivar' }),
    ).not.toBeInTheDocument()
    expect(screen.getByRole('textbox', { name: 'HTML' })).toHaveAttribute(
      'readonly',
    )
    await screen.findByTitle('Vista previa del correo')
    expect(previewed).toBe(true)
  })
})
