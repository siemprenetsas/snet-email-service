import {
  createColumnHelper,
  tableFeatures,
  useTable,
} from '@tanstack/react-table'
import type { ListTenantsItem } from '@/api/generated/model'
import { Badge } from '@/components/ui/badge'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { formatDate } from '@/lib/format'

const features = tableFeatures({})
const helper = createColumnHelper<typeof features, ListTenantsItem>()
const columns = helper.columns([
  helper.accessor('name', { header: 'Nombre' }),
  helper.accessor('planName', { header: 'Plan' }),
  helper.accessor('status', {
    header: 'Estado',
    cell: (info) =>
      info.getValue() === 'Active' ? (
        <Badge variant="secondary">Activo</Badge>
      ) : (
        <Badge variant="destructive">Suspendido</Badge>
      ),
  }),
  helper.accessor('createdAt', {
    header: 'Creado',
    cell: (info) => formatDate(info.getValue()),
  }),
])

export function TenantsTable({ tenants }: { tenants: ListTenantsItem[] }) {
  const table = useTable({
    features,
    columns,
    data: tenants,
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
              Todavía no hay tenants. Crea el primero.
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
