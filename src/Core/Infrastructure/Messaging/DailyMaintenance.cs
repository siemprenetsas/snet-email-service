namespace Core.Infrastructure.Messaging;

// Mensaje recurrente (una vez al día, en el Worker). Cada módulo que necesite mantenimiento lo atiende con su
// propio handler (p. ej. crear las particiones de auditoría de los próximos meses).
public sealed record DailyMaintenance;
