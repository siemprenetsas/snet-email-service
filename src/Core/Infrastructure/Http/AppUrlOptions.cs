using System.ComponentModel.DataAnnotations;

namespace Core.Infrastructure.Http;

// URL pública de la SPA (sección `App`): base de los enlaces de los correos del sistema.
public sealed class AppUrlOptions
{
    public const string SectionName = "App";

    [Required]
    [Url]
    public string PublicBaseUrl { get; set; } = "http://localhost:5173";

    public string Link(string pathAndFragment) => $"{PublicBaseUrl.TrimEnd('/')}/{pathAndFragment.TrimStart('/')}";
}
