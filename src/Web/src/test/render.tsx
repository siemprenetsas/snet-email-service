import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  RouterProvider,
  createMemoryHistory,
  createRootRoute,
  createRouter,
} from '@tanstack/react-router'
import { render, type RenderOptions } from '@testing-library/react'
import type { ReactElement, ReactNode } from 'react'
import { getGetSessionQueryKey } from '@/api/generated/identity/identity'
import type { SessionResponse } from '@/api/generated/model'

// QueryClient nuevo por test y sin reintentos, para resultados deterministas.
function createTestQueryClient(session?: SessionResponse) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  })
  if (session) queryClient.setQueryData(getGetSessionQueryKey(), session)
  return queryClient
}

export function renderWithProviders(
  ui: ReactElement,
  options?: RenderOptions & { session?: SessionResponse },
) {
  const queryClient = createTestQueryClient(options?.session)

  function Wrapper({ children }: { children: ReactNode }) {
    return (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    )
  }

  return { queryClient, ...render(ui, { wrapper: Wrapper, ...options }) }
}

// Para componentes que usan Link, useNavigate o useRouter: los monta como la ruta raíz de un router en memoria.
export function renderWithRouter(
  ui: ReactElement,
  options?: { session?: SessionResponse; path?: string },
) {
  const queryClient = createTestQueryClient(options?.session)
  const rootRoute = createRootRoute({ component: () => ui })
  const router = createRouter({
    routeTree: rootRoute,
    history: createMemoryHistory({ initialEntries: [options?.path ?? '/'] }),
    context: { queryClient },
  })

  const result = render(
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
  return { queryClient, router, ...result }
}
