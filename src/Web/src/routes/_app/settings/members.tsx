import { useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { PageHeader } from '@/components/page-header'
import { Permissions, requirePermission } from '@/lib/permissions'
import {
  Can,
  InvitationsTable,
  InviteMemberDialog,
  MembersTable,
  invitationsQueryOptions,
  membersQueryOptions,
} from '@/modules/identity'

export const Route = createFileRoute('/_app/settings/members')({
  beforeLoad: ({ context }) =>
    requirePermission(context, Permissions.membersRead),
  loader: ({ context }) =>
    Promise.all([
      context.queryClient.ensureQueryData(membersQueryOptions()),
      context.queryClient.ensureQueryData(invitationsQueryOptions()),
    ]),
  component: MembersPage,
})

function MembersPage() {
  const { data: members } = useSuspenseQuery(membersQueryOptions())
  const { data: invitations } = useSuspenseQuery(invitationsQueryOptions())

  return (
    <div className="space-y-8">
      <PageHeader
        title="Miembros"
        description="Personas con acceso a este tenant y su rol."
        actions={
          <Can permission={Permissions.membersInvite}>
            <InviteMemberDialog />
          </Can>
        }
      />
      <MembersTable members={members} />
      <section className="space-y-3">
        <h2 className="text-lg font-semibold">Invitaciones</h2>
        <InvitationsTable invitations={invitations} />
      </section>
    </div>
  )
}
