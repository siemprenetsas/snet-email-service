// Mutator de Orval: todo request a la API pasa por aquí (ver skill `data-fetching`).

export type ProblemDetails = {
  type?: string
  title?: string
  status?: number
  detail?: string
  code?: string
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly status: number
  readonly title: string
  readonly detail: string | undefined
  // Código estable del error (extensión `code` del ProblemDetails), por ejemplo "templates.template.stale".
  readonly code: string | undefined
  readonly errors: Record<string, string[]>

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? `Error ${status}`)
    this.name = 'ApiError'
    this.status = status
    this.title = problem.title ?? `Error ${status}`
    this.detail = problem.detail
    this.code = problem.code
    this.errors = problem.errors ?? {}
  }
}

export async function customFetch<T>(
  url: string,
  options?: RequestInit,
): Promise<T> {
  const response = await fetch(url, { ...options, credentials: 'include' })

  // Sesión vencida en una pantalla privada: al login, volviendo luego a donde estaba. En las pantallas sin
  // sesión el 401 es una respuesta esperada (credenciales incorrectas) y lo maneja el formulario.
  if (response.status === 401 && !isPublicPath(window.location.pathname)) {
    const redirect = encodeURIComponent(
      window.location.pathname + window.location.search,
    )
    window.location.assign(`/login?redirect=${redirect}`)
  }

  if (!response.ok) {
    throw new ApiError(response.status, await readProblem(response))
  }

  // 202 Accepted y otros éxitos sin cuerpo (no solo 204/205) devuelven undefined.
  const body = await response.text()
  return (body.length > 0 ? JSON.parse(body) : undefined) as T
}

const publicPaths = [
  '/login',
  '/setup',
  '/forgot-password',
  '/reset-password',
  '/invitations/',
]

function isPublicPath(pathname: string): boolean {
  return publicPaths.some(
    (path) => pathname === path || pathname.startsWith(path),
  )
}

async function readProblem(response: Response): Promise<ProblemDetails> {
  try {
    return (await response.json()) as ProblemDetails
  } catch {
    return { status: response.status, title: response.statusText }
  }
}

// Convierte los errores de validación (400) al formato de TanStack Form (skill `forms`).
export function toFieldErrors(error: ApiError): {
  form?: string
  fields: Record<string, string>
} {
  const fields: Record<string, string> = {}
  for (const [key, messages] of Object.entries(error.errors)) {
    const [first] = messages
    if (first) fields[toCamelCase(key)] = first
  }
  return { form: error.detail, fields }
}

function toCamelCase(key: string): string {
  return key.length === 0 ? key : key.charAt(0).toLowerCase() + key.slice(1)
}
