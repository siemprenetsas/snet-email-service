namespace Core.Shared.Http;

// Solo los endpoints con este marcador aceptan API keys y figuran en el documento público.
public sealed record PublicIntegration(bool RequiresIdempotency = false);