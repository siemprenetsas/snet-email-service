using System.Diagnostics.Metrics;

namespace Core.Infrastructure.Auth;

internal static class IntegrationMetrics
{
    private static readonly Meter Meter = new("Email.Integrations");
    internal static readonly Counter<long> Rejected = Meter.CreateCounter<long>("email.rate_limit.rejections");
    internal static readonly Counter<long> InvalidClients = Meter.CreateCounter<long>("email.oauth.client_errors");
    internal static readonly Counter<long> OAuthErrors = Meter.CreateCounter<long>("email.oauth.errors");
    internal static readonly Counter<long> AuditBatches = Meter.CreateCounter<long>("email.audit.batches");
    internal static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("email.integration.duration", "ms");
}