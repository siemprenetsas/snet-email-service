---
name: e2e-tests
description: Pruebas end-to-end con Playwright de los flujos críticos contra la aplicación completa levantada con Aspire, localmente y en GitHub Actions. Úsala al agregar o modificar un flujo crítico de usuario.
---

# Tests E2E (Playwright)

## Cuándo usarla
- Al construir o cambiar un flujo crítico (login, crear y editar un recurso principal, permisos, cambio de tenant).
- No para validar detalles de un componente: eso es `frontend-tests`.

## Integraciones de F2

`api-keys.spec.ts` prueba creación, consulta y revocación contra el compose. Para consentimiento OAuth compila `src/Web/dist`, instala Chromium con Playwright y ejecuta `dotnet test --project tests/IntegrationTests --filter-class '*OAuthBrowserTests'` desde la raíz con `E2E_OAUTH=1`. El servidor Kestrel de prueba sustituye únicamente el origen CIMD por metadatos controlados.

## Reglas
1. Tests en `src/Web/e2e/<flujo>.spec.ts`; configuración en `src/Web/playwright.config.ts`.
2. Corren contra la app completa: con `aspire run` (Vite en `http://localhost:5173`, el valor por defecto) o contra el docker-compose local (`aspire deploy --environment local`, `E2E_BASE_URL=http://localhost:8180`). En CI corren contra el compose. No levantes servidores falsos.
3. Un flujo por archivo, del punto de vista del usuario: navegar, completar, verificar resultado visible.
4. Localiza por rol, etiqueta o texto (`getByRole`, `getByLabel`); usa `data-testid` solo si no hay alternativa accesible.
5. Usa las aserciones con espera automática (`await expect(locator).toBeVisible()`); nunca `page.waitForTimeout`.
6. `e2e/global-setup.ts` completa `/setup` en un despliegue nuevo con el código del log de migraciones (`aspire logs migrations` o `docker logs` del contenedor más reciente; `E2E_SETUP_CODE` lo da a mano) y deja el SuperAdmin de `E2E_SUPERADMIN_EMAIL`/`E2E_SUPERADMIN_PASSWORD`. Los tenants y usuarios de cada test se crean por la UI con las ayudas de `e2e/support/platform.ts` (`tenantWithAdmin`, `acceptAsNewUser`, `linkFromEmail`); cada persona va en su propio `browser.newContext()`. Cuando haya datos fijos por rol, se reutiliza la sesión con `storageState`.
6b. Los correos se leen por la API de Mailpit (`MAILPIT_URL`, por defecto `http://127.0.0.1:8025`, mismo puerto en `aspire run` y en el compose) y se navega a la ruta relativa del enlace.
6c. Todas las pruebas salen de la misma IP: el despliegue contra el que corren sube el límite de intentos de autenticación con `AUTH_RATE_LIMIT=1000` en el entorno de `aspire deploy` o `aspire run` (el AppHost lo usa como valor del parámetro `auth-rate-limit`; `Parameters__auth-rate-limit` no lo sobrescribe al desplegar). No se sube el valor por defecto.
7. Cada test crea sus propios datos con nombres únicos (sufijo aleatorio) y no depende de otros tests.
8. Cubre al menos un caso de permiso denegado por flujo protegido.
9. En CI se ejecuta con `npm run test:e2e`, guarda trace y screenshots solo en fallos.

## Ejemplo
```ts
// src/Web/e2e/projects.spec.ts
import { expect, test } from '@playwright/test'

test.use({ storageState: 'e2e/.auth/editor.json' })

test('el editor crea un proyecto y lo ve en la lista', async ({ page }) => {
  const name = `Proyecto ${crypto.randomUUID().slice(0, 8)}`

  await page.goto('/projects')
  await page.getByRole('link', { name: 'Nuevo proyecto' }).click()
  await page.getByLabel('Nombre').fill(name)
  await page.getByRole('button', { name: 'Guardar' }).click()

  await expect(page.getByText('Proyecto creado')).toBeVisible()
  await page.goto('/projects')
  await expect(page.getByRole('cell', { name })).toBeVisible()
})

test.describe('como viewer', () => {
  test.use({ storageState: 'e2e/.auth/viewer.json' })

  test('no ve la acción de crear', async ({ page }) => {
    await page.goto('/projects')
    await expect(page.getByRole('link', { name: 'Nuevo proyecto' })).toHaveCount(0)
  })
})
```

## Prohibido
- `waitForTimeout` o esperas fijas.
- Selectores CSS frágiles (`.btn-primary > span`).
- Tests que comparten datos o dependen del orden.
- Credenciales reales en el código: usa variables de entorno.

## Verificación
- `npm run test:e2e` en verde con la app levantada.
