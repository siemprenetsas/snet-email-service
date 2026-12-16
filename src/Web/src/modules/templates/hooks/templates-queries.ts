import { useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import {
  getGetTemplateQueryKey,
  getGetTemplateSuspenseQueryOptions,
  getListTemplateAssetsQueryKey,
  getListTemplateVersionsQueryKey,
  getListTemplatesQueryKey,
  getListTemplatesSuspenseQueryOptions,
  useArchiveTemplate as useArchiveTemplateMutation,
  useArchiveTemplateAsset as useArchiveTemplateAssetMutation,
  useCreateTemplate as useCreateTemplateMutation,
  useDiscardTemplateDraft as useDiscardTemplateDraftMutation,
  usePublishTemplate as usePublishTemplateMutation,
  useRestoreTemplateVersion as useRestoreTemplateVersionMutation,
  useUnarchiveTemplate as useUnarchiveTemplateMutation,
  useUpdateTemplate as useUpdateTemplateMutation,
  useUploadTemplateAsset as useUploadTemplateAssetMutation,
} from '@/api/generated/templates/templates'
import { ApiError } from '@/api/http'
import { errorMessage } from '@/lib/form-errors'
import type { TemplatesSearch } from '../schemas'

export const TEMPLATES_PAGE_SIZE = 20

export const templatesQueryOptions = ({ q, status, cursor }: TemplatesSearch) =>
  getListTemplatesSuspenseQueryOptions({
    q,
    status,
    cursor,
    pageSize: TEMPLATES_PAGE_SIZE,
  })

export const templateQueryOptions = (id: string) =>
  getGetTemplateSuspenseQueryOptions(id)

// Clave de las vistas previas de versiones guardadas: se invalida al cambiar la plantilla.
export const savedPreviewKey = (templateId: string) =>
  ['templates', templateId, 'saved-preview'] as const

export function isStaleTemplate(error: unknown): boolean {
  return error instanceof ApiError && error.code === 'templates.template.stale'
}

// Invalida el detalle, la lista, el historial y las vistas previas de una plantilla.
function useInvalidateTemplate() {
  const queryClient = useQueryClient()
  return (id: string) =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: getGetTemplateQueryKey(id) }),
      queryClient.invalidateQueries({ queryKey: getListTemplatesQueryKey() }),
      queryClient.invalidateQueries({
        queryKey: getListTemplateVersionsQueryKey(id),
      }),
      queryClient.invalidateQueries({ queryKey: savedPreviewKey(id) }),
    ])
}

export function useCreateTemplate() {
  const queryClient = useQueryClient()
  return useCreateTemplateMutation({
    mutation: {
      onSuccess: async () => {
        await queryClient.invalidateQueries({
          queryKey: getListTemplatesQueryKey(),
        })
        toast.success('Plantilla creada.')
      },
    },
  })
}

export function useSaveTemplate() {
  const invalidate = useInvalidateTemplate()
  return useUpdateTemplateMutation({
    mutation: {
      onSuccess: async (_, { id }) => {
        await invalidate(id)
        toast.success('Cambios guardados.')
      },
    },
  })
}

export function usePublishTemplate() {
  const invalidate = useInvalidateTemplate()
  return usePublishTemplateMutation({
    mutation: {
      onSuccess: async (result, { id }) => {
        await invalidate(id)
        toast.success(`Publicaste la versión ${result.number}.`)
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos publicar la plantilla.')),
    },
  })
}

export function useDiscardDraft() {
  const invalidate = useInvalidateTemplate()
  return useDiscardTemplateDraftMutation({
    mutation: {
      onSuccess: async (_, { id }) => {
        await invalidate(id)
        toast.success('Descartaste el borrador.')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos descartar el borrador.')),
    },
  })
}

export function useRestoreVersion() {
  const invalidate = useInvalidateTemplate()
  return useRestoreTemplateVersionMutation({
    mutation: {
      onSuccess: async (result, { id }) => {
        await invalidate(id)
        toast.success(
          `Restauraste la versión como borrador (v${result.draftNumber}).`,
        )
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos restaurar la versión.')),
    },
  })
}

export function useArchiveTemplate() {
  const invalidate = useInvalidateTemplate()
  return useArchiveTemplateMutation({
    mutation: {
      onSuccess: async (_, { id }) => {
        await invalidate(id)
        toast.success('Plantilla archivada.')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos archivar la plantilla.')),
    },
  })
}

export function useUnarchiveTemplate() {
  const invalidate = useInvalidateTemplate()
  return useUnarchiveTemplateMutation({
    mutation: {
      onSuccess: async (_, { id }) => {
        await invalidate(id)
        toast.success('Plantilla reactivada.')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos reactivar la plantilla.')),
    },
  })
}

export function useUploadAsset() {
  const queryClient = useQueryClient()
  return useUploadTemplateAssetMutation({
    mutation: {
      onSuccess: async () => {
        await queryClient.invalidateQueries({
          queryKey: getListTemplateAssetsQueryKey(),
        })
        toast.success('Imagen subida.')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos subir la imagen.')),
    },
  })
}

export function useArchiveAsset() {
  const queryClient = useQueryClient()
  return useArchiveTemplateAssetMutation({
    mutation: {
      onSuccess: async () => {
        await queryClient.invalidateQueries({
          queryKey: getListTemplateAssetsQueryKey(),
        })
        toast.success('Quitaste la imagen de la biblioteca.')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos quitar la imagen.')),
    },
  })
}
