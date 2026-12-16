import { ImagePlus, Trash2, Upload } from 'lucide-react'
import { useId, useRef, useState } from 'react'
import type { ListTemplateAssetsItem } from '@/api/generated/model'
import { useListTemplateAssets } from '@/api/generated/templates/templates'
import { ConfirmAction } from '@/components/confirm-action'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { formatNumber } from '@/lib/format'
import { useArchiveAsset, useUploadAsset } from '../hooks/templates-queries'

const accepted = 'image/png,image/jpeg,image/gif,image/webp'

// Biblioteca de imágenes del tenant: subir (PNG, JPEG, GIF o WebP) e insertar en el HTML.
export function AssetPicker({
  onInsert,
}: {
  onInsert: (asset: ListTemplateAssetsItem) => void
}) {
  const [open, setOpen] = useState(false)
  const inputId = useId()
  const input = useRef<HTMLInputElement>(null)
  const assets = useListTemplateAssets(
    { pageSize: 100 },
    { query: { enabled: open } },
  )
  const upload = useUploadAsset()
  const archive = useArchiveAsset()

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button type="button" variant="outline" size="sm">
          <ImagePlus aria-hidden />
          Insertar imagen
        </Button>
      </DialogTrigger>
      <DialogContent className="sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>Imágenes</DialogTitle>
          <DialogDescription>
            Las imágenes se publican en una URL pública para que los clientes de
            correo puedan mostrarlas.
          </DialogDescription>
        </DialogHeader>
        <div>
          <input
            ref={input}
            id={inputId}
            type="file"
            accept={accepted}
            className="sr-only"
            aria-label="Subir imagen"
            onChange={(event) => {
              const file = event.target.files?.[0]
              event.target.value = ''
              if (file) upload.mutate({ data: { file } })
            }}
          />
          <Button
            type="button"
            variant="secondary"
            disabled={upload.isPending}
            onClick={() => input.current?.click()}
          >
            <Upload aria-hidden />
            {upload.isPending ? 'Subiendo…' : 'Subir imagen'}
          </Button>
          <p className="text-muted-foreground mt-2 text-xs">
            PNG, JPEG, GIF o WebP.
          </p>
        </div>
        {assets.isPending ? (
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
            <Skeleton className="h-32" />
            <Skeleton className="h-32" />
            <Skeleton className="h-32" />
          </div>
        ) : assets.isError ? (
          <div className="grid justify-items-start gap-2 text-sm">
            <p role="alert">No pudimos cargar las imágenes.</p>
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => void assets.refetch()}
            >
              Reintentar
            </Button>
          </div>
        ) : assets.data.items.length === 0 ? (
          <p className="text-muted-foreground rounded-md border border-dashed p-6 text-center text-sm">
            Todavía no hay imágenes. Sube la primera.
          </p>
        ) : (
          <ul className="grid max-h-96 grid-cols-2 gap-3 overflow-y-auto sm:grid-cols-3">
            {assets.data.items.map((asset) => (
              <li key={asset.id} className="grid gap-2 rounded-md border p-2">
                <img
                  src={asset.url}
                  alt={asset.fileName}
                  loading="lazy"
                  className="bg-muted h-24 w-full rounded object-contain"
                />
                <p className="truncate text-xs" title={asset.fileName}>
                  {asset.fileName} ·{' '}
                  {formatNumber(Math.ceil(asset.size / 1024))} KB
                </p>
                <div className="flex gap-1">
                  <Button
                    type="button"
                    size="sm"
                    className="flex-1"
                    onClick={() => {
                      onInsert(asset)
                      setOpen(false)
                    }}
                  >
                    Insertar
                  </Button>
                  <ConfirmAction
                    trigger={
                      <Button
                        type="button"
                        size="icon"
                        variant="ghost"
                        aria-label={`Quitar ${asset.fileName} de la biblioteca`}
                      >
                        <Trash2 aria-hidden />
                      </Button>
                    }
                    title="Quitar la imagen de la biblioteca"
                    description="Deja de aparecer aquí, pero sigue publicada: los correos que ya la usan la siguen mostrando."
                    confirmLabel="Quitar"
                    onConfirm={() => archive.mutate({ id: asset.id })}
                  />
                </div>
              </li>
            ))}
          </ul>
        )}
      </DialogContent>
    </Dialog>
  )
}
