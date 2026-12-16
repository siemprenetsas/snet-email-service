import { useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import {
  getGetSessionQueryKey,
  getListInvitationsQueryKey,
  getListInvitationsSuspenseQueryOptions,
  getListMembersQueryKey,
  getListMembersSuspenseQueryOptions,
  useChangeMemberRole as useChangeMemberRoleMutation,
  useInviteMember as useInviteMemberMutation,
  useRemoveMember as useRemoveMemberMutation,
  useRevokeInvitation as useRevokeInvitationMutation,
} from '@/api/generated/identity/identity'
import { errorMessage } from '@/lib/form-errors'

export const membersQueryOptions = () => getListMembersSuspenseQueryOptions()
export const invitationsQueryOptions = () =>
  getListInvitationsSuspenseQueryOptions()

export function useChangeMemberRole() {
  const queryClient = useQueryClient()
  return useChangeMemberRoleMutation({
    mutation: {
      onSuccess: async () => {
        // Si cambió el propio rol, la sesión también cambia.
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: getListMembersQueryKey() }),
          queryClient.invalidateQueries({ queryKey: getGetSessionQueryKey() }),
        ])
        toast.success('Rol actualizado')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos cambiar el rol.')),
    },
  })
}

export function useRemoveMember() {
  const queryClient = useQueryClient()
  return useRemoveMemberMutation({
    mutation: {
      onSuccess: async () => {
        await queryClient.invalidateQueries({
          queryKey: getListMembersQueryKey(),
        })
        toast.success('Miembro quitado del tenant')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos quitar al miembro.')),
    },
  })
}

export function useInviteMember() {
  const queryClient = useQueryClient()
  return useInviteMemberMutation({
    mutation: {
      onSuccess: async () => {
        await queryClient.invalidateQueries({
          queryKey: getListInvitationsQueryKey(),
        })
        toast.success('Invitación enviada')
      },
    },
  })
}

export function useRevokeInvitation() {
  const queryClient = useQueryClient()
  return useRevokeInvitationMutation({
    mutation: {
      onSuccess: async () => {
        await queryClient.invalidateQueries({
          queryKey: getListInvitationsQueryKey(),
        })
        toast.success('Invitación revocada')
      },
      onError: (error) =>
        toast.error(errorMessage(error, 'No pudimos revocar la invitación.')),
    },
  })
}
