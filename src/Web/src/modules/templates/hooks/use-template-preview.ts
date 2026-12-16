import { keepPreviousData, useQuery } from '@tanstack/react-query'
import {
  previewTemplateSource,
  renderTemplatePreview,
} from '@/api/generated/templates/templates'
import { useDebouncedValue } from '@/hooks/use-debounced-value'
import { savedPreviewKey } from './templates-queries'

export const PREVIEW_DEBOUNCE_MS = 600

type Source = {
  subject: string
  html: string
  text: string
  sampleData: string
}

// Vista previa en vivo del contenido sin guardar (requiere templates.write). Se pide cuando la persona deja de
// escribir; mientras tanto se muestra la anterior.
export function useSourcePreview(source: Source, enabled: boolean) {
  const key = useDebouncedValue(JSON.stringify(source), PREVIEW_DEBOUNCE_MS)
  return useQuery({
    queryKey: ['templates', 'source-preview', key],
    queryFn: ({ signal }) => {
      const { subject, html, text, sampleData } = JSON.parse(key) as Source
      return previewTemplateSource(
        {
          subject,
          html,
          text: text.length > 0 ? text : null,
          sampleData: sampleData.trim().length > 0 ? sampleData : null,
        },
        { signal },
      )
    },
    enabled,
    placeholderData: keepPreviousData,
    staleTime: Infinity,
    gcTime: 60_000,
  })
}

// Vista previa de una versión guardada (lectura): para quien no edita y para el historial.
export function useSavedPreview(
  templateId: string,
  versionId: string | undefined,
  enabled = true,
) {
  return useQuery({
    queryKey: [...savedPreviewKey(templateId), versionId ?? 'current'],
    queryFn: ({ signal }) =>
      renderTemplatePreview(
        templateId,
        { versionId: versionId ?? null, sampleData: null },
        { signal },
      ),
    enabled,
  })
}
