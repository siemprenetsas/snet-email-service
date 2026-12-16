using System.Security.Claims;
using System.Text;
using System.Text.Json;

using Core.Infrastructure.Auth;
using Core.Infrastructure.Mcp;
using Core.Modules.Identity.Contracts;
using Core.Shared;
using Core.Shared.Http;
using Core.Shared.Security;

using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.Extensions.Tasks;
using ModelContextProtocol.Protocol;

using StackExchange.Redis;

namespace IntegrationTests.Modules.Identity;

public sealed class IntegrationInfrastructureTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task TaskStore_IsDurableAndIsolatedByActorAndTenant()
    {
        var tenant = Guid.NewGuid();
        var owner = new PostgresTaskStore.Owner(tenant, "key", Factory.Services.GetRequiredService<IServiceScopeFactory>(), Factory.Clock);
        var store = new PostgresTaskStore();
        store.Bind(owner);
        var task = await store.CreateTaskAsync(Ct);
        var reader = new PostgresTaskStore();
        reader.Bind(owner with { Tenant = Guid.NewGuid() });
        (await reader.GetTaskAsync(task.TaskId, Ct)).ShouldBeNull();
        reader.Bind(owner with { Credential = "other" });
        (await reader.SetCancelledAsync(task.TaskId, Ct)).ShouldBeFalse();
        reader.Bind(owner);
        await reader.SetCompletedAsync(task.TaskId, JsonSerializer.SerializeToElement("ok"), Ct);
        (await store.GetTaskAsync(task.TaskId, Ct))!.Result!.Value.GetString().ShouldBe("ok");
        (await store.SetCancelledAsync(task.TaskId, Ct)).ShouldBeFalse();
        var second = await store.CreateTaskAsync(Ct);
        (await reader.SetCancelledAsync(second.TaskId, Ct)).ShouldBeTrue();
        (await store.GetTaskAsync(second.TaskId, Ct))!.Status.ShouldBe(McpTaskStatus.Cancelled);
    }

    [Fact]
    public async Task Confirmation_CannotBeReplayedOrUsedForDifferentArguments()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = Context();
        try
        {
            var helper = scope.ServiceProvider.GetRequiredService<McpConfirmation>();
            var request = new CallToolRequestParams { Name = "test_archive" };
            const string permission = IdentityPermissions.IntegrationRead;
            var prompt = await Should.ThrowAsync<InputRequiredException>(() => helper.ConfirmAsync(request, permission, "1", "¿Archivar?"));
            var response = InputResponse.FromElicitResult(new ElicitResult
            { Action = "accept", Content = new Dictionary<string, JsonElement> { ["confirm"] = JsonSerializer.SerializeToElement(true) } });
            var retry = new CallToolRequestParams
            {
                Name = request.Name,
                RequestState = prompt.Result.RequestState,
                InputResponses = new Dictionary<string, InputResponse> { ["confirm"] = response }
            };
            (await helper.ConfirmAsync(retry, permission, "1", "¿Archivar?")).ShouldBeTrue();
            (await helper.ConfirmAsync(retry, permission, "1", "¿Archivar?")).ShouldBeFalse();
            var other = await Should.ThrowAsync<InputRequiredException>(() => helper.ConfirmAsync(request, permission, "1", "¿Archivar?"));
            var changed = new CallToolRequestParams { Name = request.Name, RequestState = other.Result.RequestState, InputResponses = retry.InputResponses };
            (await helper.ConfirmAsync(changed, permission, "2", "¿Archivar?")).ShouldBeFalse();
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    [Fact]
    public async Task PublicWrite_ReplaysOnlyMatchingBody()
    {
        int calls = 0;
        var middleware = new IdempotencyMiddleware(async ctx =>
        {
            calls++;
            await ctx.Response.WriteAsync("resultado", Ct);
        }, Factory.Services.GetRequiredService<IDataProtectionProvider>(), Factory.Services.GetRequiredService<IConfiguration>());
        await using var scope = Factory.Services.CreateAsyncScope();
        var redis = Factory.Services.GetRequiredService<IConnectionMultiplexer>();
        async Task<int> InvokeAsync(string body, bool integration = true)
        {
            var ctx = Context();
            ctx.RequestServices = scope.ServiceProvider;
            ctx.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new PublicIntegration(true)), "test"));
            if (integration)
            {
                ctx.Request.Headers.Authorization = "Bearer clave";
                ctx.Request.Headers["Idempotency-Key"] = "operation-1";
            }

            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(body));
            using var output = new MemoryStream();
            ctx.Request.Body = stream;
            ctx.Response.Body = output;
            await middleware.InvokeAsync(ctx, redis);
            if (ctx.Response.StatusCode == 200)
            {
                Encoding.UTF8.GetString(output.ToArray()).ShouldBe("resultado");
            }
            return ctx.Response.StatusCode;
        }
        (await InvokeAsync("a")).ShouldBe(200);
        (await InvokeAsync("a")).ShouldBe(200);
        (await InvokeAsync("b")).ShouldBe(409);
        calls.ShouldBe(1);

        // La SPA (cookie) usa la misma ruta sin Idempotency-Key: el middleware no interviene.
        (await InvokeAsync("b", integration: false)).ShouldBe(200);
        calls.ShouldBe(2);
    }

    private static DefaultHttpContext Context() => new()
    {
        User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(AppClaimTypes.Permission, IdentityPermissions.IntegrationRead),
            new Claim(AppClaimTypes.TenantId, "c0af1f2f-74bc-4cd4-9356-03bde2e787d6"),
            new Claim(AppClaimTypes.CredentialId, "client"),
        }, "test")),
    };
}