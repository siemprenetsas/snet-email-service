import {
  createColumnHelper,
  tableFeatures,
  useTable,
} from '@tanstack/react-table'
import { Link } from '@tanstack/react-router'
import type { ListTemplatesItem } from '@/api/generated/model'
import { Badge } from '@/components/ui/badge'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { formatDateTime } from '@/lib/format'

const features = tableFeatures({})
const helper = createColumnHelper<typeof features, ListTemplatesItem>()
const columns = helper.columns([
  helper.accessor('name', {
    header: 'Nombre',
    cell: (info) => (
      <div className="grid gap-0.5">
        <Link
          to="/templates/$templateId"
          params={{ templateId: info.row.original.id }}
          className="font-medium hover:underline"
        >
          {info.getValue()}
        </Link>
        {info.row.original.description && (
          <span className="text-muted-foreground line-clamp-1 text-sm">
            {info.row.original.description}
          </span>
        )}
      </div>
    ),
  }),
  helper.accessor('status', {
    header: 'Estado',
    cell: (info) => (
      <div className="flex flex-wrap gap-1">
        {info.getValue() === 'Archived' ? (
          <Badge variant="outline">Archivada</Badge>
        ) : info.row.original.publishedNumber == null ? (
          <Badge variant="secondary">Sin publicar</Badge>
        ) : (
          <Badge>Publicada v{info.row.original.publishedNumber}</Badge>
        )}
        {info.row.original.hasDraft &&
          info.row.original.publishedNumber != null && (
            <Badge variant="secondary">Borrador</Badge>
          )}
      </div>
    ),
  }),
  helper.accessor('updatedAt', {
    header: 'Actualizada',
    cell: (info) => formatDateTime(info.getValue()),
  }),
])

export function TemplatesTable({
  templates,
  filtered,
}: {
  templates: ListTemplatesItem[]
  filtered: boolean
}) {
  const table = useTable({
    features,
    columns,
    data: templates,
    getRowId: (row) => row.id,
  })

  return (
    <Table>
      <TableHeader>
        {table.getHeaderGroups().map((group) => (
          <TableRow key={group.id}>
            {group.headers.map((header) => (
              <TableHead key={header.id}>
                {header.isPlaceholder ? null : (
                  <table.FlexRender header={header} />
                )}
              </TableHead>
            ))}
          </TableRow>
        ))}
      </TableHeader>
      <TableBody>
        {table.getRowModel().rows.length === 0 ? (
          <TableRow>
            <TableCell
              colSpan={columns.length}
              className="text-muted-foreground h-24 text-center"
            >
              {filtered
                ? 'Ninguna plantilla coincide con la búsqueda.'
                : 'Todavía no hay plantillas. Crea la primera.'}
            </TableCell>
          </TableRow>
        ) : (
          table.getRowModel().rows.map((row) => (
            <TableRow key={row.id}>
              {row.getAllCells().map((cell) => (
                <TableCell key={cell.id}>
                  <table.FlexRender cell={cell} />
                </TableCell>
              ))}
            </TableRow>
          ))
        )}
      </TableBody>
    </Table>
  )
}
