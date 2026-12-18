using System.IO;
using System.Management;
using YahuiSys.Models;
using YahuiSys.Utils;

namespace YahuiSys.Services;

public sealed class MiPcDetailsService
{
    private static readonly System.Management.EnumerationOptions FastWmiOptions = new()
    {
        ReturnImmediately = true,
        Rewindable = false
    };

    private static readonly System.IO.EnumerationOptions FastFileOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public async Task<RamInfoSummary> GetRamInfoAsync()
    {
        return await Task.Run(() =>
        {
            long totalBytes = 0;
            long availableBytes = 0;
            int totalSlots = 0;
            var modules = new List<RamModuleInfo>();

            try
            {
                using var osSearcher = new ManagementObjectSearcher(
                    "SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem");
                osSearcher.Options = FastWmiOptions;

                foreach (ManagementObject obj in osSearcher.Get())
                {
                    if (ulong.TryParse(obj["TotalVisibleMemorySize"]?.ToString(), out ulong totalKb))
                    {
                        totalBytes = (long)(totalKb * 1024UL);
                    }
                    if (ulong.TryParse(obj["FreePhysicalMemory"]?.ToString(), out ulong freeKb))
                    {
                        availableBytes = (long)(freeKb * 1024UL);
                    }
                    break;
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }

            try
            {
                using var arraySearcher = new ManagementObjectSearcher(
                    "SELECT MemoryDevices FROM Win32_PhysicalMemoryArray");
                arraySearcher.Options = FastWmiOptions;

                foreach (ManagementObject obj in arraySearcher.Get())
                {
                    if (int.TryParse(obj["MemoryDevices"]?.ToString(), out int devices))
                    {
                        totalSlots += devices;
                    }
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }

            try
            {
                using var memSearcher = new ManagementObjectSearcher(
                    "SELECT DeviceLocator, BankLabel, Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, FormFactor, Manufacturer, PartNumber, SerialNumber FROM Win32_PhysicalMemory");
                memSearcher.Options = FastWmiOptions;

                int idx = 1;
                foreach (ManagementObject obj in memSearcher.Get())
                {
                    long capacity = long.TryParse(obj["Capacity"]?.ToString(), out long c) ? c : 0;
                    string slot = SystemFormatHelper.CleanValue(
                        obj["DeviceLocator"]?.ToString(),
                        SystemFormatHelper.CleanValue(obj["BankLabel"]?.ToString(), $"Ranura {idx}"));

                    string speedRaw = obj["ConfiguredClockSpeed"]?.ToString()
                                      ?? obj["Speed"]?.ToString()
                                      ?? string.Empty;
                    string speed = int.TryParse(speedRaw, out int mhz) && mhz > 0
                        ? $"{mhz} MHz"
                        : "No disponible";

                    string memType = DecodeMemoryType(obj["SMBIOSMemoryType"]);
                    string formFactor = DecodeFormFactor(obj["FormFactor"]);

                    modules.Add(new RamModuleInfo
                    {
                        SlotLabel = slot,
                        CapacityFormatted = capacity > 0 ? SystemFormatHelper.FormatBytes(capacity) : "No disponible",
                        SpeedMhz = speed,
                        MemoryType = memType,
                        FormFactor = formFactor,
                        Manufacturer = SystemFormatHelper.CleanValue(obj["Manufacturer"]?.ToString()),
                        PartNumber = SystemFormatHelper.CleanValue(obj["PartNumber"]?.ToString()),
                        SerialNumber = SystemFormatHelper.CleanValue(obj["SerialNumber"]?.ToString())
                    });
                    idx++;
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }

            if (totalBytes <= 0 && modules.Count > 0)
            {
                // Respaldo por si Win32_OperatingSystem no reportó memoria total
                totalBytes = availableBytes;
            }

            long usedBytes = Math.Max(0, totalBytes - availableBytes);
            double totalGb = totalBytes / (1024.0 * 1024.0 * 1024.0);
            double usedGb = usedBytes / (1024.0 * 1024.0 * 1024.0);
            double availGb = availableBytes / (1024.0 * 1024.0 * 1024.0);

            double usedPct = totalBytes > 0 ? (usedBytes * 100.0 / totalBytes) : 0;
            double availPct = totalBytes > 0 ? (availableBytes * 100.0 / totalBytes) : 0;

            string slotsSummary = totalSlots > 0
                ? $"{modules.Count} de {totalSlots} ranuras usadas"
                : $"{modules.Count} módulo(s) detectado(s)";

            return new RamInfoSummary
            {
                TotalPhysicalMemory = SystemFormatHelper.FormatBytes(totalBytes),
                UsedPhysicalMemory = SystemFormatHelper.FormatBytes(usedBytes),
                AvailablePhysicalMemory = SystemFormatHelper.FormatBytes(availableBytes),
                TotalMemoryValue = Math.Max(1.0, totalGb),
                UsedMemoryValue = usedGb,
                AvailableMemoryValue = availGb,
                UsedPercentageLabel = $"{usedPct:0.0}%",
                AvailablePercentageLabel = $"{availPct:0.0}%",
                SlotsSummary = slotsSummary,
                Modules = modules
            };
        });
    }

    public async Task<List<StorageDeviceInfo>> GetStorageDevicesAsync()
    {
        return await Task.Run(() =>
        {
            var devices = new List<StorageDeviceInfo>();

            // 1. Discos físicos vía WMI
            try
            {
                using var diskSearcher = new ManagementObjectSearcher(
                    "SELECT Model, InterfaceType, MediaType, Size, SerialNumber, Status FROM Win32_DiskDrive");
                diskSearcher.Options = FastWmiOptions;

                foreach (ManagementObject obj in diskSearcher.Get())
                {
                    long size = long.TryParse(obj["Size"]?.ToString(), out long s) ? s : 0;
                    string model = SystemFormatHelper.CleanValue(obj["Model"]?.ToString(), "Disco físico");
                    string iface = SystemFormatHelper.CleanValue(obj["InterfaceType"]?.ToString());
                    string media = SystemFormatHelper.CleanValue(obj["MediaType"]?.ToString(), "Disco");

                    devices.Add(new StorageDeviceInfo
                    {
                        Name = model,
                        Kind = media.Contains("removable", StringComparison.OrdinalIgnoreCase) ||
                               iface.Equals("USB", StringComparison.OrdinalIgnoreCase)
                            ? "USB / Extraíble"
                            : "Disco físico",
                        InterfaceOrBus = iface,
                        FileSystem = "—",
                        TotalSizeFormatted = size > 0 ? SystemFormatHelper.FormatBytes(size) : "No disponible",
                        FreeSpaceFormatted = "—",
                        UsedSpaceFormatted = "—",
                        UsedPercentage = 0,
                        UsageSummaryLabel = "Unidad física",
                        ShowUsageBar = false,
                        SerialNumber = SystemFormatHelper.CleanValue(obj["SerialNumber"]?.ToString()),
                        Status = SystemFormatHelper.CleanValue(obj["Status"]?.ToString(), "OK")
                    });
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }

            // 2. Volúmenes / unidades lógicas
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady)
                    {
                        continue;
                    }

                    long total = drive.TotalSize;
                    long free = drive.AvailableFreeSpace;
                    long used = Math.Max(0, total - free);
                    double usedPct = total > 0 ? (used * 100.0 / total) : 0;

                    string label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                        ? drive.Name
                        : $"{drive.Name} ({drive.VolumeLabel})";

                    string kind = drive.DriveType switch
                    {
                        DriveType.Fixed => "Volumen local",
                        DriveType.Removable => "USB / Extraíble",
                        DriveType.Network => "Unidad de red",
                        DriveType.CDRom => "Óptica (CD/DVD)",
                        _ => "Unidad"
                    };

                    devices.Add(new StorageDeviceInfo
                    {
                        Name = label,
                        Kind = kind,
                        InterfaceOrBus = "Lógico",
                        FileSystem = SystemFormatHelper.CleanValue(drive.DriveFormat),
                        TotalSizeFormatted = SystemFormatHelper.FormatBytes(total),
                        FreeSpaceFormatted = SystemFormatHelper.FormatBytes(free),
                        UsedSpaceFormatted = SystemFormatHelper.FormatBytes(used),
                        UsedPercentage = usedPct,
                        UsageSummaryLabel = $"{usedPct:0.0}% usado ({SystemFormatHelper.FormatBytes(used)} / {SystemFormatHelper.FormatBytes(total)})",
                        ShowUsageBar = true,
                        SerialNumber = "—",
                        Status = "OK"
                    });
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }

            return devices;
        });
    }

    public async Task<(SystemFolderSummary WindowsFolder, List<TrackedFolderInfo> UserFolders)> GetSystemAndUserFoldersAsync()
    {
        return await Task.Run(() =>
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            long winBytes = ComputeFolderSizeBytesSafe(winDir);

            var windowsSummary = new SystemFolderSummary
            {
                FolderPath = winDir,
                TotalSizeFormatted = SystemFormatHelper.FormatBytes(winBytes),
                Notes = "Cálculo profundo completado (excluye enlaces simbólicos y archivos sin permisos)."
            };

            var userFolders = new List<TrackedFolderInfo>();
            string usersRoot = Directory.GetParent(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))?.FullName
                               ?? @"C:\Users";

            if (Directory.Exists(usersRoot))
            {
                string[] skipProfiles = ["All Users", "Default", "Default User", "Public"];
                foreach (string profileDir in Directory.EnumerateDirectories(usersRoot))
                {
                    try
                    {
                        string profileName = Path.GetFileName(profileDir);
                        if (skipProfiles.Any(s => s.Equals(profileName, StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        var (totalBytes, fileCount) = ComputeFolderSizeAndCountSafe(profileDir);
                        long totalKb = totalBytes / 1024;

                        userFolders.Add(new TrackedFolderInfo
                        {
                            Title = profileName,
                            FolderPath = profileDir,
                            TotalSizeKb = totalKb,
                            TotalSizeKbFormatted = $"{totalKb:N0} KB",
                            FileCount = fileCount,
                            Notes = "Perfil de usuario detectado (limpieza segura disponible solo para temporales y caché)."
                        });
                    }
                    catch
                    {
                        // Omitir perfiles sin acceso.
                    }
                }
            }

            return (windowsSummary, userFolders);
        });
    }

    public async Task<TrackedFolderInfo> CleanSafeUserTempAndCacheAsync(TrackedFolderInfo targetFolder)
    {
        return await Task.Run(() =>
        {
            string[] safeRelativeSubfolders =
            [
                @"AppData\Local\Temp",
                @"AppData\Local\Microsoft\Windows\INetCache",
                @"AppData\Local\Google\Chrome\User Data\Default\Cache",
                @"AppData\Local\Microsoft\Edge\User Data\Default\Cache"
            ];

            int deletedFiles = 0;
            long freedBytes = 0;

            foreach (string rel in safeRelativeSubfolders)
            {
                string fullSub = Path.Combine(targetFolder.FolderPath, rel);
                if (!Directory.Exists(fullSub))
                {
                    continue;
                }

                var (dCount, fBytes) = DeleteFilesSafelyIterative(fullSub);
                deletedFiles += dCount;
                freedBytes += fBytes;
            }

            var (newBytes, newCount) = ComputeFolderSizeAndCountSafe(targetFolder.FolderPath);
            long newKb = newBytes / 1024;

            return new TrackedFolderInfo
            {
                Title = targetFolder.Title,
                FolderPath = targetFolder.FolderPath,
                TotalSizeKb = newKb,
                TotalSizeKbFormatted = $"{newKb:N0} KB",
                FileCount = newCount,
                Notes = targetFolder.Notes,
                LastCleanMessage = $"Limpiados {deletedFiles} archivo(s) ({SystemFormatHelper.FormatBytes(freedBytes)} liberados)."
            };
        });
    }

    private static long ComputeFolderSizeBytesSafe(string rootPath)
    {
        long total = 0;
        if (!Directory.Exists(rootPath))
        {
            return 0;
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(rootPath, "*", FastFileOptions))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // Omitir archivo inaccesible.
                }
            }
        }
        catch
        {
            // Ignorado.
        }

        return total;
    }

