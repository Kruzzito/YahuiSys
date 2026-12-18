namespace YahuiSys.Models;

public sealed class InstalledSoftwareInfo
{
    public int No { get; init; }
    public string Name { get; init; } = "No disponible";
    public string Version { get; init; } = "No disponible";
    public string InstallDateFormatted { get; init; } = "No disponible";
    public string LastUpdateDateFormatted { get; init; } = "No disponible";
    public string LicenseOrSerial { get; init; } = "No disponible";
    public string Publisher { get; init; } = "No disponible";
    public string InstallLocation { get; init; } = string.Empty;
    public string UninstallString { get; init; } = string.Empty;
    public bool CanUninstall => !string.IsNullOrWhiteSpace(UninstallString);
}

public sealed class UninstalledSoftwareTraceInfo
{
    public int No { get; init; }
    public string Name { get; init; } = "No disponible";
    public string Publisher { get; init; } = "No disponible";
    public string LastKnownVersion { get; init; } = "No disponible";
    public string DetectedDateFormatted { get; init; } = "No disponible";
    public string RegistryKeyPath { get; init; } = string.Empty;
    public List<string> CandidatePaths { get; init; } = [];
    public string TracesSummary { get; init; } = "Rastros detectados";
}

public sealed class SoftwareAuditResult
{
    public List<InstalledSoftwareInfo> InstalledPrograms { get; init; } = [];
    public List<UninstalledSoftwareTraceInfo> UninstalledPrograms { get; init; } = [];
}