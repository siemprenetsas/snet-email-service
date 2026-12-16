using System.Text.Json;

using Core.Infrastructure.Persistence;
using Core.Shared;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.Extensions.Tasks;
using ModelContextProtocol.Protocol;

namespace Core.Infrastructure.Mcp;

// El SDK comparte el store entre peticiones stateless. Se captura únicamente la identidad inmutable
// y se abre un scope de persistencia por operación, incluso después de finalizar la petición original.
internal sealed class PostgresTaskStore : IMcpTaskStore
{
    internal sealed record Owner(Guid Tenant, string Credential, IServiceScopeFactory Scopes, TimeProvider Clock);
    private readonly AsyncLocal<Owner?> _owner = new();
    private Owner Current => _owner.Value ?? throw new InvalidOperationException("Tarea sin identidad.");

    public event Action<InputResponseReceivedEventArgs>? InputResponseReceived;

    internal void Bind(Owner? owner) => _owner.Value = owner;

    private AppDbContext Database(AsyncServiceScope scope)
    {
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Set(Current.Tenant);
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    public async Task<McpTaskInfo> CreateTaskAsync(CancellationToken cancellationToken)
    {
        await using var scope = Current.Scopes.CreateAsyncScope();
        var db = Database(scope);
        var row = new McpWork { Owner = Current.Credential };
        var now = Current.Clock.GetUtcNow();
        var info = new McpTaskInfo(row.Id.ToString(), McpTaskStatus.Working, now, now, null, 1000, null, null, null, null);
        row.State = JsonSerializer.Serialize(info);
        db.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        return info;
    }

    public async Task<McpTaskInfo?> GetTaskAsync(string taskId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(taskId, out Guid id))
        {
            return null;
        }

        await using var scope = Current.Scopes.CreateAsyncScope();
        var row = await Database(scope).Set<McpWork>().AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == id && t.Owner == Current.Credential, cancellationToken);
        return row is null ? null : JsonSerializer.Deserialize<McpTaskInfo>(row.State);
    }

    public Task SetCompletedAsync(string taskId, JsonElement result, CancellationToken cancellationToken) =>
        ChangeAsync(taskId, t => t with { Status = McpTaskStatus.Completed, Result = result, InputRequests = null }, cancellationToken);

    public Task SetFailedAsync(string taskId, JsonElement error, CancellationToken cancellationToken) =>
        ChangeAsync(taskId, t => t with { Status = McpTaskStatus.Failed, Error = error, InputRequests = null }, cancellationToken);

    public Task<bool> SetCancelledAsync(string taskId, CancellationToken cancellationToken) =>
        ChangeAsync(taskId, t => t with { Status = McpTaskStatus.Cancelled, InputRequests = null }, cancellationToken);

    public Task SetInputRequestsAsync(string taskId, IDictionary<string, InputRequest> inputRequests, CancellationToken cancellationToken) =>
        ChangeAsync(taskId, t => t with
        {
            Status = McpTaskStatus.InputRequired,
            InputRequests = new Dictionary<string, InputRequest>(inputRequests, StringComparer.Ordinal)
        }, cancellationToken);

    public async Task ResolveInputRequestsAsync(string taskId, IDictionary<string, InputResponse> inputResponses, CancellationToken cancellationToken)
    {
        bool changed = await ChangeAsync(taskId, t =>
        {
            if (t.InputRequests is null || inputResponses.Count == 0 || inputResponses.Keys.Any(k => !t.InputRequests.ContainsKey(k)))
            {
                return null;
            }

            var pending = t.InputRequests.Where(p => !inputResponses.ContainsKey(p.Key)).ToDictionary(StringComparer.Ordinal);
            return pending.Count == 0 ? t with { Status = McpTaskStatus.Working, InputRequests = null } : t with { InputRequests = pending };
        }, cancellationToken);
        if (changed)
        {
            foreach (var (id, response) in inputResponses)
            {
                InputResponseReceived?.Invoke(new InputResponseReceivedEventArgs { TaskId = taskId, RequestId = id, Response = response });
            }
        }
    }

    private async Task<bool> ChangeAsync(string taskId, Func<McpTaskInfo, McpTaskInfo?> change, CancellationToken ct)
    {
        if (!Guid.TryParse(taskId, out Guid id))
        {
            return false;
        }

        await using var scope = Current.Scopes.CreateAsyncScope();
        var db = Database(scope);
        var row = await db.Set<McpWork>().SingleOrDefaultAsync(t => t.Id == id && t.Owner == Current.Credential, ct);
        if (row is null || row.CompletedAt is not null || change(JsonSerializer.Deserialize<McpTaskInfo>(row.State)!) is not { } state)
        {
            return false;
        }

        var now = Current.Clock.GetUtcNow();
        if (state.Status is McpTaskStatus.Completed or McpTaskStatus.Cancelled or McpTaskStatus.Failed)
        {
            row.CompletedAt = now;
        }

        row.State = JsonSerializer.Serialize(state with { LastUpdatedAt = now });
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}