    private static (long Bytes, int Count) ComputeFolderSizeAndCountSafe(string rootPath)
    {
        long total = 0;
        int count = 0;
        if (!Directory.Exists(rootPath))
        {
            return (0, 0);
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(rootPath, "*", FastFileOptions))
            {
                try
                {
                    total += new FileInfo(file).Length;
                    count++;
                }
                catch
                {
                    // Omitir archivo inaccesible.
                }
            }
        }
        catch
        {
            // Ignorado.
        }

        return (total, count);
    }

    private static (int DeletedCount, long FreedBytes) DeleteFilesSafelyIterative(string folderPath)
    {
        int deleted = 0;
        long freed = 0;

        var dirs = new Stack<string>();
        dirs.Push(folderPath);

        while (dirs.Count > 0)
        {
            string current = dirs.Pop();
            try
            {
                foreach (string subDir in Directory.EnumerateDirectories(current))
                {
                    var di = new DirectoryInfo(subDir);
                    if ((di.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        dirs.Push(subDir);
                    }
                }
            }
            catch
            {
                // Ignorar directorios protegidos.
            }

            try
            {
                foreach (string file in Directory.EnumerateFiles(current))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        long len = fi.Length;
                        fi.IsReadOnly = false;
                        fi.Delete();
                        deleted++;
                        freed += len;
                    }
                    catch
                    {
                        // Archivo en uso.
                    }
                }
            }
            catch
            {
                // Ignorar acceso denegado.
            }
        }

        return (deleted, freed);
    }

    private static string DecodeMemoryType(object? raw)
    {
        if (!int.TryParse(raw?.ToString(), out int code))
        {
            return "No disponible";
        }

        return code switch
        {
            20 => "DDR",
            21 => "DDR2",
            24 => "DDR3",
            26 => "DDR4",
            34 => "DDR5",
            _ => "Desconocido"
        };
    }

    private static string DecodeFormFactor(object? raw)
    {
        if (!int.TryParse(raw?.ToString(), out int code))
        {
            return "No disponible";
        }

        return code switch
        {
            8 => "DIMM",
            12 => "SODIMM",
            _ => "Otro"
        };
    }
}