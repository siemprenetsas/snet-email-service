import type { ListTemplateAssetsItem } from '@/api/generated/model'

// Etiqueta <img> lista para correos: ancho fluido y sin borde. El texto alternativo sale del nombre del archivo.
export function imageTag(
  asset: Pick<ListTemplateAssetsItem, 'url' | 'fileName'>,
): string {
  const alt = asset.fileName.replace(/\.[^.]+$/, '')
  return `<img src="${escapeAttribute(asset.url)}" alt="${escapeAttribute(alt)}" style="display:block;max-width:100%;height:auto;border:0;" />`
}

function escapeAttribute(value: string): string {
  return value
    .replaceAll('&', '&amp;')
    .replaceAll('"', '&quot;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
}
