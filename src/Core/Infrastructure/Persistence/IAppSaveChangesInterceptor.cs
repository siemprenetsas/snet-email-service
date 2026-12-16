using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Core.Infrastructure.Persistence;

// Interceptor de guardado aportado por un módulo (p. ej. la auditoría de cambios). AddPersistence los agrega
// después de los de infraestructura (tenant y fechas), en el orden de registro.
public interface IAppSaveChangesInterceptor : ISaveChangesInterceptor;
