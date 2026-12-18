namespace YahuiSys.Models;

public sealed class RunningProcessInfo
{
    public int Index { get; init; }
    public int ProcessId { get; init; }
    public string ProcessName { get; init; } = "No disponible";
    public string MemoryFormatted { get; init; } = "0.0 MB";
    public double MemoryMb { get; init; }
    public string ThreadsCount { get; init; } = "0";
    public string StartTimeFormatted { get; init; } = "N/D";
    public string ExecutablePath { get; init; } = "Acceso restringido / Sistema";
    public string WindowTitle { get; init; } = "—";
}

public sealed class ProcessAuditSnapshot
{
    public int TotalProcesses { get; init; }
    public double TotalMemoryMb { get; init; }
    public string TotalMemoryFormatted { get; init; } = "0.00 GB";
    public List<RunningProcessInfo> Processes { get; init; } = [];
}