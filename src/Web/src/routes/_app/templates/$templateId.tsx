import { createFileRoute } from '@tanstack/react-router'
import { Permissions, requirePermission } from '@/lib/permissions'
import {
  TemplateEditor,
  templateEditorSearchSchema,
  templateQueryOptions,
} from '@/modules/templates'

export const Route = createFileRoute('/_app/templates/$templateId')({
  validateSearch: templateEditorSearchSchema,
  beforeLoad: ({ context }) =>
    requirePermission(context, Permissions.templatesRead),
  loader: ({ context, params }) =>
    context.queryClient.ensureQueryData(
      templateQueryOptions(params.templateId),
    ),
  staticData: { wide: true },
  component: TemplatePage,
})

function TemplatePage() {
  const { templateId } = Route.useParams()
  const { part, device } = Route.useSearch()
  const navigate = Route.useNavigate()

  return (
    <TemplateEditor
      key={templateId}
      templateId={templateId}
      part={part}
      device={device}
      onPartChange={(next) =>
        void navigate({
          search: (prev) => ({
            ...prev,
            part: next === 'html' ? undefined : next,
          }),
          replace: true,
        })
      }
      onDeviceChange={(next) =>
        void navigate({
          search: (prev) => ({
            ...prev,
            device: next === 'desktop' ? undefined : next,
          }),
          replace: true,
        })
      }
    />
  )
}
