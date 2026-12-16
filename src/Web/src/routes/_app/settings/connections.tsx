import { createFileRoute } from '@tanstack/react-router'
import { getListAuthorizedConnectionsSuspenseQueryOptions } from '@/api/generated/identity/identity'
import { Permissions, requirePermission } from '@/lib/permissions'
import { ConnectionsPage } from '@/modules/identity'

export const Route = createFileRoute('/_app/settings/connections')({
  beforeLoad: ({ context }) =>
    requirePermission(context, Permissions.connectionsManage),
  loader: ({ context }) =>
    context.queryClient.ensureQueryData(
      getListAuthorizedConnectionsSuspenseQueryOptions(),
    ),
  component: ConnectionsPage,
})
