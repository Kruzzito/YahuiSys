using System.Diagnostics;
using System.IO;
using System.Management;
using YahuiSys.Models;
using Microsoft.Win32;

namespace YahuiSys.Services;

public sealed class HealthAuditService
{
    public Task<HealthAuditSummary> GetHealthAuditAsync()
    {
        return Task.Run(() =>
        {
            List<HealthCheckItem> checks = [];
            List<HardwareMaintenanceAdvice> hwAdvice = [];

            string uptimeText = EvaluateUptime(checks, hwAdvice);
            string batteryText = EvaluateBattery(checks, hwAdvice);
            string powerPlanText = EvaluatePowerPlan(checks, hwAdvice);
            EvaluateDiskSpace(checks, hwAdvice);
            EvaluateStartupItems(checks);
            EvaluateStoppedAutoServices(checks);
            EvaluateRecentSystemErrors(checks);
            EvaluateTempFoldersSize(checks);

            // Recomendación base de mantenimiento físico preventivo periódica
            hwAdvice.Add(new HardwareMaintenanceAdvice
            {
                Area = "Refrigeración y Limpieza Interna",
                Priority = "Preventiva",
                Title = "Limpieza de polvo, ventiladores y pasta térmica",
                Description = "En equipos de oficina o uso continuo, se recomienda limpieza interna con aire comprimido/soplador antiestático y revisión de pasta térmica cada 6 a 12 meses para evitar sobrecalentamiento y thermal throttling."
            });

            int healthy = checks.Count(c => string.Equals(c.Severity, "Correcto", StringComparison.OrdinalIgnoreCase));
            int warnings = checks.Count(c => string.Equals(c.Severity, "Atención", StringComparison.OrdinalIgnoreCase));
            int critical = checks.Count(c => string.Equals(c.Severity, "Crítico", StringComparison.OrdinalIgnoreCase));

            string overall = critical > 0
                ? "Requiere atención prioritaria"
                : warnings > 0
                    ? "Atención preventiva recomendada"
                    : "Estado saludable";

            return new HealthAuditSummary
            {
                OverallStatus = overall,
                HealthyCount = healthy,
                WarningCount = warnings,
                CriticalCount = critical,
                UptimeSummary = uptimeText,
                BatterySummary = batteryText,
                PowerPlanSummary = powerPlanText,
                Checks = checks,
                HardwareRecommendations = hwAdvice
            };
        });
    }

    private static string EvaluateUptime(List<HealthCheckItem> checks, List<HardwareMaintenanceAdvice> hwAdvice)
    {
        try
        {
            TimeSpan uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
            string formatted = $"{(int)uptime.TotalDays}d {uptime.Hours}h {uptime.Minutes}m";

            string severity = "Correcto";
            string rec = "Tiempo activo dentro de parámetros normales.";
            if (uptime.TotalDays >= 14)
            {
                severity = "Crítico";
                rec = "El equipo lleva 14 días o más encendido sin reiniciar. Se recomienda guardar trabajo y realizar un reinicio completo del sistema.";
                hwAdvice.Add(new HardwareMaintenanceAdvice
                {
                    Area = "Estabilidad Térmica y Continua",
                    Priority = "Recomendada",
                    Title = "Ciclos de apagado/reinicio y revisión de disipación",
                    Description = $"El equipo acumula {formatted} encendido. Operar sin reinicios prolongados puede acumular procesos/cachés y mantener carga térmica constante en disipadores y ventiladores."
                });
            }
            else if (uptime.TotalDays >= 7)
            {
                severity = "Atención";
                rec = "El equipo lleva más de 7 días sin reiniciar. Considere reiniciar para aplicar parches y liberar memoria/handles.";
            }

            checks.Add(new HealthCheckItem
            {
                Category = "Sistema",
                CheckName = "Tiempo activo (Uptime)",
                Severity = severity,
                CurrentValue = formatted,
                Recommendation = rec,
                MaintenanceType = "Software / Sistema"
            });

            return formatted;
        }
        catch (Exception ex)
        {
            checks.Add(new HealthCheckItem
            {
                Category = "Sistema",
                CheckName = "Tiempo activo (Uptime)",
                Severity = "Info",
                CurrentValue = "No disponible",
                Recommendation = ex.Message,
                MaintenanceType = "Software / Sistema"
            });
            return "No disponible";
        }
    }

