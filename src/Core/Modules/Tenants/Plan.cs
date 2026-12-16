using Core.Shared;

namespace Core.Modules.Tenants;

// Plan con límites de uso (datos; se aplican en F4/F7 y se gestionan en F9).
internal sealed class Plan : AuditableEntity
{
    public const int NameMaxLength = 100;
    public const int CodeMaxLength = 50;

    // Plan por defecto, sembrado por PlansSeeder.
    public const string BasicCode = "basic";

    private Plan()
    {
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public int MonthlyEmailQuota { get; private set; }

    public int MaxSendRatePerMinute { get; private set; }

    public static Plan Create(string code, string name, int monthlyEmailQuota, int maxSendRatePerMinute) => new()
    {
        Code = code,
        Name = name,
        MonthlyEmailQuota = monthlyEmailQuota,
        MaxSendRatePerMinute = maxSendRatePerMinute,
    };
}
