import { CircleAlert, TriangleAlert } from 'lucide-react'
import type { TemplateDiagnostic } from '@/api/generated/model'
import { Badge } from '@/components/ui/badge'

const partLabels: Record<TemplateDiagnostic['part'], string> = {
  Subject: 'Asunto',
  Html: 'HTML',
  Text: 'Texto',
  SampleData: 'Datos de ejemplo',
}

// Advertencias que pasan a ser errores al publicar (TemplateAnalysis.PublishBlockers del backend).
const blocksPublishing = new Set(['unknown_variable', 'unsupported_tag'])

// Problemas del contenido. Los que tienen posición llevan el cursor a esa línea del editor.
export function DiagnosticsList({
  diagnostics,
  onSelect,
}: {
  diagnostics: TemplateDiagnostic[]
  onSelect: (diagnostic: TemplateDiagnostic) => void
}) {
  if (diagnostics.length === 0) {
    return (
      <p className="text-muted-foreground text-sm">Sin problemas detectados.</p>
    )
  }

  return (
    <ul aria-label="Problemas de la plantilla" className="grid gap-2">
      {diagnostics.map((diagnostic, index) => {
        const error = diagnostic.severity === 'Error'
        const Icon = error ? CircleAlert : TriangleAlert
        const where =
          diagnostic.line != null
            ? `${partLabels[diagnostic.part]}, línea ${diagnostic.line}`
            : partLabels[diagnostic.part]
        const content = (
          <>
            <Icon
              aria-hidden
              className={
                error
                  ? 'text-destructive mt-0.5 size-4 shrink-0'
                  : 'text-muted-foreground mt-0.5 size-4 shrink-0'
              }
            />
            <span className="grid gap-1">
              <span className="text-muted-foreground text-xs">
                {error ? 'Error' : 'Advertencia'} · {where}
              </span>
              <span>{diagnostic.message}</span>
              {!error && blocksPublishing.has(diagnostic.code) && (
                <Badge variant="outline" className="w-fit">
                  Impide publicar
                </Badge>
              )}
            </span>
          </>
        )
        return (
          <li key={`${diagnostic.code}-${diagnostic.part}-${index}`}>
            {diagnostic.line != null ? (
              <button
                type="button"
                className="hover:bg-muted focus-visible:ring-ring flex w-full gap-2 rounded-md p-2 text-left text-sm focus-visible:ring-2 focus-visible:outline-none"
                onClick={() => onSelect(diagnostic)}
              >
                {content}
              </button>
            ) : (
              <div className="flex gap-2 p-2 text-sm">{content}</div>
            )}
          </li>
        )
      })}
    </ul>
  )
}
