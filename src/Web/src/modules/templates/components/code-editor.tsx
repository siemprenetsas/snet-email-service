import { html } from '@codemirror/lang-html'
import { liquid } from '@codemirror/lang-liquid'
import type { Completion } from '@codemirror/autocomplete'
import CodeMirror, {
  EditorView,
  type Extension,
  type ReactCodeMirrorRef,
} from '@uiw/react-codemirror'
import { useTheme } from 'next-themes'
import { useImperativeHandle, useMemo, useRef, type Ref } from 'react'

export type CodeEditorHandle = {
  // Lleva el cursor a una posición (línea y columna desde 1) y la muestra.
  goTo: (line: number, column?: number) => void
  // Inserta texto en el cursor (reemplaza la selección).
  insert: (text: string) => void
}

export type CodeEditorLanguage = 'liquid-html' | 'liquid-text' | 'json'

// Variables del catálogo TemplateVariables del backend, para el autocompletado.
const variables: Completion[] = [
  { label: 'contact', type: 'variable', detail: 'Destinatario' },
  { label: 'tenant', type: 'variable', detail: 'Tu organización' },
  { label: 'unsubscribe_url', type: 'variable', detail: 'Enlace de baja' },
  { label: 'custom', type: 'variable', detail: 'Datos del envío' },
]

const members: Record<string, Completion[]> = {
  contact: [
    { label: 'email', type: 'property' },
    { label: 'first_name', type: 'property' },
    { label: 'last_name', type: 'property' },
  ],
  tenant: [{ label: 'name', type: 'property' }],
}

const completion = {
  variables,
  properties: (path: readonly string[]) =>
    path.length === 1 ? (members[path[0] ?? ''] ?? []) : [],
}

function languageFor(language: CodeEditorLanguage): Extension[] {
  switch (language) {
    case 'liquid-html':
      return [liquid({ base: html(), ...completion })]
    case 'liquid-text':
      return [liquid(completion)]
    default:
      return []
  }
}

// Editor de código (CodeMirror) para el HTML, el texto y los datos de ejemplo de una plantilla.
export function CodeEditor({
  value,
  onChange,
  onBlur,
  language,
  label,
  readOnly = false,
  invalid = false,
  ref,
}: {
  value: string
  onChange: (value: string) => void
  onBlur?: () => void
  language: CodeEditorLanguage
  label: string
  readOnly?: boolean
  invalid?: boolean
  ref?: Ref<CodeEditorHandle>
}) {
  const editor = useRef<ReactCodeMirrorRef>(null)
  const { resolvedTheme } = useTheme()
  const extensions = useMemo(
    () => [
      ...languageFor(language),
      EditorView.lineWrapping,
      EditorView.contentAttributes.of({
        'aria-label': label,
        'aria-invalid': String(invalid),
      }),
      EditorView.domEventHandlers({ blur: () => onBlur?.() }),
    ],
    [language, label, invalid, onBlur],
  )

  useImperativeHandle(
    ref,
    () => ({
      goTo(line, column = 1) {
        const view = editor.current?.view
        if (!view) return
        const target = view.state.doc.line(
          Math.min(Math.max(line, 1), view.state.doc.lines),
        )
        const position = Math.min(
          target.from + Math.max(column, 1) - 1,
          target.to,
        )
        view.dispatch({
          selection: { anchor: position },
          effects: EditorView.scrollIntoView(position, { y: 'center' }),
        })
        view.focus()
      },
      insert(text) {
        const view = editor.current?.view
        if (!view) return
        view.dispatch(view.state.replaceSelection(text))
        view.focus()
      },
    }),
    [],
  )

  return (
    <CodeMirror
      ref={editor}
      value={value}
      onChange={onChange}
      extensions={extensions}
      editable={!readOnly}
      readOnly={readOnly}
      theme={resolvedTheme === 'dark' ? 'dark' : 'light'}
      height="28rem"
      className="overflow-hidden rounded-md border text-sm"
      basicSetup={{ foldGutter: false, highlightActiveLine: !readOnly }}
    />
  )
}
