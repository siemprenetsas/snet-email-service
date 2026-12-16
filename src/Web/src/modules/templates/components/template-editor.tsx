import { useForm, useStore } from '@tanstack/react-form'
import { useSuspenseQuery } from '@tanstack/react-query'
import { useBlocker } from '@tanstack/react-router'
import { Archive, ArchiveRestore, Save, Send, Undo2 } from 'lucide-react'
import { useEffect, useRef } from 'react'
import { toast } from 'sonner'
import type {
  GetTemplateResponse,
  ListTemplateAssetsItem,
  TemplateDiagnostic,
} from '@/api/generated/model'
import { ConfirmAction } from '@/components/confirm-action'
import { FieldErrors, FormAlert, TextField } from '@/components/form-fields'
import { PageHeader } from '@/components/page-header'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/components/ui/alert-dialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { fieldErrors, toFormErrors } from '@/lib/form-errors'
import { Permissions } from '@/lib/permissions'
import { usePermission } from '@/modules/identity'
import {
  isStaleTemplate,
  templateQueryOptions,
  useArchiveTemplate,
  useDiscardDraft,
  usePublishTemplate,
  useSaveTemplate,
  useUnarchiveTemplate,
} from '../hooks/templates-queries'
import {
  useSavedPreview,
  useSourcePreview,
} from '../hooks/use-template-preview'
import {
  templateEditorSchema,
  type TemplateEditorPart,
  type TemplateEditorValues,
} from '../schemas'
import { imageTag } from '../image-tag'
import { AssetPicker } from './asset-picker'
import { CodeEditor, type CodeEditorHandle } from './code-editor'
import { DiagnosticsList } from './diagnostics-list'
import { TemplatePreview, type PreviewDevice } from './template-preview'
import { VersionHistory } from './version-history'

const STALE_MESSAGE =
  'Otra persona guardó cambios en esta plantilla. Recarga para ver la versión actual; tus cambios sin guardar se perderán.'

// Contenido editable: el borrador o, si no hay, la versión publicada (guardar crea el borrador n+1).
function toEditorValues(template: GetTemplateResponse): TemplateEditorValues {
  const version = template.draft ?? template.published
  return {
    name: template.name,
    description: template.description ?? '',
    subject: version?.subject ?? '',
    html: version?.html ?? '',
    text: version?.text ?? '',
    sampleData: version?.sampleData ?? '',
  }
}

function partOf(
  diagnostic: TemplateDiagnostic,
): TemplateEditorPart | 'subject' {
  switch (diagnostic.part) {
    case 'Subject':
      return 'subject'
    case 'Text':
      return 'text'
    case 'SampleData':
      return 'sampleData'
    default:
      return 'html'
  }
}

