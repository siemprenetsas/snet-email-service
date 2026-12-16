import { Monitor, Smartphone } from 'lucide-react'
import type { TemplatePreview as Preview } from '@/api/generated/model'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { cn } from '@/lib/utils'

export type PreviewDevice = 'desktop' | 'mobile'

// Vista previa renderizada por el backend. El HTML va en un iframe con sandbox vacío: sin scripts, sin formularios
// y con un origen opaco, así que el contenido de la plantilla no puede tocar la app (skill `email-templates`).
export function TemplatePreview({
  preview,
  loading,
  device,
  onDeviceChange,
}: {
  preview: Preview | undefined
  loading: boolean
  device: PreviewDevice
  onDeviceChange: (device: PreviewDevice) => void
}) {
  return (
    <section aria-labelledby="preview-title" className="grid gap-3">
      <div className="flex items-center justify-between gap-2">
        <h2 id="preview-title" className="font-medium">
          Vista previa
        </h2>
        <div
          className="flex gap-1"
          role="group"
          aria-label="Ancho de la vista previa"
        >
          <Button
            type="button"
            variant={device === 'desktop' ? 'secondary' : 'ghost'}
            size="icon"
            aria-label="Escritorio (600 px)"
            aria-pressed={device === 'desktop'}
            onClick={() => onDeviceChange('desktop')}
          >
            <Monitor aria-hidden />
          </Button>
          <Button
            type="button"
            variant={device === 'mobile' ? 'secondary' : 'ghost'}
            size="icon"
            aria-label="Móvil (375 px)"
            aria-pressed={device === 'mobile'}
            onClick={() => onDeviceChange('mobile')}
          >
            <Smartphone aria-hidden />
          </Button>
        </div>
      </div>
      {!preview && loading ? (
        <Skeleton className="h-150 w-full" />
      ) : (
        <>
          <p className="text-sm">
            <span className="text-muted-foreground">Asunto: </span>
            <span className="font-medium">{preview?.subject ?? '—'}</span>
          </p>
          <Tabs defaultValue="html">
            <TabsList>
              <TabsTrigger value="html">HTML</TabsTrigger>
              <TabsTrigger value="text">Texto</TabsTrigger>
            </TabsList>
            <TabsContent value="html">
              {preview?.html == null ? (
                <PreviewUnavailable />
              ) : (
                <div className="bg-muted flex justify-center overflow-x-auto rounded-md border p-4">
                  <iframe
                    title="Vista previa del correo"
                    sandbox=""
                    srcDoc={preview.html}
                    className={cn(
                      'h-150 max-w-full shrink-0 rounded bg-white',
                      device === 'desktop' ? 'w-150' : 'w-93.75',
                    )}
                  />
                </div>
              )}
            </TabsContent>
            <TabsContent value="text">
              {preview?.html == null ? (
                <PreviewUnavailable />
              ) : (
                <pre className="bg-muted max-h-150 overflow-auto rounded-md border p-4 text-sm whitespace-pre-wrap">
                  {preview.text ??
                    'Esta plantilla no tiene versión en texto plano.'}
                </pre>
              )}
            </TabsContent>
          </Tabs>
        </>
      )}
    </section>
  )
}

function PreviewUnavailable() {
  return (
    <p className="text-muted-foreground rounded-md border border-dashed p-8 text-center text-sm">
      Corrige los errores para ver la vista previa.
    </p>
  )
}
