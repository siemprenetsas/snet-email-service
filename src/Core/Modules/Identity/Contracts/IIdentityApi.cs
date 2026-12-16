namespace Core.Modules.Identity.Contracts;

// Lo que otros módulos pueden saber de los usuarios (ver skill `email-domain`).
public interface IIdentityApi
{
    // Nombres para mostrar (no correos) de los usuarios indicados; los que no existen no aparecen.
    Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
