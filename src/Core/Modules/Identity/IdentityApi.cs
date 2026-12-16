using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;

using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Identity;

internal sealed class IdentityApi(AppDbContext db) : IIdentityApi
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        userIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<User>().AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
}
