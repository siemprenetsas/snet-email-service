import {
  createColumnHelper,
  tableFeatures,
  useTable,
} from '@tanstack/react-table'
import type { ListInvitationsItem } from '@/api/generated/model'
import { ConfirmAction } from '@/components/confirm-action'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { formatDate } from '@/lib/format'
import { Permissions } from '@/lib/permissions'
import { useRevokeInvitation } from '../hooks/members-queries'
import { roleLabels } from '../schemas'
import { usePermission } from '../hooks/use-permission'

const statusBadges: Record<
  string,
  {
    label: string
    variant: 'default' | 'secondary' | 'outline' | 'destructive'
  }
> = {
  Pending: { label: 'Pendiente', variant: 'secondary' },
  Accepted: { label: 'Aceptada', variant: 'outline' },
  Revoked: { label: 'Revocada', variant: 'destructive' },
  Expired: { label: 'Vencida', variant: 'outline' },
}

const features = tableFeatures({})
const helper = createColumnHelper<typeof features, ListInvitationsItem>()

export function InvitationsTable({
  invitations,
}: {
  invitations: ListInvitationsItem[]
}) {
  const canInvite = usePermission(Permissions.membersInvite)
  const revoke = useRevokeInvitation()

  const columns = helper.columns([
    helper.accessor('email', { header: 'Correo' }),
    helper.accessor('role', {
      header: 'Rol',
      cell: (info) => roleLabels[info.getValue()] ?? info.getValue(),
    }),
    helper.accessor('status', {
      header: 'Estado',
      cell: (info) => {
        const badge = statusBadges[info.getValue()] ?? {
          label: info.getValue(),
          variant: 'outline' as const,
        }
        return <Badge variant={badge.variant}>{badge.label}</Badge>
      },
    }),
    helper.accessor('expiresAt', {
      header: 'Vence',
      cell: (info) => formatDate(info.getValue()),
    }),
    helper.display({
      id: 'actions',
      header: () => <span className="sr-only">Acciones</span>,
      cell: (info) =>
        canInvite &&
        info.row.original.status === 'Pending' && (
          <ConfirmAction
            title="¿Revocar la invitación?"
            description={`El enlace enviado a ${info.row.original.email} dejará de funcionar.`}
            confirmLabel="Revocar"
            onConfirm={() =>
              revoke.mutate({ invitationId: info.row.original.id })
            }
            trigger={
              <Button
                variant="ghost"
                size="sm"
                aria-label={`Revocar la invitación de ${info.row.original.email}`}
              >
                Revocar
              </Button>
            }
          />
        ),
    }),
  ])

  const table = useTable({
    features,
    columns,
    data: invitations,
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
              No hay invitaciones.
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
