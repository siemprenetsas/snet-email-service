using Core.Infrastructure.Email;
using Core.Infrastructure.Messaging;
using Core.Infrastructure.Persistence;
using Core.Modules.Audit;
using Core.Modules.Identity;
using Core.Modules.Tenants;
using Core.Shared;

using JasperFx;

// Host delgado de Wolverine: solo composición. La lógica vive en Core (ver skill `background-messaging`).
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddPersistence();
Core.Infrastructure.Caching.CacheExtensions.AddPlatformCache(builder);
builder.AddEmail();
builder.AddMessaging(MessagingRole.Worker);
builder.AddModules(
    new AuditModule(),
    new TenantsModule(),
    new IdentityModule());

var app = builder.Build();

app.MapDefaultEndpoints();

// RunJasperFxCommands permite además `codegen write` para regenerar el código de los handlers.
return await app.RunJasperFxCommands(args);