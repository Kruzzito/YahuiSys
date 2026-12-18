namespace YahuiSys.Models;

public sealed class HardwareComponentInfo
{
    public string Category { get; init; } = "No disponible";
    public string Name { get; init; } = "No disponible";
    public string Manufacturer { get; init; } = "No disponible";
    public string Details { get; init; } = "No disponible";
    public string Status { get; init; } = "No disponible";
}

public sealed class ConnectedDeviceInfo
{
    public int Index { get; init; }
    public string DeviceName { get; init; } = "No disponible";
    public string DeviceClass { get; init; } = "Desconocido";
    public string Manufacturer { get; init; } = "No disponible";
    public string Status { get; init; } = "Desconocido";
    public string ConnectionType { get; init; } = "PnP / Sistema";
    public string DeviceId { get; init; } = "No disponible";
}

public sealed class HardwareAuditSummary
{
    public string CpuSummary { get; init; } = "No disponible";
    public string GpuSummary { get; init; } = "No disponible";
    public string MotherboardSummary { get; init; } = "No disponible";
    public string ConnectedDevicesCountLabel { get; init; } = "0 dispositivos";
    public List<HardwareComponentInfo> HardwareComponents { get; init; } = [];
    public List<ConnectedDeviceInfo> ConnectedDevices { get; init; } = [];
}