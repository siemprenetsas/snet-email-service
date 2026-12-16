import { useNavigate } from '@tanstack/react-router'
import { Search } from 'lucide-react'
import { useEffect, useState } from 'react'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select'
import { useDebouncedValue } from '@/hooks/use-debounced-value'
import type { TemplateStatusFilter, TemplatesSearch } from '../schemas'

const statusLabels: Record<TemplateStatusFilter, string> = {
  active: 'Activas',
  archived: 'Archivadas',
  all: 'Todas',
}

// Búsqueda por nombre y estado. Ambos viven en la URL; al cambiarlos se vuelve a la primera página.
export function TemplatesToolbar({ search }: { search: TemplatesSearch }) {
  const navigate = useNavigate({ from: '/templates/' })
  const [query, setQuery] = useState(search.q ?? '')
  const debounced = useDebouncedValue(query.trim(), 400)

  useEffect(() => {
    if (debounced === (search.q ?? '')) return
    void navigate({
      search: (prev) => ({
        ...prev,
        q: debounced || undefined,
        cursor: undefined,
      }),
      replace: true,
    })
  }, [debounced, search.q, navigate])

  return (
    <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
      <div className="grid flex-1 gap-2">
        <Label htmlFor="templates-search">Buscar</Label>
        <div className="relative">
          <Search
            aria-hidden
            className="text-muted-foreground absolute top-1/2 left-2.5 size-4 -translate-y-1/2"
          />
          <Input
            id="templates-search"
            type="search"
            placeholder="Nombre de la plantilla"
            className="pl-8"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
          />
        </div>
      </div>
      <div className="grid gap-2 sm:w-48">
        <Label htmlFor="templates-status">Estado</Label>
        <Select
          value={search.status ?? 'active'}
          onValueChange={(value) =>
            void navigate({
              search: (prev) => ({
                ...prev,
                status:
                  value === 'active'
                    ? undefined
                    : (value as TemplateStatusFilter),
                cursor: undefined,
              }),
            })
          }
        >
          <SelectTrigger id="templates-status" className="w-full">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {Object.entries(statusLabels).map(([value, label]) => (
              <SelectItem key={value} value={value}>
                {label}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </div>
    </div>
  )
}
