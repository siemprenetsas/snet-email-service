import { useForm } from '@tanstack/react-form'
import { useSuspenseQuery } from '@tanstack/react-query'
import { Plus } from 'lucide-react'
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
import { formatNumber } from '@/lib/format'
import { plansQueryOptions, useCreateTenant } from '../hooks/tenants-queries'
import { createTenantSchema } from '../schemas'

// Alta de un tenant: el backend crea la invitación de su primer Admin y la envía por correo.
export function CreateTenantDialog() {
  const [open, setOpen] = useState(false)
  const { data: plans } = useSuspenseQuery(plansQueryOptions())
  const createTenant = useCreateTenant()

  const form = useForm({
    defaultValues: { name: '', planId: plans[0]?.id ?? '', adminEmail: '' },
    validators: {
      onChange: createTenantSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await createTenant.mutateAsync({ data: value })
          setOpen(false)
          form.reset()
          return null
        } catch (error) {
          return toFormErrors(error, 'No pudimos crear el tenant.')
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
          <Plus aria-hidden />
          Crear tenant
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Crear tenant</DialogTitle>
          <DialogDescription>
            Invitaremos por correo a su primer administrador.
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
          <form.Field name="name">
            {(field) => (
              <TextField field={field} label="Nombre" autoComplete="off" />
            )}
          </form.Field>
          <form.Field name="planId">
            {(field) => (
              <div className="grid gap-2">
                <Label htmlFor={field.name}>Plan</Label>
                <Select
                  value={field.state.value}
                  onValueChange={field.handleChange}
                >
                  <SelectTrigger id={field.name} className="w-full">
                    <SelectValue placeholder="Elige un plan" />
                  </SelectTrigger>
                  <SelectContent>
                    {plans.map((plan) => (
                      <SelectItem key={plan.id} value={plan.id}>
                        {plan.name} · {formatNumber(plan.monthlyEmailQuota)}{' '}
                        correos/mes
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                <FieldErrors errors={fieldErrors(field)} />
              </div>
            )}
          </form.Field>
          <form.Field name="adminEmail">
            {(field) => (
              <TextField
                field={field}
                label="Correo del administrador"
                type="email"
                autoComplete="off"
              />
            )}
          </form.Field>
          <DialogFooter>
            <form.Subscribe selector={(state) => state.isSubmitting}>
              {(isSubmitting) => (
                <Button type="submit" disabled={isSubmitting}>
                  {isSubmitting ? 'Creando…' : 'Crear e invitar'}
                </Button>
              )}
            </form.Subscribe>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
