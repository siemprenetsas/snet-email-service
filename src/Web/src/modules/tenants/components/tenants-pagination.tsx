import { Link } from '@tanstack/react-router'
import { Button } from '@/components/ui/button'

// Paginación por cursor (keyset): primera página y siguiente. El cursor vive en la URL.
export function TenantsPagination({
  cursor,
  nextCursor,
}: {
  cursor: string | undefined
  nextCursor: string | null
}) {
  return (
    <nav aria-label="Paginación" className="flex justify-end gap-2">
      <Button variant="outline" size="sm" disabled={!cursor} asChild={!!cursor}>
        {cursor ? (
          <Link to="/platform/tenants" search={{}}>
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
          <Link to="/platform/tenants" search={{ cursor: nextCursor }}>
            Siguiente
          </Link>
        ) : (
          <span>Siguiente</span>
        )}
      </Button>
    </nav>
  )
}
