import { History } from 'lucide-react'
import { useState } from 'react'
import type { ListTemplateVersionsItem } from '@/api/generated/model'
import { useListTemplateVersions } from '@/api/generated/templates/templates'
import { ConfirmAction } from '@/components/confirm-action'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '@/components/ui/sheet'
import { Skeleton } from '@/components/ui/skeleton'
import { formatDateTime } from '@/lib/format'
import { useRestoreVersion } from '../hooks/templates-queries'
import { useSavedPreview } from '../hooks/use-template-preview'

// Historial de versiones: quién publicó y cuándo, vista de solo lectura y "Restaurar como borrador".
export function VersionHistory({
  templateId,
  revision,
  canRestore,
  onRestored,
}: {
  templateId: string
  revision: number
  canRestore: boolean
  onRestored: () => void
}) {
  const [open, setOpen] = useState(false)
  const [selected, setSelected] = useState<string>()
  const versions = useListTemplateVersions(
    templateId,
    { pageSize: 100 },
    { query: { enabled: open } },
  )
  const preview = useSavedPreview(
    templateId,
    selected,
    open && selected !== undefined,
  )
  const restore = useRestoreVersion()

  return (
    <Sheet
      open={open}
      onOpenChange={(next) => {
        setOpen(next)
        if (!next) setSelected(undefined)
      }}
    >
      <SheetTrigger asChild>
        <Button type="button" variant="outline">
          <History aria-hidden />
          Historial
        </Button>
      </SheetTrigger>
      <SheetContent className="w-full overflow-y-auto sm:max-w-xl">
        <SheetHeader>
          <SheetTitle>Historial de versiones</SheetTitle>
          <SheetDescription>
            Las versiones publicadas no cambian. Restaurar copia una al
            borrador.
          </SheetDescription>
        </SheetHeader>
        <div className="grid gap-4 px-4 pb-4">
          {versions.isPending ? (
            <Skeleton className="h-40" />
          ) : versions.isError ? (
            <div className="grid justify-items-start gap-2 text-sm">
              <p role="alert">No pudimos cargar el historial.</p>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => void versions.refetch()}
              >
                Reintentar
              </Button>
            </div>
          ) : (
            <ul className="grid gap-2">
              {versions.data.items.map((version) => (
                <li
                  key={version.id}
                  className="grid gap-2 rounded-md border p-3"
                >
                  <VersionSummary version={version} />
                  <div className="flex flex-wrap gap-2">
                    <Button
                      type="button"
                      size="sm"
                      variant={
                        selected === version.id ? 'secondary' : 'outline'
                      }
                      aria-pressed={selected === version.id}
                      onClick={() => setSelected(version.id)}
                    >
                      Ver
                    </Button>
                    {canRestore && version.status === 'Published' && (
                      <ConfirmAction
                        variant="default"
                        trigger={
                          <Button type="button" size="sm" variant="outline">
                            Restaurar como borrador
                          </Button>
                        }
                        title={`Restaurar la versión ${version.number}`}
                        description="Su contenido reemplaza el del borrador actual, incluidos los cambios sin guardar. No se publica nada."
                        confirmLabel="Restaurar"
                        onConfirm={() =>
                          restore.mutate(
                            {
                              id: templateId,
                              versionId: version.id,
                              data: { revision },
                            },
                            {
                              onSuccess: () => {
                                setOpen(false)
                                onRestored()
                              },
                            },
                          )
                        }
                      />
                    )}
                  </div>
                </li>
              ))}
            </ul>
          )}
          {selected !== undefined && (
            <section aria-label="Versión seleccionada" className="grid gap-2">
              {preview.isPending ? (
                <Skeleton className="h-96" />
              ) : preview.isError || preview.data.html == null ? (
                <p className="text-muted-foreground text-sm">
                  No pudimos mostrar esta versión.
                </p>
              ) : (
                <>
                  <p className="text-sm">
                    <span className="text-muted-foreground">Asunto: </span>
                    {preview.data.subject}
                  </p>
                  <iframe
                    title="Vista previa de la versión"
                    sandbox=""
                    srcDoc={preview.data.html}
                    className="h-96 w-full rounded border bg-white"
                  />
                </>
              )}
            </section>
          )}
        </div>
      </SheetContent>
    </Sheet>
  )
}

function VersionSummary({ version }: { version: ListTemplateVersionsItem }) {
  return (
    <div className="grid gap-1 text-sm">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-medium">v{version.number}</span>
        {version.status === 'Draft' ? (
          <Badge variant="secondary">Borrador</Badge>
        ) : version.isCurrent ? (
          <Badge>Vigente</Badge>
        ) : (
          <Badge variant="outline">Publicada</Badge>
        )}
      </div>
      <p className="text-muted-foreground">
        {version.publishedAt
          ? `Publicada ${formatDateTime(version.publishedAt)}${version.publishedByName ? ` por ${version.publishedByName}` : ''}`
          : `Actualizada ${formatDateTime(version.updatedAt)}`}
      </p>
      <p className="truncate">{version.subject}</p>
    </div>
  )
}
