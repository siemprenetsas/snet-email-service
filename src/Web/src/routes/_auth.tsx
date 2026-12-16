import { Outlet, createFileRoute } from '@tanstack/react-router'
import { Mail } from 'lucide-react'
import { ThemeToggle } from '@/components/theme-toggle'

// Layout de las pantallas sin sesión: setup, login, recuperación de contraseña e invitaciones.
export const Route = createFileRoute('/_auth')({
  component: AuthLayout,
})

function AuthLayout() {
  return (
    <div className="bg-muted/40 flex min-h-svh flex-col">
      <header className="flex items-center justify-between p-4">
        <span className="flex items-center gap-2 font-semibold">
          <Mail className="size-5" aria-hidden />
          Email
        </span>
        <ThemeToggle />
      </header>
      <main className="flex flex-1 items-start justify-center p-4 pt-8 md:pt-16">
        <div className="bg-card w-full max-w-md rounded-xl border p-6 shadow-sm md:p-8">
          <Outlet />
        </div>
      </main>
    </div>
  )
}
