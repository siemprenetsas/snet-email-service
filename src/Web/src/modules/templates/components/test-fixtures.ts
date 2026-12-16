import type {
  GetTemplateResponse,
  GetTemplateVersionResponse,
  TemplatePreview,
} from '@/api/generated/model'

// Datos de prueba de los tests del módulo.
export const templateId = '01a27706-8e3f-79dc-a122-aa30cf2bd501'

function version(
  overrides: Partial<GetTemplateVersionResponse>,
): GetTemplateVersionResponse {
  return {
    id: '01a27706-8e3f-79dc-a122-aa30cf2bd510',
    templateId,
    number: 1,
    status: 'Published',
    subject: 'Hola {{ contact.first_name }}',
    html: '<p>Hola {{ contact.first_name }}</p>',
    text: null,
    sampleData: null,
    variables: ['contact.first_name'],
    updatedAt: '2026-12-01T10:00:00Z',
    publishedAt: '2026-12-01T10:00:00Z',
    publishedBy: null,
    publishedByName: 'Ana',
    ...overrides,
  }
}

export function makeTemplate(
  overrides: Partial<GetTemplateResponse> = {},
): GetTemplateResponse {
  return {
    id: templateId,
    name: 'Bienvenida',
    description: null,
    status: 'Active',
    revision: 3,
    createdAt: '2026-12-01T10:00:00Z',
    updatedAt: '2026-12-02T10:00:00Z',
    archivedAt: null,
    draft: version({
      id: '01a27706-8e3f-79dc-a122-aa30cf2bd511',
      number: 2,
      status: 'Draft',
      html: '<p>Hola {{ contact.first_name }}, v2</p>',
      publishedAt: null,
      publishedByName: null,
    }),
    published: version({}),
    ...overrides,
  }
}

export const renderedPreview: TemplatePreview = {
  subject: 'Hola Ana',
  html: '<p>Hola Ana, v2</p>',
  text: null,
  diagnostics: [
    {
      severity: 'Warning',
      part: 'Html',
      code: 'unknown_variable',
      message: 'La variable «contact.phone» no existe.',
      line: 3,
      column: 5,
    },
  ],
}
