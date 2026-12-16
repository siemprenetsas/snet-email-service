import { Link, useMatchRoute } from '@tanstack/react-router'
import {
  Sidebar,
  SidebarContent,
  SidebarGroup,
  SidebarGroupContent,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarRail,
} from '@/components/ui/sidebar'
import { hasPermission } from '@/lib/permissions'
import { TenantSwitcher, useSession } from '@/modules/identity'
import { navItems } from './navigation'

export function AppSidebar() {
  const matchRoute = useMatchRoute()
  const session = useSession()
  const items = navItems.filter(
    (item) => !item.permission || hasPermission(session, item.permission),
  )

  return (
    <Sidebar collapsible="icon">
      <SidebarHeader>
        <TenantSwitcher />
      </SidebarHeader>
      <SidebarContent>
        <SidebarGroup>
          <SidebarGroupContent>
            <SidebarMenu>
              {items.map((item) => (
                <SidebarMenuItem key={item.to}>
                  <SidebarMenuButton
                    asChild
                    tooltip={item.label}
                    isActive={Boolean(
                      matchRoute({ to: item.to, fuzzy: item.to !== '/' }),
                    )}
                  >
                    <Link to={item.to}>
                      <item.icon aria-hidden />
                      <span>{item.label}</span>
                    </Link>
                  </SidebarMenuButton>
                </SidebarMenuItem>
              ))}
            </SidebarMenu>
          </SidebarGroupContent>
        </SidebarGroup>
      </SidebarContent>
      <SidebarRail />
    </Sidebar>
  )
}
