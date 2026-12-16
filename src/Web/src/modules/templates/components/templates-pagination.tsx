import { Link } from '@tanstack/react-router'
import { Button } from '@/components/ui/button'
import type { TemplatesSearch } from '../schemas'

// Paginación por cursor (keyset): primera página y siguiente, conservando la búsqueda y el estado.
export function TemplatesPagination({
  search,
  nextCursor,
}: {
  search: TemplatesSearch
  nextCursor: string | null
}) {
  const { cursor, ...filters } = search
  return (
    <nav aria-label="Paginación" className="flex justify-end gap-2">
      <Button variant="outline" size="sm" disabled={!cursor} asChild={!!cursor}>
        {cursor ? (
          <Link to="/templates" search={filters}>
            Primera página
          </Link>
        ) : (
          <span>Primera página</span>
        )}
      </Button>
      <Button
        variant="outline"
        size="sm"
        disabled={!nextCursor}
        asChild={!!nextCursor}
      >
        {nextCursor ? (
          <Link to="/templates" search={{ ...filters, cursor: nextCursor }}>
            Siguiente
          </Link>
        ) : (
          <span>Siguiente</span>
        )}
      </Button>
    </nav>
  )
}
