import { defineConfig, devices } from '@playwright/test'

// E2E contra la app completa levantada con Aspire (skill `e2e-tests`).
export default defineConfig({
  testDir: './e2e',
  // Un despliegue nuevo se configura una vez (/setup) antes de los flujos.
  globalSetup: './e2e/global-setup.ts',
  fullyParallel: true,
  // Los flujos de F1 cruzan varias cuentas y esperan correos: más margen que el de 30 s por defecto.
  timeout: 60_000,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 2 : 0,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    trace: 'on-first-retry',
    locale: 'es-CO',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
})
