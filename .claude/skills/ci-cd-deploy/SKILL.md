---
name: ci-cd-deploy
description: Estándar de CI/CD con GitHub Actions (build, tests, contrato y código generado al día, escaneo de vulnerabilidades, CodeQL), imágenes en GHCR con `aspire do push`, docker-compose generado por Aspire, despliegue local en Docker Desktop y en Dokploy. Úsala al crear o cambiar workflows o el proceso de despliegue.
---

# CI/CD y despliegue

## Cuándo usarla
- Crear o modificar workflows en `.github/workflows/` (`ci.yml`, `codeql.yml`, `release.yml`).
- Cambiar cómo se construyen las imágenes o cómo se despliega (local o Dokploy).

## Despliegue de OAuth

Sigue la sección de despliegue de [F2](../../plan/fase-02-integraciones.md). En producción define el emisor, los dos certificados y las redes de confianza del proxy. Desactiva `OAUTH_LOCAL_COMPOSE`. El compose de pruebas mantiene las claves efímeras solo para el origen local.

## Reglas
1. **CI en cada PR y push a `main`/`dev`** (`ci.yml`), jobs en paralelo:
   - Backend: `dotnet restore` → `dotnet build -c Release` (warnings = error) → `git diff --exit-code src/Web/openapi` → `codegen write` de Wolverine + `git diff` de `src/Core/Internal/Generated` → `dotnet test --solution Email.slnx` (Testcontainers usa el Docker del runner).
   - Frontend (`src/Web`): `npm ci` → `api:generate` + `git diff` de `src/api/generated` → `typecheck` → `lint` → `format:check` → `test` → `build`.
   - E2E (solo `main`): `aspire deploy --environment ci` (el mismo compose) y Playwright contra `http://localhost:8180`.
2. **Seguridad en cada PR** (bloquea si hay hallazgos altos/críticos):
   - `dotnet list package --vulnerable --include-transitive` (falla si hay resultados).
   - `npm audit --audit-level=high` en `src/Web`.
   - CodeQL (`github/codeql-action`) para `csharp` y `javascript-typescript`. Requiere repositorio público (en privados exige GitHub Code Security) y el job necesita `actions: read` además de `security-events: write`.
   - En el repositorio: escaneo de secretos con bloqueo de push y alertas de Dependabot activados.
3. **Imágenes sin Dockerfiles propios**: `api`, `worker` y `migrations` las construye Aspire con el SDK de .NET; la SPA va en el `wwwroot` de `api` (`PublishWithContainerFiles`). `release.yml` (push a `main`) define `REGISTRY_ENDPOINT=ghcr.io`, `REGISTRY_REPOSITORY=<owner>/<repo>` y `APP_VERSION=sha-<commit>` y ejecuta `aspire do push`: el AppHost agrega el registro y el tag inmutable solo si esas variables existen.
4. Autenticación a GHCR con `GITHUB_TOKEN` (`permissions: packages: write`).
5. **Despliegue = docker-compose generado por Aspire** (`aspire publish`), el mismo en todos los entornos:
   - Local (Docker Desktop, contenedores Linux): `aspire deploy --environment local` genera `aspire-output/` (compose + `.env.local` con secretos generados, ignorado por git), construye las imágenes y hace `docker compose up -d`. Api y SPA en `http://localhost:8180` (`API_HOST_PORT`), Mailpit en `127.0.0.1:8025` (sin autenticación: nunca en todas las interfaces), dashboard en `18888`. Se baja con `aspire destroy --environment local`.
   - Dokploy: `release.yml` sube el compose como artefacto y llama al webhook `DOKPLOY_WEBHOOK_URL` solo si el secret existe.
   - `migrations` corre primero (`service_completed_successfully`) y solo cuando postgres está sano (`service_healthy`); si falla, api y worker no arrancan.
6. Los servicios corren con `ASPNETCORE_ENVIRONMENT=Production` en todo despliegue (sin Scalar ni páginas de desarrollo), con `/health` y política de reinicio. Secretos como variables de entorno (Dokploy) o `.env.<entorno>`, nunca en el repositorio.
6b. Detrás de un proxy (Traefik en Dokploy) define `ForwardedHeaders__KnownNetworks` con la red del proxy: sin ella la Api ve la IP del proxy en todas las peticiones, el límite de intentos por IP se vuelve global y la auditoría registra una IP falsa. Verifícalo al activar staging.
7. Acciones fijadas por versión mayor; `permissions` mínimos por workflow y por job.
8. Caché de NuGet y npm en CI.

## Ejemplo
```yaml
- name: El código generado de Wolverine está al día
  env:
    ConnectionStrings__appdb: Host=localhost
  run: |
    dotnet run --project src/Worker -c Release --no-build --no-launch-profile -- codegen write
    git diff --exit-code -- src/Core/Internal/Generated

- name: Construir y subir imágenes
  env:
    REGISTRY_ENDPOINT: ghcr.io
    REGISTRY_REPOSITORY: ${{ github.repository }}
    APP_VERSION: sha-${{ github.sha }}
  run: aspire do push --non-interactive
```

## Prohibido
- Secretos en el repositorio o en logs del workflow.
- Desplegar sin que CI y escaneos pasen.
- Aplicar migraciones o provisionar la mensajería desde Api/Worker.
- Tags de imagen mutables como única referencia del despliegue.
- Dockerfiles o composes escritos a mano que diverjan del que genera el AppHost.

## Verificación
- PR en verde: build, tests, contrato y código generado al día, escaneo de dependencias y CodeQL.
- `aspire deploy --environment local` deja todo sano y `npm run test:e2e` pasa con `E2E_BASE_URL=http://localhost:8180`.
