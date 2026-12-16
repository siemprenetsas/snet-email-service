import {
  Outlet,
  createFileRoute,
  redirect,
  useMatches,
} from '@tanstack/react-router'
import { AppSidebar } from '@/components/app-sidebar'
import { ThemeToggle } from '@/components/theme-toggle'
import { Separator } from '@/components/ui/separator'
import {
  SidebarInset,
  SidebarProvider,
  SidebarTrigger,
} from '@/components/ui/sidebar'
import {
  ImpersonationBanner,
  UserMenu,
  sessionQueryOptions,
} from '@/modules/identity'
import { cn } from '@/lib/utils'

// Layout de la app autenticada. Sin sesión lleva a /login (o a /setup en un despliegue nuevo); sin tenant
// activo, a elegir uno. Devuelve `auth` al contexto para las guardas de permiso de las rutas hijas.
export const Route = createFileRoute('/_app')({
  beforeLoad: async ({ context, location }) => {
    const auth = await context.queryClient.ensureQueryData(
      sessionQueryOptions(),
    )
    if (auth.setupRequired) throw redirect({ to: '/setup' })
    if (!auth.isAuthenticated) {
      throw redirect({ to: '/login', search: { redirect: location.href } })
    }
    const needsTenant =
      !auth.tenant && !auth.impersonation && !auth.user?.isPlatformAdmin
    if (needsTenant && location.pathname !== '/select-tenant') {
      throw redirect({
        to: '/select-tenant',
        search: { redirect: location.href },
      })
    }
    return { auth }
  },
  component: AppLayout,
})

function AppLayout() {
  const wide = useMatches({
    select: (matches) => matches.some((match) => match.staticData.wide),
  })

  return (
    <SidebarProvider>
      <AppSidebar />
      <SidebarInset>
        <ImpersonationBanner />
        <header className="flex h-14 shrink-0 items-center gap-2 border-b px-4">
          <SidebarTrigger aria-label="Mostrar u ocultar el menú" />
          <Separator orientation="vertical" className="h-4" />
          <div className="ml-auto flex items-center gap-1">
            <ThemeToggle />
            <UserMenu />
          </div>
        </header>
        <div
          className={cn(
            'mx-auto w-full flex-1 p-4 md:p-8',
            wide ? 'max-w-screen-2xl' : 'max-w-5xl',
          )}
        >
          <Outlet />
        </div>
      </SidebarInset>
    </SidebarProvider>
  )
}
