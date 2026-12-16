import { Link } from '@tanstack/react-router'
import { KeyRound, LogOut, UserRound } from 'lucide-react'
import { toast } from 'sonner'
import { useLogout } from '@/api/generated/identity/identity'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { errorMessage } from '@/lib/form-errors'
import { useSession } from '../hooks/session'

export function UserMenu() {
  const session = useSession()
  const logout = useLogout()

  if (!session.user) return null

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" size="icon" aria-label="Menú de usuario">
          <UserRound aria-hidden />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="min-w-56">
        <DropdownMenuLabel>
          <span className="block truncate">{session.user.displayName}</span>
          <span className="text-muted-foreground block truncate text-xs font-normal">
            {session.user.email}
          </span>
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuItem asChild>
          <Link to="/account/password">
            <KeyRound aria-hidden />
            Cambiar contraseña
          </Link>
        </DropdownMenuItem>
        <DropdownMenuItem
          disabled={logout.isPending}
          onSelect={async () => {
            try {
              await logout.mutateAsync()
              // Recarga completa: no queda en memoria ningún dato de la sesión anterior.
              window.location.assign('/login')
            } catch (error) {
              toast.error(errorMessage(error, 'No pudimos cerrar la sesión.'))
            }
          }}
        >
          <LogOut aria-hidden />
          Cerrar sesión
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
