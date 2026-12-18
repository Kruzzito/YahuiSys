using System.Diagnostics;
using YahuiSys.Models;

namespace YahuiSys.Services;

public sealed class ProcessAuditService
{
    public Task<ProcessAuditSnapshot> GetProcessesAsync()
    {
        return Task.Run(() =>
        {
            List<RunningProcessInfo> items = [];
            Process[] processes = [];

            try
            {
                processes = Process.GetProcesses();
            }
            catch
            {
                processes = [];
            }

            foreach (Process proc in processes)
            {
                using (proc)
                {
                    int pid = 0;
                    string name = "Desconocido";
                    double memMb = 0;
                    string memFormatted = "0.0 MB";
                    string threadsText = "N/D";
                    string startTimeText = "N/D";
                    string exePath = "Acceso restringido / Sistema";
                    string mainWindow = "—";

                    try
                    {
                        pid = proc.Id;
                    }
                    catch
                    {
                        // Ignorar si no es accesible
                    }

                    try
                    {
                        if (!string.IsNullOrWhiteSpace(proc.ProcessName))
                        {
                            name = proc.ProcessName;
                        }
                    }
                    catch
                    {
                        // Ignorar si no es accesible
                    }

                    try
                    {
                        long workingSet = proc.WorkingSet64;
                        if (workingSet > 0)
                        {
                            memMb = workingSet / (1024.0 * 1024.0);
                            memFormatted = memMb >= 1024
                                ? $"{memMb / 1024.0:0.00} GB"
                                : $"{memMb:0.0} MB";
                        }
                    }
                    catch
                    {
                        // Ignorar en procesos protegidos
                    }

                    try
                    {
                        threadsText = proc.Threads.Count.ToString();
                    }
                    catch
                    {
                        // Ignorar en procesos protegidos
                    }

                    try
                    {
                        startTimeText = proc.StartTime.ToString("yyyy-MM-dd HH:mm:ss");
                    }
                    catch
                    {
                        // Normal en procesos del sistema o sin privilegios elevados
                    }

                    try
                    {
                        string? path = proc.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            exePath = path;
                        }
                    }
                    catch
                    {
                        // Normal en procesos de 64/32 bits o protegidos por el sistema
                    }

                    try
                    {
                        if (!string.IsNullOrWhiteSpace(proc.MainWindowTitle))
                        {
                            mainWindow = proc.MainWindowTitle.Trim();
                        }
                    }
                    catch
                    {
                        // Ignorar si no es accesible
                    }

                    items.Add(new RunningProcessInfo
                    {
                        ProcessId = pid,
                        ProcessName = name,
                        MemoryMb = memMb,
                        MemoryFormatted = memFormatted,
                        ThreadsCount = threadsText,
                        StartTimeFormatted = startTimeText,
                        ExecutablePath = exePath,
                        WindowTitle = mainWindow
                    });
                }
            }

            List<RunningProcessInfo> ordered = items
                .OrderByDescending(p => p.MemoryMb)
                .ThenBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase)
                .Select((p, idx) => new RunningProcessInfo
                {
                    Index = idx + 1,
                    ProcessId = p.ProcessId,
                    ProcessName = p.ProcessName,
                    MemoryMb = p.MemoryMb,
                    MemoryFormatted = p.MemoryFormatted,
                    ThreadsCount = p.ThreadsCount,
                    StartTimeFormatted = p.StartTimeFormatted,
                    ExecutablePath = p.ExecutablePath,
                    WindowTitle = p.WindowTitle
                })
                .ToList();

            double totalMb = ordered.Sum(p => p.MemoryMb);
            string totalFormatted = totalMb >= 1024
                ? $"{totalMb / 1024.0:0.00} GB"
                : $"{totalMb:0.0} MB";

            return new ProcessAuditSnapshot
            {
                TotalProcesses = ordered.Count,
                TotalMemoryMb = totalMb,
                TotalMemoryFormatted = totalFormatted,
                Processes = ordered
            };
        });
    }
}