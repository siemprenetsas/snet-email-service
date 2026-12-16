namespace Core.Shared;

// Excluye una propiedad del registro de cambios de entidades (hashes, tokens, datos sensibles).
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class AuditIgnoreAttribute : Attribute;
