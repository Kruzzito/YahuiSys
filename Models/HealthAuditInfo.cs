namespace YahuiSys.Models;

public sealed class HealthCheckItem
{
    public string Category { get; init; } = "General";
    public string CheckName { get; init; } = "Chequeo";
    public string Severity { get; init; } = "Correcto"; // Correcto | Atención | Crítico | Info
    public string CurrentValue { get; init; } = "No disponible";
    public string Recommendation { get; init; } = "Sin intervención requerida.";
    public string MaintenanceType { get; init; } = "Software / Sistema"; // Software / Sistema | Mantenimiento Físico (Hardware)
}

public sealed class HardwareMaintenanceAdvice
{
    public string Area { get; init; } = "Hardware";
    public string Priority { get; init; } = "Preventiva"; // Preventiva | Recomendada | Urgente
    public string Title { get; init; } = "Recomendación";
    public string Description { get; init; } = string.Empty;
}

public sealed class HealthAuditSummary
{
    public string OverallStatus { get; init; } = "Evaluando";
    public int HealthyCount { get; init; }
    public int WarningCount { get; init; }
    public int CriticalCount { get; init; }
    public string UptimeSummary { get; init; } = "No disponible";
    public string BatterySummary { get; init; } = "No aplica / Escritorio";
    public string PowerPlanSummary { get; init; } = "No disponible";
    public List<HealthCheckItem> Checks { get; init; } = [];
    public List<HardwareMaintenanceAdvice> HardwareRecommendations { get; init; } = [];
}