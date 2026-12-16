import { createFileRoute } from '@tanstack/react-router'
import { getListApiKeysSuspenseQueryOptions } from '@/api/generated/identity/identity'
import { Permissions, requirePermission } from '@/lib/permissions'
import { ApiKeysPage } from '@/modules/identity'

export const Route = createFileRoute('/_app/settings/api-keys')({
  beforeLoad: ({ context }) =>
    requirePermission(context, Permissions.apiKeysManage),
  loader: ({ context }) =>
    context.queryClient.ensureQueryData(getListApiKeysSuspenseQueryOptions()),
  component: ApiKeysPage,
})
