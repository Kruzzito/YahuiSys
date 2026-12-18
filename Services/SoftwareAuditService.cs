using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using YahuiSys.Models;

namespace YahuiSys.Services;

public sealed class SoftwareAuditService
{
    private static readonly string[] UninstallRegistryPaths =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    public async Task<SoftwareAuditResult> GetSoftwareAuditAsync()
    {
        return await Task.Run(() =>
        {
            var installedMap = new Dictionary<string, InstalledSoftwareInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (string subKeyPath in UninstallRegistryPaths)
            {
                ReadUninstallHive(Registry.LocalMachine, subKeyPath, installedMap);
            }
            ReadUninstallHive(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", installedMap);

            List<InstalledSoftwareInfo> installedList = installedMap.Values
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .Select((item, idx) => new InstalledSoftwareInfo
                {
                    No = idx + 1,
                    Name = item.Name,
                    Version = item.Version,
                    InstallDateFormatted = item.InstallDateFormatted,
                    LastUpdateDateFormatted = item.LastUpdateDateFormatted,
                    LicenseOrSerial = item.LicenseOrSerial,
                    Publisher = item.Publisher,
                    InstallLocation = item.InstallLocation,
                    UninstallString = item.UninstallString
                })
                .ToList();

            List<UninstalledSoftwareTraceInfo> uninstalledList = DetectUninstalledTraces(installedList);

            return new SoftwareAuditResult
            {
                InstalledPrograms = installedList,
                UninstalledPrograms = uninstalledList
            };
        });
    }

    public async Task<(bool Success, string Message)> UninstallProgramAsync(InstalledSoftwareInfo program)
    {
        if (string.IsNullOrWhiteSpace(program.UninstallString))
        {
            return (false, $"El programa '{program.Name}' no tiene un comando de desinstalación registrado.");
        }

        return await Task.Run(() =>
        {
            try
            {
                string rawCmd = NormalizeMsiUninstallCommand(program.UninstallString.Trim());
                (string fileName, string arguments) = ParseCommandLine(rawCmd);

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    return (false, "No se pudo interpretar el comando de desinstalación.");
                }

                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = true
                };

                using Process? proc = Process.Start(psi);
                proc?.WaitForExit();

                return (true, $"Proceso de desinstalación finalizado para '{program.Name}'.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al desinstalar '{program.Name}': {ex.Message}");
            }
        });
    }

    public async Task<(bool Success, string Message)> RemoveSoftwareTracesAsync(UninstalledSoftwareTraceInfo trace)
    {
        return await Task.Run(() =>
        {
            int removedEntries = 0;
            int skippedEntries = 0;

            HashSet<string> activeFolders = BuildActiveProtectedPathsSet([]);
            List<string> allCandidatePaths = [.. trace.CandidatePaths];
            if (allCandidatePaths.Count == 0 && !string.IsNullOrWhiteSpace(trace.Name))
            {
                allCandidatePaths.AddRange(FindCandidateResidualPaths(trace.Name, activeFolders));
            }

            foreach (string path in allCandidatePaths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!IsSafeResidualPath(path) || IsPathOwnedByActiveSoftware(path, activeFolders))
                {
                    skippedEntries++;
                    continue;
                }

                if (DeletePathRecursivelySafe(path))
                {
                    removedEntries++;
                }
                else
                {
                    skippedEntries++;
                }
            }

            if (!string.IsNullOrWhiteSpace(trace.RegistryKeyPath) && IsSafeRegistryKey(trace.RegistryKeyPath))
            {
                if (DeleteRegistryTreeSafe(trace.RegistryKeyPath))
                {
                    removedEntries++;
                }
                else
                {
                    skippedEntries++;
                }
            }

            if (removedEntries == 0 && skippedEntries == 0)
            {
                return (true, $"No quedaban rastros en disco ni registro para '{trace.Name}'; el elemento se retiró de la lista.");
            }

            string msg = $"Rastros procesados para '{trace.Name}': {removedEntries} eliminado(s)" +
                         (skippedEntries > 0 ? $", {skippedEntries} bloqueado(s) o en uso por Windows." : ".");

            return (true, msg);
        });
    }

    private static string NormalizeMsiUninstallCommand(string cmd)
    {
        if (cmd.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            return Regex.Replace(cmd, @"(?i)(?<=\s|^)/I(?=\{)", "/X");
        }
        return cmd;
    }

    private static bool DeletePathRecursivelySafe(string targetPath)
    {
        try
        {
            if (File.Exists(targetPath))
            {
                File.SetAttributes(targetPath, FileAttributes.Normal);
                File.Delete(targetPath);
                return !File.Exists(targetPath);
            }

            if (!Directory.Exists(targetPath))
            {
                return true;
            }

            ClearReadOnlyAttributes(targetPath);
            Directory.Delete(targetPath, recursive: true);

            if (!Directory.Exists(targetPath))
            {
                return true;
            }

            foreach (string file in Directory.EnumerateFiles(targetPath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
                catch
                {
                    // Archivo en uso por el sistema.
                }
            }

            return !Directory.EnumerateFileSystemEntries(targetPath).Any();
        }
        catch
        {
            return false;
        }
    }

    private static void ClearReadOnlyAttributes(string folderPath)
    {
        try
        {
            var rootInfo = new DirectoryInfo(folderPath);
            if (rootInfo.Exists)
            {
                rootInfo.Attributes = FileAttributes.Normal;
            }

            foreach (string file in Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
                catch
                {
                    // Ignorado.
                }
            }

            foreach (string dir in Directory.EnumerateDirectories(folderPath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(dir, FileAttributes.Normal);
                }
                catch
                {
                    // Ignorado.
                }
            }
        }
        catch
        {
            // Ignorado.
        }
    }

    private static void ReadUninstallHive(
        RegistryKey rootKey,
        string subKeyPath,
        Dictionary<string, InstalledSoftwareInfo> target)
    {
        try
        {
            using RegistryKey? key = rootKey.OpenSubKey(subKeyPath);
            if (key is null)
            {
                return;
            }

            foreach (string subKeyName in key.GetSubKeyNames())
            {
                try
                {
                    using RegistryKey? appKey = key.OpenSubKey(subKeyName);
                    if (appKey is null)
                    {
                        continue;
                    }

                    string? displayName = appKey.GetValue("DisplayName")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(displayName))
                    {
                        continue;
                    }

                    int systemComponent = appKey.GetValue("SystemComponent") is int sc ? sc : 0;
                    string? releaseType = appKey.GetValue("ReleaseType")?.ToString();
                    if (systemComponent == 1 && string.IsNullOrWhiteSpace(releaseType))
                    {
                        continue;
                    }

                    string version = CleanOrDefault(appKey.GetValue("DisplayVersion")?.ToString());
                    string installDate = FormatInstallDate(appKey.GetValue("InstallDate")?.ToString());

                    string lastUpdate = "No disponible";
                    string? rawModified = appKey.GetValue("EstimatedSize") is not null
                        ? appKey.GetValue("InstallDate")?.ToString()
                        : null;
                    if (!string.IsNullOrWhiteSpace(rawModified))
                    {
                        lastUpdate = FormatInstallDate(rawModified);
                    }

                    string? license = appKey.GetValue("ProductKey")?.ToString()
                                      ?? appKey.GetValue("CDKey")?.ToString()
                                      ?? appKey.GetValue("SerialNumber")?.ToString()
                                      ?? appKey.GetValue("LicenseKey")?.ToString();
                    string licenseFormatted = CleanOrDefault(license);

                    string publisher = CleanOrDefault(appKey.GetValue("Publisher")?.ToString());
                    string installLocation = appKey.GetValue("InstallLocation")?.ToString()?.Trim() ?? string.Empty;
                    string uninstallString = appKey.GetValue("QuietUninstallString")?.ToString()?.Trim()
                                           ?? appKey.GetValue("UninstallString")?.ToString()?.Trim()
                                           ?? string.Empty;

                    string dedupeKey = $"{displayName}|{version}".ToLowerInvariant();
                    if (!target.ContainsKey(dedupeKey))
                    {
                        target[dedupeKey] = new InstalledSoftwareInfo
                        {
                            Name = displayName,
                            Version = version,
                            InstallDateFormatted = installDate,
                            LastUpdateDateFormatted = lastUpdate,
                            LicenseOrSerial = licenseFormatted,
                            Publisher = publisher,
                            InstallLocation = installLocation,
                            UninstallString = uninstallString
                        };
                    }
                }
                catch
                {
                    // Ignora subclave individual sin permisos.
                }
            }
        }
        catch
        {
            // Ignora rama sin permisos.
        }
    }

    private static List<UninstalledSoftwareTraceInfo> DetectUninstalledTraces(
        List<InstalledSoftwareInfo> installedPrograms)
    {
        var activeNames = installedPrograms
            .Select(p => NormalizeName(p.Name))
            .Where(n => n.Length >= 3)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var activePublishers = installedPrograms
            .Select(p => NormalizeName(p.Publisher))
            .Where(n => n.Length >= 4 && n != "nodisponible")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        HashSet<string> activeProtectedPaths = BuildActiveProtectedPathsSet(installedPrograms);

        var traces = new List<UninstalledSoftwareTraceInfo>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Claves explícitamente marcadas como IsRemoved = 1 en el Registro
        foreach (string subKeyPath in UninstallRegistryPaths)
        {
            try
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKeyPath);
                if (key is null) continue;

                foreach (string subKeyName in key.GetSubKeyNames())
                {
                    try
                    {
                        using RegistryKey? appKey = key.OpenSubKey(subKeyName);
                        if (appKey is null) continue;

                        string? name = appKey.GetValue("DisplayName")?.ToString()?.Trim();
                        if (string.IsNullOrWhiteSpace(name)) continue;

                        int isRemoved = appKey.GetValue("IsRemoved") is int r ? r : 0;
                        if (isRemoved != 1) continue;

                        string norm = NormalizeName(name);
                        if (activeNames.Contains(norm)) continue;

                        string fullRegPath = $@"HKEY_LOCAL_MACHINE\{subKeyPath}\{subKeyName}";
                        if (!seenKeys.Add(fullRegPath)) continue;

                        List<string> paths = FindCandidateResidualPaths(name, activeProtectedPaths);
                        traces.Add(new UninstalledSoftwareTraceInfo
                        {
                            Name = name,
                            Publisher = CleanOrDefault(appKey.GetValue("Publisher")?.ToString()),
                            LastKnownVersion = CleanOrDefault(appKey.GetValue("DisplayVersion")?.ToString()),
                            DetectedDateFormatted = FormatInstallDate(appKey.GetValue("InstallDate")?.ToString()),
                            RegistryKeyPath = fullRegPath,
                            CandidatePaths = paths,
                            TracesSummary = $"{paths.Count} carpeta(s) residual(es) + registro"
                        });
                    }
                    catch
                    {
                        // Ignorado de forma segura.
                    }
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }
        }

        // 2. Carpetas huérfanas verificadas (cruzadas con InstallLocation, servicios, procesos y fabricantes activos)
        string[] scanRoots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
        ];

        foreach (string root in scanRoots.Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r)))
        {
            IEnumerable<string> dirs = [];
            try
            {
                dirs = Directory.EnumerateDirectories(root);
            }
            catch
            {
                // Ignorado de forma segura.
            }

            foreach (string dir in dirs)
            {
                try
                {
                    string folderName = Path.GetFileName(dir);
                    if (string.IsNullOrWhiteSpace(folderName) ||
                        IsSystemOrProtectedFolderName(folderName) ||
                        IsKnownVendorOrSystemSuiteFolder(folderName))
                    {
                        continue;
                    }

                    string normFolder = NormalizeName(folderName);
                    if (normFolder.Length < 3 ||
                        activeNames.Contains(normFolder) ||
                        activePublishers.Contains(normFolder) ||
                        activeNames.Any(a => a.Contains(normFolder, StringComparison.OrdinalIgnoreCase) ||
                                             normFolder.Contains(a, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    // Si alguna app activa, servicio o ejecutable en ejecución vive dentro de esta carpeta, NO es residual
                    if (IsPathOwnedByActiveSoftware(dir, activeProtectedPaths) ||
                        ContainsRunningProcessExecutable(dir))
                    {
                        continue;
                    }

                    if (!seenKeys.Add(dir))
                    {
                        continue;
                    }

                    DateTime lastWrite = Directory.GetLastWriteTime(dir);
                    traces.Add(new UninstalledSoftwareTraceInfo
                    {
                        Name = folderName,
                        Publisher = "No disponible",
                        LastKnownVersion = "No disponible",
                        DetectedDateFormatted = lastWrite.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        RegistryKeyPath = string.Empty,
                        CandidatePaths = [dir],
                        TracesSummary = $"Carpeta residual en {root}"
                    });
                }
                catch
                {
                    // Ignorado de forma segura.
                }
            }
        }

        return traces
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select((item, idx) => new UninstalledSoftwareTraceInfo
            {
                No = idx + 1,
                Name = item.Name,
                Publisher = item.Publisher,
                LastKnownVersion = item.LastKnownVersion,
                DetectedDateFormatted = item.DetectedDateFormatted,
                RegistryKeyPath = item.RegistryKeyPath,
                CandidatePaths = item.CandidatePaths,
                TracesSummary = item.TracesSummary
            })
            .ToList();
    }

    private static HashSet<string> BuildActiveProtectedPathsSet(List<InstalledSoftwareInfo> installedPrograms)
    {
        var protectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddPathAndParents(string? rawPath)
        {
            string? cleaned = ExtractFileSystemPath(rawPath);
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return;
            }

            try
            {
                string full = Path.GetFullPath(cleaned).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (File.Exists(full))
                {
                    full = Path.GetDirectoryName(full) ?? full;
                }

                protectedPaths.Add(full);

                // Registrar también el contenedor directo bajo Program Files / ProgramData (ej. "NVIDIA Corporation", "Adobe")
                string[] roots =
                [
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                ];

                foreach (string root in roots.Where(r => !string.IsNullOrWhiteSpace(r)))
                {
                    string normRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (full.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        string relative = full[normRoot.Length..];
                        string firstSegment = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(firstSegment))
                        {
                            protectedPaths.Add(Path.Combine(root, firstSegment));
                        }
                    }
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }
        }

        // 1. Rutas de programas instalados conocidos
        foreach (InstalledSoftwareInfo prog in installedPrograms)
        {
            AddPathAndParents(prog.InstallLocation);
            AddPathAndParents(prog.UninstallString);
        }

        // 2. Releer registro Uninstall si se invocó desde RemoveSoftwareTracesAsync
        if (installedPrograms.Count == 0)
        {
            foreach (string subKeyPath in UninstallRegistryPaths)
            {
                try
                {
                    using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKeyPath);
                    if (key is null) continue;

                    foreach (string sub in key.GetSubKeyNames())
                    {
                        using RegistryKey? appKey = key.OpenSubKey(sub);
                        if (appKey is null) continue;
                        AddPathAndParents(appKey.GetValue("InstallLocation")?.ToString());
                        AddPathAndParents(appKey.GetValue("DisplayIcon")?.ToString());
                        AddPathAndParents(appKey.GetValue("UninstallString")?.ToString());
                    }
                }
                catch
                {
                    // Ignorado.
                }
            }
        }

        // 3. Servicios activos/registrados en Windows (protege drivers, agentes, antivirus, etc.)
        try
        {
            using RegistryKey? servicesKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            if (servicesKey is not null)
            {
                foreach (string svcName in servicesKey.GetSubKeyNames())
                {
                    try
                    {
                        using RegistryKey? svc = servicesKey.OpenSubKey(svcName);
                        string? imgPath = svc?.GetValue("ImagePath")?.ToString();
                        AddPathAndParents(imgPath);
                    }
                    catch
                    {
                        // Ignorado.
                    }
                }
            }
        }
        catch
        {
            // Ignorado.
        }

        // 4. App Paths registrados
        try
        {
            using RegistryKey? appPathsKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
            if (appPathsKey is not null)
            {
                foreach (string exeKeyName in appPathsKey.GetSubKeyNames())
                {
                    try
                    {
                        using RegistryKey? exeKey = appPathsKey.OpenSubKey(exeKeyName);
                        AddPathAndParents(exeKey?.GetValue(null)?.ToString());
                        AddPathAndParents(exeKey?.GetValue("Path")?.ToString());
                    }
                    catch
                    {
                        // Ignorado.
                    }
                }
            }
        }
        catch
        {
            // Ignorado.
        }

        return protectedPaths;
    }

    private static string? ExtractFileSystemPath(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return null;
        }

        string expanded = Environment.ExpandEnvironmentVariables(rawValue.Trim());
        if (expanded.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            expanded = expanded[4..];
        }

        Match driveMatch = Regex.Match(expanded, @"([a-zA-Z]:\\[^""<>|*?]+)");
        if (!driveMatch.Success)
        {
            return null;
        }

        string candidate = driveMatch.Groups[1].Value.Trim();
        int commaIdx = candidate.IndexOf(',');
        if (commaIdx > 0)
        {
            candidate = candidate[..commaIdx].Trim();
        }

        // Si viene con argumentos después de .exe / .msi / .dll, recortar hasta la extensión
        Match exeMatch = Regex.Match(candidate, @"^(.+?\.(?:exe|dll|sys|msi|bat|cmd))(?:\s|$)", RegexOptions.IgnoreCase);
        if (exeMatch.Success)
        {
            candidate = exeMatch.Groups[1].Value;
        }

        return candidate;
    }

    private static bool IsPathOwnedByActiveSoftware(string candidateFolder, HashSet<string> activeProtectedPaths)
    {
        try
        {
            string fullCandidate = Path.GetFullPath(candidateFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string candidatePrefix = fullCandidate + Path.DirectorySeparatorChar;

            foreach (string activePath in activeProtectedPaths)
            {
                if (activePath.Equals(fullCandidate, StringComparison.OrdinalIgnoreCase) ||
                    activePath.StartsWith(candidatePrefix, StringComparison.OrdinalIgnoreCase) ||
                    fullCandidate.StartsWith(activePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    private static bool ContainsRunningProcessExecutable(string folderPath)
    {
        try
        {
            string fullFolder = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (Process proc in Process.GetProcesses())
            {
                using (proc)
                {
                    try
                    {
                        string? exe = proc.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(exe) &&
                            exe.StartsWith(fullFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                    catch
                    {
                        // Proceso protegido.
                    }
                }
            }
        }
        catch
        {
            // Ignorado.
        }

        return false;
    }

    private static List<string> FindCandidateResidualPaths(string programName, HashSet<string> activeProtectedPaths)
    {
        var result = new List<string>();
        string normTarget = NormalizeName(programName);
        if (normTarget.Length < 4) return result;

        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        ];

        foreach (string root in roots.Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r)))
        {
            try
            {
                foreach (string dir in Directory.EnumerateDirectories(root))
                {
                    string name = Path.GetFileName(dir);
                    if (!IsSystemOrProtectedFolderName(name) &&
                        !IsKnownVendorOrSystemSuiteFolder(name) &&
                        NormalizeName(name).Equals(normTarget, StringComparison.OrdinalIgnoreCase) &&
                        IsSafeResidualPath(dir) &&
                        !IsPathOwnedByActiveSoftware(dir, activeProtectedPaths) &&
                        !ContainsRunningProcessExecutable(dir))
                    {
                        result.Add(dir);
                    }
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool IsSafeResidualPath(string path)
    {
        try
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string winDir = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (full.Equals(winDir, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(winDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string[] forbiddenRoots =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            ];

            if (forbiddenRoots.Any(r => !string.IsNullOrWhiteSpace(r) &&
                full.Equals(Path.GetFullPath(r).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            string name = Path.GetFileName(full);
            return !string.IsNullOrWhiteSpace(name) &&
                   !IsSystemOrProtectedFolderName(name) &&
                   !IsKnownVendorOrSystemSuiteFolder(name);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsKnownVendorOrSystemSuiteFolder(string folderName)
    {
        string[] vendorAndSystemFolders =
        [
            "Adobe", "AMD", "Apple", "ASUS", "Dell", "HP", "Hewlett-Packard", "Intel",
            "Lenovo", "Logitech", "NVIDIA", "NVIDIA Corporation", "Oracle", "Realtek",
            "Samsung", "Steam", "Valve", "dotnet", "Package Cache", "USOPrivate",
            "USOShared", "regid.1991-06.com.microsoft", "Microsoft Visual Studio",
            "Microsoft SDKs", "Microsoft SQL Server", "Windows NT", "Windows Mail",
            "Windows Media Player", "Windows Photo Viewer", "Windows Portable Devices",
            "Windows Sidebar", "ModifiableWindowsApps", "Uninstall Information"
        ];
        return vendorAndSystemFolders.Any(v => v.Equals(folderName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSystemOrProtectedFolderName(string folderName)
    {
        string[] protectedNames =
        [
            "Windows", "System32", "SysWOW64", "WinSxS", "Microsoft", "Microsoft.NET",
            "Common Files", "WindowsApps", "Packages", "Temp", "Assembly", "Reference Assemblies",
            "Windows Defender", "Windows Security", "Internet Explorer", "Desktop", "Documents", "Downloads"
        ];
        return protectedNames.Any(p => p.Equals(folderName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSafeRegistryKey(string regPath)
    {
        if (string.IsNullOrWhiteSpace(regPath)) return false;

        string[] unsafeSegments =
        [
            @"\Microsoft\Windows",
            @"\Microsoft\Windows NT",
            @"\Classes",
            @"\Policies",
            @"\Services"
        ];

        return !unsafeSegments.Any(u => regPath.Contains(u, StringComparison.OrdinalIgnoreCase));
    }

    private static bool DeleteRegistryTreeSafe(string fullRegPath)
    {
        try
        {
            if (fullRegPath.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase))
            {
                string rel = fullRegPath[@"HKEY_LOCAL_MACHINE\".Length..];
                Registry.LocalMachine.DeleteSubKeyTree(rel, throwOnMissingSubKey: false);
                return true;
            }

            if (fullRegPath.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase))
            {
                string rel = fullRegPath[@"HKEY_CURRENT_USER\".Length..];
                Registry.CurrentUser.DeleteSubKeyTree(rel, throwOnMissingSubKey: false);
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static (string FileName, string Arguments) ParseCommandLine(string cmd)
    {
        cmd = cmd.Trim();
        if (cmd.StartsWith('"'))
        {
            int endQuote = cmd.IndexOf('"', 1);
            if (endQuote > 1)
            {
                string exe = cmd[1..endQuote];
                string args = cmd[(endQuote + 1)..].Trim();
                return (exe, args);
            }
        }

        int spaceIdx = cmd.IndexOf(' ');
        if (spaceIdx > 0)
        {
            return (cmd[..spaceIdx], cmd[(spaceIdx + 1)..].Trim());
        }

        return (cmd, string.Empty);
    }

    private static string FormatInstallDate(string? rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
        {
            return "No disponible";
        }

        string clean = rawDate.Trim();
        if (clean.Length == 8 &&
            DateTime.TryParseExact(clean, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
        {
            return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return clean;
    }

    private static string NormalizeName(string value) =>
        new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string CleanOrDefault(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "No disponible" : value.Trim();
}