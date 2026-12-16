import { chromium, expect, type FullConfig } from '@playwright/test'
import { readSetupCode, superAdmin } from './support/platform'

// Un despliegue nuevo pide /setup: se completa una vez por la UI con el código del log de migraciones.
// En un entorno ya configurado no hace nada (el SuperAdmin de E2E_SUPERADMIN_* debe existir).
export default async function globalSetup(config: FullConfig) {
  const baseURL = config.projects[0]!.use.baseURL!
  const session = (await (
    await fetch(new URL('/api/v1/identity/session', baseURL))
  ).json()) as {
    setupRequired: boolean
  }
  if (!session.setupRequired) return

  const browser = await chromium.launch()
  const page = await browser.newPage({ baseURL })
  await page.goto('/setup')
  await page.getByLabel('Código de configuración').fill(readSetupCode())
  await page.getByLabel('Nombre').fill('SuperAdmin E2E')
  await page.getByLabel('Correo').fill(superAdmin.email)
  await page.getByLabel('Contraseña').fill(superAdmin.password)
  await page
    .getByRole('button', { name: 'Crear administrador de plataforma' })
    .click()
  await expect(
    page.getByRole('heading', { name: 'Hola, SuperAdmin E2E' }),
  ).toBeVisible()
  await browser.close()
}
