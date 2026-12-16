using System.Text.Json;

using Core.Infrastructure.Auth;
using Core.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Audit;

public static class RecordApiRequestHandler
{
    public static async Task Handle(RecordApiRequest[] messages, AppDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        IntegrationMetrics.AuditBatches.Add(1);
        foreach (var group in messages.GroupBy(m => m.TenantId))
        {
            string rows = JsonSerializer.Serialize(group.Select(m => new
            {
                id = m.Id,
                occurred_at = m.At,
                tenant_id = m.TenantId,
                user_id = m.UserId,
                credential_id = m.Credential,
                client_id = m.Client,
                operation = m.Operation,
                status = m.Status,
                duration_ms = m.Milliseconds,
                ip = m.Ip,
                correlation_id = m.Trace,
            }));
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO api_request_log
                SELECT * FROM jsonb_populate_recordset(NULL::api_request_log, {rows}::jsonb)
                ON CONFLICT (id, occurred_at) DO NOTHING
                """, cancellationToken);
        }
    }
}