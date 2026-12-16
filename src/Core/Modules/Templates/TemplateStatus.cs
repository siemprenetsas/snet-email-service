namespace Core.Modules.Templates;

// Estado de una plantilla (ver skill `email-domain`). Una archivada no se edita ni sirve para envíos nuevos.
internal enum TemplateStatus
{
    Active,
    Archived,
}

// Estado de una versión: el borrador es editable; publicar lo congela para siempre.
internal enum TemplateVersionStatus
{
    Draft,
    Published,
}
