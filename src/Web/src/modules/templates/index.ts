import { lazy } from 'react'

// Módulo Templates del frontend: listado, editor con vista previa, historial de versiones e imágenes.

// El editor (CodeMirror) se carga diferido: las rutas importan este índice en su configuración y, sin esto, el
// editor entraría en el paquete principal.
export const TemplateEditor = lazy(() =>
  import('./components/template-editor').then((module) => ({
    default: module.TemplateEditor,
  })),
)
export { CreateTemplateDialog } from './components/create-template-dialog'
export { TemplatesPagination } from './components/templates-pagination'
export { TemplatesTable } from './components/templates-table'
export { TemplatesToolbar } from './components/templates-toolbar'
export {
  templateQueryOptions,
  templatesQueryOptions,
} from './hooks/templates-queries'
export { templateEditorSearchSchema, templatesSearchSchema } from './schemas'
