namespace YahuiSys.Models;

public sealed class GeneralSystemInfo
{
    public string MachineName { get; init; } = "No disponible";
    public string DomainOrWorkgroup { get; init; } = "No disponible";
    public string EthernetMac { get; init; } = "No disponible";
    public string WifiMac { get; init; } = "No disponible";
    public string BluetoothMac { get; init; } = "No disponible";
    public string Manufacturer { get; init; } = "No disponible";
    public string Model { get; init; } = "No disponible";
    public string BiosSerialNumber { get; init; } = "No disponible";
    public string OsName { get; init; } = "No disponible";
    public string OsVersion { get; init; } = "No disponible";
    public string OsArchitecture { get; init; } = "No disponible";
    public string CurrentUser { get; init; } = "No disponible";
    public string LastBootTime { get; init; } = "No disponible";
    public string Uptime { get; init; } = "No disponible";
}

public sealed class RamInfoSummary
{
    public string TotalPhysicalMemory { get; init; } = "No disponible";
    public string AvailablePhysicalMemory { get; init; } = "No disponible";
    public string UsedPhysicalMemory { get; init; } = "No disponible";
    public double TotalMemoryValue { get; init; } = 100.0;
    public double UsedMemoryValue { get; init; }
    public double AvailableMemoryValue { get; init; }
    public string UsedPercentageLabel { get; init; } = "0%";
    public string AvailablePercentageLabel { get; init; } = "0%";
    public string SlotsSummary { get; init; } = "No disponible";
    public List<RamModuleInfo> Modules { get; init; } = [];
}

public sealed class RamModuleInfo
{
    public string SlotLabel { get; init; } = "Módulo";
    public string CapacityFormatted { get; init; } = "No disponible";
    public string SpeedMhz { get; init; } = "No disponible";
    public string MemoryType { get; init; } = "No disponible";
    public string FormFactor { get; init; } = "No disponible";
    public string Manufacturer { get; init; } = "No disponible";
    public string PartNumber { get; init; } = "No disponible";
    public string SerialNumber { get; init; } = "No disponible";
}

public sealed class StorageDeviceInfo
{
    public string Name { get; init; } = "Dispositivo de almacenamiento";
    public string Kind { get; init; } = "Almacenamiento";
    public string InterfaceOrBus { get; init; } = "No disponible";
    public string FileSystem { get; init; } = "—";
    public string TotalSizeFormatted { get; init; } = "No disponible";
    public string FreeSpaceFormatted { get; init; } = "—";
    public string UsedSpaceFormatted { get; init; } = "—";
    public double UsedPercentage { get; init; }
    public string UsageSummaryLabel { get; init; } = "Sin datos de capacidad";
    public bool ShowUsageBar { get; init; }
    public string SerialNumber { get; init; } = "No disponible";
    public string Status { get; init; } = "OK";
}

public sealed class SystemFileEntry
{
    public string FileName { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public long SizeKb { get; init; }
    public string SizeKbFormatted { get; init; } = "0 KB";
}

public sealed class SystemFolderSummary
{
    public string FolderPath { get; init; } = @"C:\Windows";
    public string TotalSizeFormatted { get; init; } = "0 B";
    public string Notes { get; init; } = string.Empty;
}

public sealed class TrackedFolderInfo
{
    public string Title { get; init; } = string.Empty;
    public string FolderPath { get; init; } = string.Empty;
    public long TotalSizeKb { get; init; }
    public string TotalSizeKbFormatted { get; init; } = "0 KB";
    public int FileCount { get; init; }
    public string Notes { get; init; } = string.Empty;
    public string LastCleanMessage { get; set; } = string.Empty;
    public List<SystemFileEntry> Files { get; init; } = [];
}

public sealed class NetworkAuditSnapshot
{
    public MacEndpointsSummary Endpoints { get; init; } = new();
    public NodeTopologyInfo Topology { get; init; } = new();
    public List<ScannedHostInfo> ScannedHosts { get; init; } = [];
}

public sealed class MiPcAuditSnapshot
{
    public bool IncludeMiPc { get; set; }
    public GeneralSystemInfo General { get; init; } = new();
    public RamInfoSummary Ram { get; init; } = new();
    public List<StorageDeviceInfo> StorageDevices { get; init; } = [];
    public SystemFolderSummary WindowsFolder { get; init; } = new();
    public List<TrackedFolderInfo> UserFolders { get; init; } = [];

    public SoftwareAuditResult? Software { get; set; }
    public HardwareAuditSummary? Hardware { get; set; }
    public ProcessAuditSnapshot? Procesos { get; set; }
    public HealthAuditSummary? Salud { get; set; }
    public NetworkAuditSnapshot? Red { get; set; }
}