    private static string EvaluateBattery(List<HealthCheckItem> checks, List<HardwareMaintenanceAdvice> hwAdvice)
    {
        try
        {
            using ManagementObjectSearcher searcher = new("SELECT Name, EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery");
            List<ManagementBaseObject> batteries = searcher.Get().Cast<ManagementBaseObject>().ToList();

            if (batteries.Count == 0)
            {
                checks.Add(new HealthCheckItem
                {
                    Category = "Energía",
                    CheckName = "Batería del equipo",
                    Severity = "Info",
                    CurrentValue = "No detectada (PC de escritorio / Sin batería)",
                    Recommendation = "Verificar UPS o regulador de voltaje en la toma eléctrica para mantenimiento preventivo.",
                    MaintenanceType = "Mantenimiento Físico (Hardware)"
                });
                hwAdvice.Add(new HardwareMaintenanceAdvice
                {
                    Area = "Respaldo Eléctrico",
                    Priority = "Preventiva",
                    Title = "Revisión de regulador / no-break (UPS)",
                    Description = "Si el equipo es de escritorio, revisa el estado del regulador o UPS y las conexiones de energía para prevenir apagones inesperados."
                });
                return "No aplica / Escritorio";
            }

            ManagementBaseObject first = batteries[0];
            string name = first["Name"]?.ToString()?.Trim() ?? "Batería";
            int charge = int.TryParse(first["EstimatedChargeRemaining"]?.ToString(), out int c) ? c : -1;
            int statusCode = int.TryParse(first["BatteryStatus"]?.ToString(), out int s) ? s : 0;

            string statusText = statusCode switch
            {
                2 => "Conectada a corriente",
                3 => "Completamente cargada",
                4 => "Baja",
                5 => "Crítica",
                6 => "Cargando",
                _ => "Operativa"
            };

            string valueText = charge >= 0 ? $"{charge}% ({statusText})" : statusText;
            string severity = "Correcto";
            string rec = "Estado de batería normal.";

            if (charge >= 0 && charge < 15 && statusCode != 6)
            {
                severity = "Crítico";
                rec = "Carga crítica sin conectar a energía. Conecte el cargador de inmediato.";
            }
            else if (charge >= 0 && charge < 25 && statusCode != 6)
            {
                severity = "Atención";
                rec = "Carga baja. Considere conectar el cargador y revisar la autonomía real de la batería.";
            }

            checks.Add(new HealthCheckItem
            {
                Category = "Energía",
                CheckName = $"Batería ({name})",
                Severity = severity,
                CurrentValue = valueText,
                Recommendation = rec,
                MaintenanceType = "Mantenimiento Físico (Hardware)"
            });

            hwAdvice.Add(new HardwareMaintenanceAdvice
            {
                Area = "Batería y Puerto de Carga",
                Priority = "Preventiva",
                Title = "Revisión de desgaste de batería y conector DC/USB-C",
                Description = "Si notas descarga rápida, hinchazón o falso contacto en el conector de carga, agenda reemplazo de batería o revisión física del puerto de carga."
            });

            return valueText;
        }
        catch
        {
            return "No disponible";
        }
    }

