import { z } from 'zod'

// Límites de TemplateContent y Template del backend (el backend vuelve a validar).
export const TEMPLATE_NAME_MAX_LENGTH = 200
export const TEMPLATE_DESCRIPTION_MAX_LENGTH = 1000
export const TEMPLATE_SUBJECT_MAX_LENGTH = 500
export const TEMPLATE_HTML_MAX_LENGTH = 512 * 1024
export const TEMPLATE_TEXT_MAX_LENGTH = 256 * 1024
export const TEMPLATE_SAMPLE_DATA_MAX_LENGTH = 32 * 1024

export const templateStatusFilters = ['active', 'archived', 'all'] as const
export type TemplateStatusFilter = (typeof templateStatusFilters)[number]

// Búsqueda, estado y cursor del listado en la URL.
export const templatesSearchSchema = z.object({
  q: z.string().trim().max(200).optional().catch(undefined),
  status: z.enum(templateStatusFilters).optional().catch(undefined),
  cursor: z.uuid().optional().catch(undefined),
})

export type TemplatesSearch = z.infer<typeof templatesSearchSchema>

export const templateParts = ['html', 'text', 'sampleData'] as const
export type TemplateEditorPart = (typeof templateParts)[number]

// Pestaña del editor y ancho de la vista previa en la URL.
export const templateEditorSearchSchema = z.object({
  part: z.enum(templateParts).optional().catch(undefined),
  device: z.enum(['desktop', 'mobile']).optional().catch(undefined),
})

export type TemplateEditorSearch = z.infer<typeof templateEditorSearchSchema>

const name = z
  .string()
  .trim()
  .min(1, 'El nombre es obligatorio.')
  .max(
    TEMPLATE_NAME_MAX_LENGTH,
    `El nombre admite máximo ${TEMPLATE_NAME_MAX_LENGTH} caracteres.`,
  )

const description = z
  .string()
  .max(
    TEMPLATE_DESCRIPTION_MAX_LENGTH,
    `La descripción admite máximo ${TEMPLATE_DESCRIPTION_MAX_LENGTH} caracteres.`,
  )

export const createTemplateSchema = z.object({ name, description })

export const templateEditorSchema = z.object({
  name,
  description,
  subject: z
    .string()
    .trim()
    .min(1, 'El asunto es obligatorio.')
    .max(
      TEMPLATE_SUBJECT_MAX_LENGTH,
      `El asunto admite máximo ${TEMPLATE_SUBJECT_MAX_LENGTH} caracteres.`,
    ),
  html: z
    .string()
    .min(1, 'El HTML es obligatorio.')
    .max(TEMPLATE_HTML_MAX_LENGTH, 'El HTML admite máximo 512 KB.'),
  text: z
    .string()
    .max(TEMPLATE_TEXT_MAX_LENGTH, 'El texto admite máximo 256 KB.'),
  sampleData: z
    .string()
    .max(
      TEMPLATE_SAMPLE_DATA_MAX_LENGTH,
      'Los datos de ejemplo admiten máximo 32 KB.',
    )
    .refine(
      isJsonObjectOrEmpty,
      'Los datos de ejemplo deben ser un objeto JSON.',
    ),
})

export type TemplateEditorValues = z.infer<typeof templateEditorSchema>

function isJsonObjectOrEmpty(value: string): boolean {
  if (value.trim().length === 0) return true
  try {
    const parsed: unknown = JSON.parse(value)
    return (
      typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
    )
  } catch {
    return false
  }
}

// Contenido inicial de una plantilla nueva: ya incluye el enlace de baja que exigen las campañas.
export const starterContent = {
  subject: 'Hola {{ contact.first_name }}',
  html: `<!doctype html>
<html lang="es">
  <body style="margin:0;padding:24px;font-family:Arial,Helvetica,sans-serif;">
    <p>Hola {{ contact.first_name }},</p>
    <p>Escribe aquí tu mensaje.</p>
    <p style="font-size:12px;color:#6b7280;">
      {{ tenant.name }} · <a href="{{ unsubscribe_url }}">Cancelar suscripción</a>
    </p>
  </body>
</html>
`,
  text: `Hola {{ contact.first_name }},

Escribe aquí tu mensaje.

{{ tenant.name }} · Cancelar suscripción: {{ unsubscribe_url }}
`,
  sampleData: `{
  "contact": { "first_name": "Ana" },
  "custom": {}
}
`,
}