// Editor de una plantilla: datos, contenido Liquid, vista previa en vivo, diagnósticos, publicación e historial.
// Sin templates.write (o archivada) se muestra en solo lectura con la vista previa de lo guardado.
export function TemplateEditor({
  templateId,
  part = 'html',
  device = 'desktop',
  onPartChange,
  onDeviceChange,
}: {
  templateId: string
  part?: TemplateEditorPart
  device?: PreviewDevice
  onPartChange: (part: TemplateEditorPart) => void
  onDeviceChange: (device: PreviewDevice) => void
}) {
  const { data: template, refetch } = useSuspenseQuery(
    templateQueryOptions(templateId),
  )
  const canWrite = usePermission(Permissions.templatesWrite)
  const archived = template.status === 'Archived'
  const editable = canWrite && !archived
  const save = useSaveTemplate()
  const publish = usePublishTemplate()
  const discard = useDiscardDraft()
  const archive = useArchiveTemplate()
  const unarchive = useUnarchiveTemplate()
  // La revisión vigente se lee al enviar (no durante el render).
  const revision = useRef(template.revision)
  useEffect(() => {
    revision.current = template.revision
  }, [template.revision])
  const subjectInput = useRef<HTMLInputElement>(null)
  const htmlEditor = useRef<CodeEditorHandle>(null)
  const textEditor = useRef<CodeEditorHandle>(null)
  const sampleEditor = useRef<CodeEditorHandle>(null)
  const editors = {
    html: htmlEditor,
    text: textEditor,
    sampleData: sampleEditor,
  }

  const form = useForm({
    defaultValues: toEditorValues(template),
    validators: {
      onChange: templateEditorSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await save.mutateAsync({
            id: templateId,
            data: {
              revision: revision.current,
              name: value.name,
              description: value.description.trim() || null,
              subject: value.subject,
              html: value.html,
              text: value.text.length > 0 ? value.text : null,
              sampleData:
                value.sampleData.trim().length > 0 ? value.sampleData : null,
            },
          })
          form.reset(value)
          return null
        } catch (error) {
          if (isStaleTemplate(error)) {
            toast.error('Otra persona guardó cambios en esta plantilla.', {
              action: { label: 'Recargar', onClick: () => void reload() },
            })
            return { form: STALE_MESSAGE, fields: {} }
          }
          return toFormErrors(error, 'No pudimos guardar la plantilla.')
        }
      },
    },
  })

  const values = useStore(form.store, (state) => state.values)
  const dirty = useStore(form.store, (state) => state.isDirty)

  // Lo que cambie en el servidor (publicar, descartar, restaurar, otra pestaña) se carga si no hay cambios locales.
  useEffect(() => {
    if (!form.state.isDirty) form.reset(toEditorValues(template))
  }, [template, form])

  async function reload() {
    const { data } = await refetch()
    if (data) form.reset(toEditorValues(data))
  }

  const blocker = useBlocker({
    shouldBlockFn: ({ current, next }) =>
      current.pathname !== next.pathname &&
      form.state.isDirty &&
      !form.state.isSubmitting,
    enableBeforeUnload: () => form.state.isDirty,
    withResolver: true,
  })

  const source = useSourcePreview(
    {
      subject: values.subject,
      html: values.html,
      text: values.text,
      sampleData: values.sampleData,
    },
    editable,
  )
  const saved = useSavedPreview(templateId, undefined, !editable)
  const preview = editable ? source.data : saved.data

  function jumpTo(diagnostic: TemplateDiagnostic) {
    const target = partOf(diagnostic)
    if (target === 'subject') {
      subjectInput.current?.focus()
      return
    }
    onPartChange(target)
    requestAnimationFrame(() =>
      editors[target].current?.goTo(
        diagnostic.line ?? 1,
        diagnostic.column ?? 1,
      ),
    )
  }

  function insertImage(asset: ListTemplateAssetsItem) {
    onPartChange('html')
    requestAnimationFrame(() => htmlEditor.current?.insert(imageTag(asset)))
  }

  const { draft, published } = template

  return (
    <form
      noValidate
      className="grid gap-6"
      onSubmit={(event) => {
        event.preventDefault()
        void form.handleSubmit()
      }}
    >
      <PageHeader
        title={template.name}
        description={[
          archived ? 'Archivada' : null,
          published ? `Publicada v${published.number}` : 'Sin publicar',
          draft && published ? `borrador v${draft.number}` : null,
        ]
          .filter(Boolean)
          .join(' · ')}
        actions={
          <>
            <VersionHistory
              templateId={templateId}
              revision={template.revision}
              canRestore={editable}
              onRestored={() => void reload()}
            />
            {editable && (
              <>
                <form.Subscribe selector={(state) => state.isSubmitting}>
                  {(isSubmitting) => (
                    <Button
                      type="submit"
                      variant="outline"
                      disabled={isSubmitting || !dirty}
                    >
                      <Save aria-hidden />
                      {isSubmitting ? 'Guardando…' : 'Guardar'}
                    </Button>
                  )}
                </form.Subscribe>
                <ConfirmAction
                  variant="default"
                  trigger={
                    <Button
                      type="button"
                      disabled={!draft || dirty || publish.isPending}
                    >
                      <Send aria-hidden />
                      Publicar
                    </Button>
                  }
                  title={`Publicar la versión ${draft?.number ?? ''}`}
                  description="Los envíos nuevos usarán esta versión. Las versiones anteriores quedan en el historial."
                  confirmLabel="Publicar"
                  onConfirm={() =>
                    publish.mutate({
                      id: templateId,
                      data: { revision: template.revision },
                    })
                  }
                />
              </>
            )}
          </>
        }
      />

      {archived && (
        <Alert>
          <Archive aria-hidden />
          <AlertTitle>Plantilla archivada</AlertTitle>
          <AlertDescription className="flex flex-wrap items-center gap-3">
            No se puede editar ni usar en envíos nuevos.
            {canWrite && (
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={unarchive.isPending}
                onClick={() => unarchive.mutate({ id: templateId })}
              >
                <ArchiveRestore aria-hidden />
                Reactivar
              </Button>
            )}
          </AlertDescription>
        </Alert>
      )}
      {!canWrite && (
        <p className="text-muted-foreground text-sm">
          Tienes acceso de solo lectura a las plantillas.
        </p>
      )}
      {editable && dirty && (
        <p className="text-muted-foreground text-sm" role="status">
          Tienes cambios sin guardar. Guarda antes de publicar.
        </p>
      )}

      <form.Subscribe selector={(state) => state.errorMap.onSubmit}>
        {(error) => (
          <div className="grid gap-2">
            <FormAlert message={error} />
            {error === STALE_MESSAGE && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="w-fit"
                onClick={() => void reload()}
              >
                Recargar
              </Button>
            )}
          </div>
        )}
      </form.Subscribe>

      <div className="grid gap-6 xl:grid-cols-2">
        <div className="grid content-start gap-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <form.Field name="name">
              {(field) => (
                <TextField field={field} label="Nombre" autoComplete="off" />
              )}
            </form.Field>
            <form.Field name="description">
              {(field) => (
                <TextField
                  field={field}
                  label="Descripción"
                  autoComplete="off"
                />
              )}
            </form.Field>
          </div>
          <form.Field name="subject">
            {(field) => {
              const errors = fieldErrors(field)
              return (
                <div className="grid gap-2">
                  <Label htmlFor="subject">Asunto</Label>
                  <Input
                    ref={subjectInput}
                    id="subject"
                    value={field.state.value}
                    readOnly={!editable}
                    aria-invalid={errors.length > 0}
                    onBlur={field.handleBlur}
                    onChange={(event) => field.handleChange(event.target.value)}
                  />
                  <FieldErrors errors={errors} />
                </div>
              )
            }}
          </form.Field>
          <Tabs
            value={part}
            onValueChange={(value) => onPartChange(value as TemplateEditorPart)}
          >
            <div className="flex flex-wrap items-center justify-between gap-2">
              <TabsList>
                <TabsTrigger value="html">HTML</TabsTrigger>
                <TabsTrigger value="text">Texto</TabsTrigger>
                <TabsTrigger value="sampleData">Datos de ejemplo</TabsTrigger>
              </TabsList>
              {editable && <AssetPicker onInsert={insertImage} />}
            </div>
            <TabsContent
              value="html"
              forceMount
              className="data-[state=inactive]:hidden"
            >
              <form.Field name="html">
                {(field) => (
                  <div className="grid gap-2">
                    <CodeEditor
                      ref={htmlEditor}
                      value={field.state.value}
                      onChange={field.handleChange}
                      onBlur={field.handleBlur}
                      language="liquid-html"
                      label="HTML"
                      readOnly={!editable}
                      invalid={fieldErrors(field).length > 0}
                    />
                    <FieldErrors errors={fieldErrors(field)} />
                  </div>
                )}
              </form.Field>
            </TabsContent>
            <TabsContent
              value="text"
              forceMount
              className="data-[state=inactive]:hidden"
            >
              <form.Field name="text">
                {(field) => (
                  <div className="grid gap-2">
                    <CodeEditor
                      ref={textEditor}
                      value={field.state.value}
                      onChange={field.handleChange}
                      onBlur={field.handleBlur}
                      language="liquid-text"
                      label="Texto"
                      readOnly={!editable}
                      invalid={fieldErrors(field).length > 0}
                    />
                    <p className="text-muted-foreground text-sm">
                      Versión en texto plano para clientes sin HTML. Si la dejas
                      vacía, el correo solo lleva HTML.
                    </p>
                    <FieldErrors errors={fieldErrors(field)} />
                  </div>
                )}
              </form.Field>
            </TabsContent>
            <TabsContent
              value="sampleData"
              forceMount
              className="data-[state=inactive]:hidden"
            >
              <form.Field name="sampleData">
                {(field) => (
                  <div className="grid gap-2">
                    <CodeEditor
                      ref={sampleEditor}
                      value={field.state.value}
                      onChange={field.handleChange}
                      onBlur={field.handleBlur}
                      language="json"
                      label="Datos de ejemplo"
                      readOnly={!editable}
                      invalid={fieldErrors(field).length > 0}
                    />
                    <p className="text-muted-foreground text-sm">
                      Objeto JSON con los datos de la vista previa, por ejemplo{' '}
                      {'{ "custom": { "order_id": "A-1" } }'}.
                    </p>
                    <FieldErrors errors={fieldErrors(field)} />
                  </div>
                )}
              </form.Field>
            </TabsContent>
          </Tabs>
          {editable && (
            <div className="flex flex-wrap gap-2">
              {draft && published && (
                <ConfirmAction
                  trigger={
                    <Button type="button" variant="ghost" size="sm">
                      <Undo2 aria-hidden />
                      Descartar borrador
                    </Button>
                  }
                  title="Descartar el borrador"
                  description={`Se pierden los cambios del borrador v${draft.number} y la plantilla vuelve a la versión publicada v${published.number}.`}
                  confirmLabel="Descartar"
                  onConfirm={() =>
                    discard.mutate(
                      {
                        id: templateId,
                        params: { revision: template.revision },
                      },
                      { onSuccess: () => void reload() },
                    )
                  }
                />
              )}
              <ConfirmAction
                trigger={
                  <Button type="button" variant="ghost" size="sm">
                    <Archive aria-hidden />
                    Archivar
                  </Button>
                }
                title="Archivar la plantilla"
                description="Deja de aparecer en el listado y no se puede usar en envíos nuevos. Puedes reactivarla cuando quieras."
                confirmLabel="Archivar"
                onConfirm={() => archive.mutate({ id: templateId })}
              />
            </div>
          )}
        </div>

        <div className="grid content-start gap-6">
          <TemplatePreview
            preview={preview}
            loading={editable ? source.isPending : saved.isPending}
            device={device}
            onDeviceChange={onDeviceChange}
          />
          <section aria-labelledby="diagnostics-title" className="grid gap-2">
            <div className="flex items-center gap-2">
              <h2 id="diagnostics-title" className="font-medium">
                Revisión
              </h2>
              {preview && preview.diagnostics.length > 0 && (
                <Badge variant="secondary">{preview.diagnostics.length}</Badge>
              )}
            </div>
            <DiagnosticsList
              diagnostics={preview?.diagnostics ?? []}
              onSelect={jumpTo}
            />
          </section>
        </div>
      </div>

      <AlertDialog open={blocker.status === 'blocked'}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Tienes cambios sin guardar</AlertDialogTitle>
            <AlertDialogDescription>
              Si sales ahora, se pierden los cambios de esta plantilla.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel onClick={() => blocker.reset?.()}>
              Seguir editando
            </AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={() => blocker.proceed?.()}
            >
              Salir sin guardar
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </form>
  )
}
