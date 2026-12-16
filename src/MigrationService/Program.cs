using Core.Infrastructure.Messaging;
using Core.Infrastructure.Persistence;
using Core.Modules.Audit;
using Core.Modules.Identity;
using Core.Modules.Tenants;
using Core.Shared;

// Host de un solo uso: migra la base, provisiona la mensajería, ejecuta las tareas de inicialización de los
// módulos (planes, particiones, código de setup) y termina. Api y Worker esperan a que finalice.
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddPersistence(persistDataProtectionKeys: false);
builder.AddModules(
    new AuditModule(),
    new TenantsModule(),
    new IdentityModule());

// El orden importa: las migraciones (que crean la base) y la provisión de Wolverine corren antes de que
// arranque el runtime de Wolverine, que valida el almacenamiento.
builder.AddDatabaseMigration();
builder.AddMessaging(MessagingRole.Migrations);

var host = builder.Build();
host.Run();
