using Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Core.Modules.Identity;

// MigrationService: mientras no exista un SuperAdmin, genera un código de setup nuevo (24 h) y lo escribe una vez
// en el log. Solo quien ve los logs del despliegue (dashboard de Aspire, `docker compose logs migrations`) puede
// completar /setup.
internal sealed partial class SetupCodeInitializer(
    AppDbContext db,
    TimeProvider clock,
    ILogger<SetupCodeInitializer> logger) : IDatabaseInitializer
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (await db.Set<User>().AnyAsync(u => u.PlatformRole == PlatformRole.SuperAdmin, cancellationToken))
        {
            return;
        }

        SetupState? state = await db.Set<SetupState>().FindAsync([SetupState.SingletonId], cancellationToken);
        if (state is null)
        {
            state = SetupState.Create();
            db.Set<SetupState>().Add(state);
        }

        string code = state.Renew(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);

        LogSetupCode(logger, code, SetupState.CodeLifetime.TotalHours);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "La plataforma no tiene SuperAdmin. Completa la configuración en /setup con el código {SetupCode} (vence en {Hours} h).")]
    private static partial void LogSetupCode(ILogger logger, string setupCode, double hours);
}
