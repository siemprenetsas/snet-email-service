import { useForm } from '@tanstack/react-form'
import { UserPlus } from 'lucide-react'
import { useState } from 'react'
import { FieldErrors, FormAlert, TextField } from '@/components/form-fields'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
import { Label } from '@/components/ui/label'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select'
import { fieldErrors, toFormErrors } from '@/lib/form-errors'
import { useInviteMember } from '../hooks/members-queries'
import {
  TENANT_ROLES,
  type TenantRole,
  inviteMemberSchema,
  roleLabels,
} from '../schemas'

export function InviteMemberDialog() {
  const [open, setOpen] = useState(false)
  const invite = useInviteMember()

  const form = useForm({
    defaultValues: { email: '', role: 'Viewer' as TenantRole },
    validators: {
      onChange: inviteMemberSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await invite.mutateAsync({ data: value })
          setOpen(false)
          form.reset()
          return null
        } catch (error) {
          return toFormErrors(error, 'No pudimos enviar la invitación.')
        }
      },
    },
  })

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        setOpen(next)
        if (!next) form.reset()
      }}
    >
      <DialogTrigger asChild>
        <Button>
          <UserPlus aria-hidden />
          Invitar
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Invitar a un miembro</DialogTitle>
          <DialogDescription>
            Le enviaremos un enlace por correo. Vence en 7 días.
          </DialogDescription>
        </DialogHeader>
        <form
          noValidate
          className="grid gap-4"
          onSubmit={(event) => {
            event.preventDefault()
            void form.handleSubmit()
          }}
        >
          <form.Subscribe selector={(state) => state.errorMap.onSubmit}>
            {(error) => <FormAlert message={error} />}
          </form.Subscribe>
          <form.Field name="email">
            {(field) => (
              <TextField
                field={field}
                label="Correo"
                type="email"
                autoComplete="off"
              />
            )}
          </form.Field>
          <form.Field name="role">
            {(field) => (
              <div className="grid gap-2">
                <Label htmlFor={field.name}>Rol</Label>
                <Select
                  value={field.state.value}
                  onValueChange={(role) =>
                    field.handleChange(role as TenantRole)
                  }
                >
                  <SelectTrigger id={field.name} className="w-full">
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
                <FieldErrors errors={fieldErrors(field)} />
              </div>
            )}
          </form.Field>
          <DialogFooter>
            <form.Subscribe selector={(state) => state.isSubmitting}>
              {(isSubmitting) => (
                <Button type="submit" disabled={isSubmitting}>
                  {isSubmitting ? 'Enviando…' : 'Enviar invitación'}
                </Button>
              )}
            </form.Subscribe>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
