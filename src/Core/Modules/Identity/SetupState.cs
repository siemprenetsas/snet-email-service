using Core.Shared;

namespace Core.Modules.Identity;

// Estado del setup inicial (una sola fila). Mientras no exista un SuperAdmin, el MigrationService genera un
// código de un solo uso; /setup lo exige. La concurrencia optimista (xmin) impide usarlo dos veces.
internal sealed class SetupState : Entity
{
    public static readonly Guid SingletonId = new("00000000-0000-7000-8000-000000000001");
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromHours(24);

    private SetupState()
    {
    }

    [AuditIgnore]
    public string CodeHash { get; private set; } = null!;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public static SetupState Create() => new() { Id = SingletonId };

    // Devuelve el código en claro: solo se escribe una vez en el log del MigrationService.
    public string Renew(DateTimeOffset now)
    {
        string code = SecureTokens.GenerateSetupCode();
        CodeHash = SecureTokens.Hash(SecureTokens.NormalizeSetupCode(code));
        ExpiresAt = now.Add(CodeLifetime);
        CompletedAt = null;
        return code;
    }

    public Result Complete(string code, DateTimeOffset now)
    {
        if (CompletedAt is not null)
        {
            return IdentityErrors.SetupAlreadyCompleted;
        }

        if (now >= ExpiresAt || !SecureTokens.Matches(SecureTokens.NormalizeSetupCode(code), CodeHash))
        {
            return IdentityErrors.SetupCodeInvalid;
        }

        CompletedAt = now;
        return Result.Success();
    }
}