    private static string EvaluatePowerPlan(List<HealthCheckItem> checks, List<HardwareMaintenanceAdvice> hwAdvice)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(@"root\cimv2\power", "SELECT ElementName, IsActive FROM Win32_PowerPlan");
            foreach (ManagementBaseObject obj in searcher.Get())
            {
                if (obj["IsActive"] is bool active && active)
                {
                    string planName = obj["ElementName"]?.ToString()?.Trim() ?? "Plan activo";
                    checks.Add(new HealthCheckItem
                    {
                        Category = "Energía",
                        CheckName = "Plan de energía activo",
                        Severity = "Correcto",
                        CurrentValue = planName,
                        Recommendation = "Ajustar suspensión y apagado de pantalla según el uso del equipo.",
                        MaintenanceType = "Software / Sistema"
                    });
                    return planName;
                }
            }
        }
        catch
        {
            // Ignorado si el espacio de nombres de energía no está disponible
        }

        return "No disponible";
    }

    private static void EvaluateDiskSpace(List<HealthCheckItem> checks, List<HardwareMaintenanceAdvice> hwAdvice)
    {
        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady || drive.TotalSize <= 0)
                {
                    continue;
                }

                double freePercent = (drive.AvailableFreeSpace * 100.0) / drive.TotalSize;
                double freeGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                double totalGb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);

                string severity = "Correcto";
                string rec = "Espacio libre adecuado.";
                string maintType = "Software / Sistema";

                if (freePercent < 10.0 || freeGb < 10.0)
                {
                    severity = "Crítico";
                    rec = "Espacio libre crítico. Libere archivos temporales, desinstale programas sin uso o considere ampliar/reemplazar la unidad.";
                    maintType = "Mantenimiento Físico (Hardware)";
                    hwAdvice.Add(new HardwareMaintenanceAdvice
                    {
                        Area = $"Almacenamiento ({drive.Name})",
                        Priority = "Urgente",
                        Title = "Espacio libre crítico en unidad",
                        Description = $"La unidad {drive.Name} tiene solo {freeGb:0.0} GB libres ({freePercent:0.0}%). Además de limpiar archivos, evalúa migrar a una unidad de mayor capacidad si el problema es recurrente."
                    });
                }
                else if (freePercent < 20.0)
                {
                    severity = "Atención";
                    rec = "Espacio libre moderado-bajo. Se recomienda limpieza preventiva de temporales y archivos grandes.";
                }

                checks.Add(new HealthCheckItem
                {
                    Category = "Almacenamiento",
                    CheckName = $"Unidad {drive.Name} ({drive.DriveFormat})",
                    Severity = severity,
                    CurrentValue = $"{freeGb:0.0} GB libres de {totalGb:0.0} GB ({freePercent:0.0}% libre)",
                    Recommendation = rec,
                    MaintenanceType = maintType
                });
            }
        }
        catch (Exception ex)
        {
            checks.Add(new HealthCheckItem
            {
                Category = "Almacenamiento",
                CheckName = "Espacio en discos",
                Severity = "Info",
                CurrentValue = "No disponible",
                Recommendation = ex.Message,
                MaintenanceType = "Software / Sistema"
            });
        }
    }

    private static void EvaluateStartupItems(List<HealthCheckItem> checks)
    {
        int count = 0;
        string[] runKeys =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
        ];

        foreach (string path in runKeys)
        {
            try
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(path);
                if (key != null)
                {
                    count += key.GetValueNames().Length;
                }
            }
            catch
            {
                // Ignorado por permisos
            }
        }

        try
        {
            using RegistryKey? hkcuRun = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run");
            if (hkcuRun != null)
            {
                count += hkcuRun.GetValueNames().Length;
            }
        }
        catch
        {
            // Ignorado por permisos
        }

        string severity = count > 18 ? "Atención" : "Correcto";
        string rec = count > 18
            ? "Hay bastantes elementos en el inicio automático; deshabilitar los innecesarios acelera el arranque."
            : "Cantidad moderada de programas configurados para iniciar con Windows.";

        checks.Add(new HealthCheckItem
        {
            Category = "Rendimiento / Arranque",
            CheckName = "Entradas de inicio (Run)",
            Severity = severity,
            CurrentValue = $"{count} elementos detectados",
            Recommendation = rec,
            MaintenanceType = "Software / Sistema"
        });
    }

    private static void EvaluateStoppedAutoServices(List<HealthCheckItem> checks)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, DisplayName, State, StartMode FROM Win32_Service WHERE StartMode = 'Auto' AND State != 'Running'");

            int stoppedCount = searcher.Get().Cast<ManagementBaseObject>().Count();

            checks.Add(new HealthCheckItem
            {
                Category = "Servicios",
                CheckName = "Servicios automáticos detenidos",
                Severity = stoppedCount > 5 ? "Atención" : "Correcto",
                CurrentValue = $"{stoppedCount} servicios detenidos",
                Recommendation = stoppedCount > 0
                    ? "Revisar servicios automáticos detenidos si notas fallos en red, impresión, audio o actualizaciones."
                    : "Todos los servicios automáticos consultados se encuentran en ejecución.",
                MaintenanceType = "Software / Sistema"
            });
        }
        catch
        {
            // Ignorado en entornos restringidos
        }
    }

    private static void EvaluateRecentSystemErrors(List<HealthCheckItem> checks)
    {
        try
        {
            DateTime cutoff = DateTime.Now.AddDays(-7);
            string wmiDate = ManagementDateTimeConverter.ToDmtfDateTime(cutoff);

            using ManagementObjectSearcher searcher = new(
                $"SELECT EventCode FROM Win32_NTLogEvent WHERE LogFile = 'System' AND (Type = 'Error' OR EventType = 1) AND TimeGenerated >= '{wmiDate}'");

            int errorCount = searcher.Get().Cast<ManagementBaseObject>().Count();

            checks.Add(new HealthCheckItem
            {
                Category = "Eventos del Sistema",
                CheckName = "Errores de Sistema (últimos 7 días)",
                Severity = errorCount > 25 ? "Crítico" : errorCount > 5 ? "Atención" : "Correcto",
                CurrentValue = $"{errorCount} eventos de error",
                Recommendation = errorCount > 5
                    ? "Abrir el Visor de eventos para revisar controladores, servicios o fallos recurrentes."
                    : "Baja incidencia de errores recientes en el registro de Sistema.",
                MaintenanceType = "Software / Sistema"
            });
        }
        catch
        {
            checks.Add(new HealthCheckItem
            {
                Category = "Eventos del Sistema",
                CheckName = "Errores de Sistema (últimos 7 días)",
                Severity = "Info",
                CurrentValue = "No disponible",
                Recommendation = "Ejecutar como Administrador si deseas consultar el registro de eventos completo.",
                MaintenanceType = "Software / Sistema"
            });
        }
    }

    private static void EvaluateTempFoldersSize(List<HealthCheckItem> checks)
    {
        try
        {
            string tempPath = Path.GetTempPath();
            long totalBytes = 0;

            if (Directory.Exists(tempPath))
            {
                System.IO.EnumerationOptions options = new()
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = true
                };

                foreach (string file in Directory.EnumerateFiles(tempPath, "*", options))
                {
                    try
                    {
                        totalBytes += new FileInfo(file).Length;
                    }
                    catch
                    {
                        // Omitir archivos en uso o bloqueados
                    }
                }
            }

            double mb = totalBytes / (1024.0 * 1024.0);
            string severity = mb >= 2048 ? "Atención" : "Correcto";
            string rec = mb >= 2048
                ? "La carpeta temporal del usuario supera los 2 GB; se sugiere ejecutar limpieza de temporales."
                : "Tamaño de temporales moderado.";

            checks.Add(new HealthCheckItem
            {
                Category = "Limpieza Preventiva",
                CheckName = "Carpeta temporal actual (%TEMP%)",
                Severity = severity,
                CurrentValue = $"{mb:0.0} MB",
                Recommendation = rec,
                MaintenanceType = "Software / Sistema"
            });
        }
        catch
        {
            // Ignorado de forma segura
        }
    }
}