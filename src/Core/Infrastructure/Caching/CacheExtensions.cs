using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Core.Infrastructure.Caching;

public static class CacheExtensions
{
    public static void AddPlatformCache(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddHybridCache();
        if (!BuildTimeDocument.IsGenerating && builder.Configuration["ConnectionStrings:redis"] is not null)
        {
            builder.AddRedisDistributedCache("redis");
        }
    }
}