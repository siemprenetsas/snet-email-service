import {
  createColumnHelper,
  tableFeatures,
  useTable,
} from '@tanstack/react-table'
import { Trash2 } from 'lucide-react'
import type { ListMembersItem } from '@/api/generated/model'
import { ConfirmAction } from '@/components/confirm-action'
import { Button } from '@/components/ui/button'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select'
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
import { useSession } from '../hooks/session'
import { useChangeMemberRole, useRemoveMember } from '../hooks/members-queries'
import { TENANT_ROLES, roleLabels } from '../schemas'
import { usePermission } from '../hooks/use-permission'

const features = tableFeatures({})
const helper = createColumnHelper<typeof features, ListMembersItem>()

export function MembersTable({ members }: { members: ListMembersItem[] }) {
  const canManage = usePermission(Permissions.membersManage)
  const currentUserId = useSession().user?.id
  const changeRole = useChangeMemberRole()
  const removeMember = useRemoveMember()

  const columns = helper.columns([
    helper.accessor('displayName', {
      header: 'Nombre',
      cell: (info) => (
        <div>
          <p className="font-medium">
            {info.getValue()}
            {info.row.original.userId === currentUserId && (
              <span className="text-muted-foreground font-normal"> (tú)</span>
            )}
          </p>
          <p className="text-muted-foreground text-sm">
            {info.row.original.email}
          </p>
        </div>
      ),
    }),
    helper.accessor('role', {
      header: 'Rol',
      cell: (info) =>
        canManage ? (
          <Select
            value={info.getValue()}
            disabled={changeRole.isPending}
            onValueChange={(role) =>
              changeRole.mutate({
                membershipId: info.row.original.membershipId,
                data: { role },
              })
            }
          >
            <SelectTrigger
              size="sm"
              aria-label={`Rol de ${info.row.original.displayName}`}
            >
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {TENANT_ROLES.map((role) => (
                <SelectItem key={role} value={role}>
                  {roleLabels[role]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        ) : (
          (roleLabels[info.getValue()] ?? info.getValue())
        ),
    }),
    helper.accessor('joinedAt', {
      header: 'Desde',
      cell: (info) => formatDate(info.getValue()),
    }),
    helper.display({
      id: 'actions',
      header: () => <span className="sr-only">Acciones</span>,
      cell: (info) =>
        canManage && (
          <ConfirmAction
            title="¿Quitar a este miembro?"
            description={`${info.row.original.displayName} perderá el acceso al tenant. Podrás invitarle de nuevo.`}
            confirmLabel="Quitar"
            onConfirm={() =>
              removeMember.mutate({
                membershipId: info.row.original.membershipId,
              })
            }
            trigger={
              <Button
                variant="ghost"
                size="icon"
                aria-label={`Quitar a ${info.row.original.displayName}`}
              >
                <Trash2 aria-hidden />
              </Button>
            }
          />
        ),
    }),
  ])

  const table = useTable({
    features,
    columns,
    data: members,
    getRowId: (row) => row.membershipId,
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
        {table.getRowModel().rows.map((row) => (
          <TableRow key={row.id}>
            {row.getAllCells().map((cell) => (
              <TableCell key={cell.id}>
                <table.FlexRender cell={cell} />
              </TableCell>
            ))}
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}
