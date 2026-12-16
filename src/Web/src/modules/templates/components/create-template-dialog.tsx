import { useForm } from '@tanstack/react-form'
import { useNavigate } from '@tanstack/react-router'
import { Plus } from 'lucide-react'
import { useState } from 'react'
import { FormAlert, TextField } from '@/components/form-fields'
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
import { toFormErrors } from '@/lib/form-errors'
import { useCreateTemplate } from '../hooks/templates-queries'
import { createTemplateSchema, starterContent } from '../schemas'

// Crea la plantilla con un contenido inicial (borrador v1) y abre el editor.
export function CreateTemplateDialog() {
  const [open, setOpen] = useState(false)
  const navigate = useNavigate()
  const createTemplate = useCreateTemplate()

  const form = useForm({
    defaultValues: { name: '', description: '' },
    validators: {
      onChange: createTemplateSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          const created = await createTemplate.mutateAsync({
            data: {
              name: value.name,
              description: value.description || null,
              ...starterContent,
            },
          })
          setOpen(false)
          form.reset()
          await navigate({
            to: '/templates/$templateId',
            params: { templateId: created.id },
          })
          return null
        } catch (error) {
          return toFormErrors(error, 'No pudimos crear la plantilla.')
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
          Crear plantilla
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Crear plantilla</DialogTitle>
          <DialogDescription>
            Empieza con un contenido de ejemplo que ya incluye el enlace para
            cancelar la suscripción.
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
          <form.Field name="description">
            {(field) => (
              <TextField
                field={field}
                label="Descripción (opcional)"
                autoComplete="off"
              />
            )}
          </form.Field>
          <DialogFooter>
            <form.Subscribe selector={(state) => state.isSubmitting}>
              {(isSubmitting) => (
                <Button type="submit" disabled={isSubmitting}>
                  {isSubmitting ? 'Creando…' : 'Crear y editar'}
                </Button>
              )}
            </form.Subscribe>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
