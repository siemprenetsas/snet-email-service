using Core.Infrastructure.Auth;
using Core.Infrastructure.Mcp;
using Core.Modules.Identity.Mcp;
using Core.Modules.Templates.Mcp;
using Core.Infrastructure.Messaging;
using Core.Infrastructure.Persistence;
using Core.Infrastructure.Storage;
using Core.Modules.Audit;
using Core.Modules.Identity;
using Core.Modules.Templates;
using Core.Modules.Tenants;
using Core.Shared;
using Core.Shared.Http;

using Scalar.AspNetCore;

// Host HTTP delgado: solo composición. Toda la lógica vive en Core (ver CLAUDE.md).
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddPersistence();
Core.Infrastructure.Caching.CacheExtensions.AddPlatformCache(builder);
builder.AddMessaging(MessagingRole.Api);
builder.AddApiSecurity();
builder.AddStorage();
builder.ConfigureIntegrationHost();
builder.AddOAuth();
builder.Services.AddPlatformMcp()
    .WithTools<IdentityTools>()
    .WithTools<TemplatesTools>()
    .WithResources<TemplatesResources>()
    .WithPrompts<TemplatesPrompts>();
builder.AddModules(
    new AuditModule(),
    new TenantsModule(),
    new IdentityModule(api: true),
    new TemplatesModule());

builder.Services.AddApiConventions();
builder.AddPublicDocument();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// IP real, cabeceras de seguridad, autenticación, CSRF, autorización y rate limiting.
app.UseApiSecurity();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.MapModules();
app.MapLocalMedia();
app.MapResourceMetadata();
app.MapPlatformMcp();
app.MapOpenApi("/public/openapi/{documentName:regex(^public$)}.json").AllowAnonymous();

// Las rutas /api desconocidas responden 404 en vez de caer en la SPA.
app.MapGroup("/api").MapFallback(() => TypedResults.NotFound()).AllowAnonymous();

app.MapDefaultEndpoints();

// Sirve el build de React (copiado a wwwroot al publicar).
app.UseFileServer();

// Rutas del cliente (TanStack Router): las rutas que no son de la API devuelven index.html.
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();