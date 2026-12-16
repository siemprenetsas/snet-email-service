import { execSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { expect, type Browser, type Page } from '@playwright/test'

// Ayudas de los E2E de F1: credenciales del SuperAdmin, código de setup, correos de Mailpit y altas por la UI.

export const superAdmin = {
  email: process.env.E2E_SUPERADMIN_EMAIL ?? 'superadmin@e2e.test',
  password: process.env.E2E_SUPERADMIN_PASSWORD ?? 'E2E-Contrasena-Segura-1',
}

export const memberPassword = 'E2E-Contrasena-Miembro-1'

const mailpitUrl = process.env.MAILPIT_URL ?? 'http://127.0.0.1:8025'

export const unique = () => crypto.randomUUID().slice(0, 8)

// El código de setup solo aparece en el log del servicio de migraciones: `aspire logs` en `aspire run`,
// `docker logs` en el compose. E2E_SETUP_CODE permite darlo a mano.
export function readSetupCode(): string {
  if (process.env.E2E_SETUP_CODE) return process.env.E2E_SETUP_CODE
  // Sin `--apphost`, la CLI pide elegir cuando el directorio actual no es el del AppHost.
  const appHost = fileURLToPath(
    new URL('../../../AppHost/AppHost.csproj', import.meta.url),
  )
  const fromAspire = () =>
    execSync(
      `aspire logs migrations --apphost "${appHost}" --non-interactive`,
      {
        encoding: 'utf8',
        stdio: ['ignore', 'pipe', 'ignore'],
        timeout: 30_000,
      },
    )
  // El contenedor de migraciones creado más recientemente (el del último despliegue).
  const fromDocker = () => {
    const latest = execSync(
      'docker ps -a --filter name=migrations --format "{{.CreatedAt}}|{{.ID}}"',
      { encoding: 'utf8' },
    )
      .trim()
      .split('\n')
      .filter(Boolean)
      .sort()
      .at(-1)
      ?.split('|')[1]
    return latest
      ? execSync(`docker logs ${latest} 2>&1`, { encoding: 'utf8' })
      : ''
  }
  // Con E2E_BASE_URL se prueba el compose (CI o despliegue local); sin ella, `aspire run`.
  const sources = process.env.E2E_BASE_URL
    ? [fromDocker, fromAspire]
    : [fromAspire, fromDocker]
  for (const read of sources) {
    try {
      const codes = read().match(/[A-HJ-NP-Z2-9]{5}(?:-[A-HJ-NP-Z2-9]{5}){3}/g)
      const last = codes?.at(-1)
      if (last) return last
    } catch {
      // Sigue con la siguiente fuente.
    }
  }
  throw new Error(
    'No encontré el código de setup en los logs de migrations. Defínelo en E2E_SETUP_CODE.',
  )
}

type MailpitMessage = { ID: string; Created: string }

// Espera el correo más reciente para `to` y devuelve la ruta (con fragmento) del enlace que empieza con
// `pathPrefix`. Se navega con la ruta relativa: sirve igual en `aspire run` y en el compose.
export async function linkFromEmail(
  to: string,
  pathPrefix: string,
): Promise<string> {
  let link: string | undefined
  await expect
    .poll(
      async () => {
        const query = encodeURIComponent(`to:"${to}"`)
        const search = await fetch(`${mailpitUrl}/api/v1/search?query=${query}`)
        const { messages } = (await search.json()) as {
          messages: MailpitMessage[]
        }
        const latest = [...messages].sort((a, b) =>
          b.Created.localeCompare(a.Created),
        )[0]
        if (!latest) return undefined
        const response = await fetch(
          `${mailpitUrl}/api/v1/message/${latest.ID}`,
        )
        const message = (await response.json()) as { Text: string }
        link = message.Text.match(
          new RegExp(`https?://[^\\s/]+(${pathPrefix}[^\\s]*)`),
        )?.[1]
        return link
      },
      { message: `correo para ${to}`, timeout: 30_000 },
    )
    .toBeTruthy()
  return link!
}

export async function signIn(page: Page, email: string, secret: string) {
  await page.goto('/login')
  await page.getByLabel('Correo').fill(email)
  await page.getByLabel('Contraseña').fill(secret)
  await page.getByRole('button', { name: 'Iniciar sesión' }).click()
}

export async function login(page: Page, email: string, secret: string) {
  await signIn(page, email, secret)
  await expect(page.getByRole('heading', { name: /^Hola/ })).toBeVisible()
}

// El SuperAdmin crea un tenant; devuelve el enlace de invitación que recibe su Admin.
export async function createTenant(
  page: Page,
  name: string,
  adminEmail: string,
): Promise<string> {
  await page.goto('/platform/tenants')
  await page.getByRole('button', { name: 'Crear tenant' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Nombre').fill(name)
  await dialog.getByLabel('Correo del administrador').fill(adminEmail)
  await dialog.getByRole('button', { name: 'Crear e invitar' }).click()
  await expect(page.getByRole('row', { name: new RegExp(name) })).toBeVisible()
  return linkFromEmail(adminEmail, '/invitations/accept')
}

// Una persona nueva abre el enlace de invitación, crea su cuenta y entra.
export async function acceptAsNewUser(
  page: Page,
  link: string,
  displayName: string,
) {
  await page.goto(link)
  await page.getByLabel('Tu nombre').fill(displayName)
  await page.getByLabel('Contraseña').fill(memberPassword)
  await page.getByRole('button', { name: 'Crear cuenta y entrar' }).click()
  await expect(
    page.getByRole('heading', { name: `Hola, ${displayName}` }),
  ).toBeVisible()
}

// Un tenant nuevo con su Admin ya dentro (en su propio contexto de navegador).
export async function tenantWithAdmin(browser: Browser, page: Page) {
  const id = unique()
  const tenantName = `E2E ${id}`
  const adminEmail = `admin-${id}@e2e.test`
  await login(page, superAdmin.email, superAdmin.password)
  const link = await createTenant(page, tenantName, adminEmail)

  const adminPage = await (await browser.newContext()).newPage()
  await acceptAsNewUser(adminPage, link, `Admin ${id}`)
  return { id, tenantName, adminEmail, adminPage }
}
