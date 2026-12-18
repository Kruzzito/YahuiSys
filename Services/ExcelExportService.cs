using ClosedXML.Excel;
using YahuiSys.Models;

namespace YahuiSys.Services;

public sealed class ExcelExportService
{
    public async Task ExportAuditToExcelAsync(
        MiPcAuditSnapshot snapshot,
        string filePath)
    {
        await Task.Run(() =>
        {
            using var workbook = new XLWorkbook();
            workbook.CalculateMode = XLCalculateMode.Manual;

            if (snapshot.IncludeMiPc)
            {
                BuildMiPcTabSheet(workbook, "Mi PC", snapshot);
            }

            if (snapshot.Software is not null)
            {
                BuildSoftwareTabSheet(workbook, "Software", snapshot.Software);
            }

            if (snapshot.Hardware is not null)
            {
                BuildHardwareTabSheet(workbook, "Hardware", snapshot.Hardware);
            }

            if (snapshot.Procesos is not null)
            {
                BuildProcesosTabSheet(workbook, "Procesos", snapshot.Procesos);
            }

            if (snapshot.Salud is not null)
            {
                BuildSaludTabSheet(workbook, "Salud", snapshot.Salud);
            }

            if (snapshot.Red is not null)
            {
                BuildRedTabSheet(workbook, "Red", snapshot.Red);
            }

            workbook.SaveAs(filePath);
        });
    }

    private static void BuildMiPcTabSheet(XLWorkbook workbook, string sheetName, MiPcAuditSnapshot snapshot)
    {
        var ws = workbook.Worksheets.Add(sheetName);
        int row = 1;

        ws.Cell(row, 1).Value = $"Pestaña: {sheetName}";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row += 2;

        WriteSectionTitle(ws, ref row, "Información General del Equipo");
        AddKeyValueRow(ws, ref row, "Nombre del equipo", snapshot.General.MachineName);
        AddKeyValueRow(ws, ref row, "Dominio / Grupo de trabajo", snapshot.General.DomainOrWorkgroup);
        AddKeyValueRow(ws, ref row, "MAC Ethernet", snapshot.General.EthernetMac);
        AddKeyValueRow(ws, ref row, "MAC Wi-Fi", snapshot.General.WifiMac);
        AddKeyValueRow(ws, ref row, "MAC Bluetooth", snapshot.General.BluetoothMac);
        AddKeyValueRow(ws, ref row, "Fabricante", snapshot.General.Manufacturer);
        AddKeyValueRow(ws, ref row, "Modelo", snapshot.General.Model);
        AddKeyValueRow(ws, ref row, "Número de serie (BIOS)", snapshot.General.BiosSerialNumber);
        AddKeyValueRow(ws, ref row, "Sistema operativo", snapshot.General.OsName);
        AddKeyValueRow(ws, ref row, "Versión / Compilación", snapshot.General.OsVersion);
        AddKeyValueRow(ws, ref row, "Arquitectura", snapshot.General.OsArchitecture);
        AddKeyValueRow(ws, ref row, "Usuario actual", snapshot.General.CurrentUser);
        AddKeyValueRow(ws, ref row, "Último inicio", snapshot.General.LastBootTime);
        AddKeyValueRow(ws, ref row, "Tiempo activo", snapshot.General.Uptime);
        row += 1;

        WriteSectionTitle(ws, ref row, "Memoria RAM");
        AddKeyValueRow(ws, ref row, "Memoria física total", snapshot.Ram.TotalPhysicalMemory);
        AddKeyValueRow(ws, ref row, "Memoria en uso", $"{snapshot.Ram.UsedPhysicalMemory} ({snapshot.Ram.UsedPercentageLabel})");
        AddKeyValueRow(ws, ref row, "Memoria disponible", $"{snapshot.Ram.AvailablePhysicalMemory} ({snapshot.Ram.AvailablePercentageLabel})");
        AddKeyValueRow(ws, ref row, "Ranuras / Módulos", snapshot.Ram.SlotsSummary);

        string[] ramHeaders =
        [
            "Ranura / Módulo", "Capacidad", "Velocidad", "Tipo",
            "Factor", "Fabricante", "No. Parte", "No. Serie"
        ];
        WriteTableHeader(ws, ref row, ramHeaders);

        foreach (RamModuleInfo mod in snapshot.Ram.Modules)
        {
            ws.Cell(row, 1).Value = mod.SlotLabel;
            ws.Cell(row, 2).Value = mod.CapacityFormatted;
            ws.Cell(row, 3).Value = mod.SpeedMhz;
            ws.Cell(row, 4).Value = mod.MemoryType;
            ws.Cell(row, 5).Value = mod.FormFactor;
            ws.Cell(row, 6).Value = mod.Manufacturer;
            ws.Cell(row, 7).Value = mod.PartNumber;
            ws.Cell(row, 8).Value = mod.SerialNumber;
            row++;
        }
        row += 1;

        WriteSectionTitle(ws, ref row, "Almacenamiento (Discos, USB y Unidades)");
        string[] storageHeaders =
        [
            "Dispositivo / Unidad", "Tipo", "Interfaz / Bus", "Sistema Arch.",
            "Tamaño Total", "Espacio Libre", "Uso", "Serie / Ref.", "Estado"
        ];
        WriteTableHeader(ws, ref row, storageHeaders);

        foreach (StorageDeviceInfo dev in snapshot.StorageDevices)
        {
            ws.Cell(row, 1).Value = dev.Name;
            ws.Cell(row, 2).Value = dev.Kind;
            ws.Cell(row, 3).Value = dev.InterfaceOrBus;
            ws.Cell(row, 4).Value = dev.FileSystem;
            ws.Cell(row, 5).Value = dev.TotalSizeFormatted;
            ws.Cell(row, 6).Value = dev.FreeSpaceFormatted;
            ws.Cell(row, 7).Value = dev.UsageSummaryLabel;
            ws.Cell(row, 8).Value = dev.SerialNumber;
            ws.Cell(row, 9).Value = dev.Status;
            row++;
        }
        row += 1;

        WriteSectionTitle(ws, ref row, "Carpeta del Sistema");
        AddKeyValueRow(ws, ref row, "Ruta", snapshot.WindowsFolder.FolderPath);
        AddKeyValueRow(ws, ref row, "Tamaño total", snapshot.WindowsFolder.TotalSizeFormatted);
        AddKeyValueRow(ws, ref row, "Notas", snapshot.WindowsFolder.Notes);
        row += 1;

        WriteSectionTitle(ws, ref row, "Carpetas de Usuarios (KB)");
        string[] userHeaders =
        [
            "Usuario", "Ruta", "Tamaño Total (KB)", "Archivos Detectados", "Detalle"
        ];
        WriteTableHeader(ws, ref row, userHeaders);

        foreach (TrackedFolderInfo user in snapshot.UserFolders)
        {
            ws.Cell(row, 1).Value = user.Title;
            ws.Cell(row, 2).Value = user.FolderPath;
            ws.Cell(row, 3).Value = user.TotalSizeKb;
            ws.Cell(row, 4).Value = user.FileCount;
            ws.Cell(row, 5).Value = user.Notes;
            row++;
        }

        ApplyFastColumnWidths(ws, [28, 42, 18, 18, 22, 22, 22, 22, 16]);
    }

    private static void BuildSoftwareTabSheet(XLWorkbook workbook, string sheetName, SoftwareAuditResult software)
    {
        var ws = workbook.Worksheets.Add(sheetName);
        int row = 1;

        ws.Cell(row, 1).Value = $"Pestaña: {sheetName}";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row += 2;

        WriteSectionTitle(ws, ref row, $"Programas Instalados Actualmente ({software.InstalledPrograms.Count})");
        string[] installedHeaders =
        [
            "No",
            "Nombre",
            "Versión",
            "Fecha de instalación",
            "Fecha de actualización",
            "Número de serie o licencia"
        ];
        WriteTableHeader(ws, ref row, installedHeaders);

        foreach (InstalledSoftwareInfo prog in software.InstalledPrograms)
        {
            ws.Cell(row, 1).Value = prog.No;
            ws.Cell(row, 2).Value = prog.Name;
            ws.Cell(row, 3).Value = prog.Version;
            ws.Cell(row, 4).Value = prog.InstallDateFormatted;
            ws.Cell(row, 5).Value = prog.LastUpdateDateFormatted;
            ws.Cell(row, 6).Value = prog.LicenseOrSerial;
            row++;
        }
        row += 2;

        WriteSectionTitle(ws, ref row, $"Programas que Estuvieron Instalados ({software.UninstalledPrograms.Count})");
        string[] uninstalledHeaders =
        [
            "No",
            "Nombre",
            "Última versión",
            "Fecha detectada",
            "Rastros detectados"
        ];
        WriteTableHeader(ws, ref row, uninstalledHeaders);

        foreach (UninstalledSoftwareTraceInfo trace in software.UninstalledPrograms)
        {
            ws.Cell(row, 1).Value = trace.No;
            ws.Cell(row, 2).Value = trace.Name;
            ws.Cell(row, 3).Value = trace.LastKnownVersion;
            ws.Cell(row, 4).Value = trace.DetectedDateFormatted;
            ws.Cell(row, 5).Value = trace.TracesSummary;
            row++;
        }

        ApplyFastColumnWidths(ws, [8, 44, 18, 22, 22, 45]);
    }

    private static void BuildHardwareTabSheet(XLWorkbook workbook, string sheetName, HardwareAuditSummary hardware)
    {
        var ws = workbook.Worksheets.Add(sheetName);
        int row = 1;

        ws.Cell(row, 1).Value = $"Pestaña: {sheetName}";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row += 2;

        WriteSectionTitle(ws, ref row, "Resumen de Hardware");
        AddKeyValueRow(ws, ref row, "Procesador (CPU)", hardware.CpuSummary);
        AddKeyValueRow(ws, ref row, "Tarjeta Madre", hardware.MotherboardSummary);
        AddKeyValueRow(ws, ref row, "Gráficos (GPU)", hardware.GpuSummary);
        AddKeyValueRow(ws, ref row, "Dispositivos conectados", hardware.ConnectedDevicesCountLabel);
        row += 1;

        WriteSectionTitle(ws, ref row, $"1. Información de Hardware del Equipo ({hardware.HardwareComponents.Count})");
        string[] componentHeaders =
        [
            "Componente",
            "Nombre / Modelo",
            "Fabricante",
            "Detalles Técnicos",
            "Estado"
        ];
        WriteTableHeader(ws, ref row, componentHeaders);

        foreach (HardwareComponentInfo comp in hardware.HardwareComponents)
        {
            ws.Cell(row, 1).Value = comp.Category;
            ws.Cell(row, 2).Value = comp.Name;
            ws.Cell(row, 3).Value = comp.Manufacturer;
            ws.Cell(row, 4).Value = comp.Details;
            ws.Cell(row, 5).Value = comp.Status;
            row++;
        }
        row += 2;

        WriteSectionTitle(ws, ref row, $"2. Dispositivos Conectados al Equipo ({hardware.ConnectedDevices.Count})");
        string[] deviceHeaders =
        [
            "#",
            "Dispositivo",
            "Clase",
            "Fabricante",
            "Conexión / Origen",
            "Estado",
            "ID de Dispositivo"
        ];
        WriteTableHeader(ws, ref row, deviceHeaders);

        foreach (ConnectedDeviceInfo dev in hardware.ConnectedDevices)
        {
            ws.Cell(row, 1).Value = dev.Index;
            ws.Cell(row, 2).Value = dev.DeviceName;
            ws.Cell(row, 3).Value = dev.DeviceClass;
            ws.Cell(row, 4).Value = dev.Manufacturer;
            ws.Cell(row, 5).Value = dev.ConnectionType;
            ws.Cell(row, 6).Value = dev.Status;
            ws.Cell(row, 7).Value = dev.DeviceId;
            row++;
        }

        ApplyFastColumnWidths(ws, [22, 40, 24, 52, 24, 18, 55]);
    }

    private static void BuildProcesosTabSheet(XLWorkbook workbook, string sheetName, ProcessAuditSnapshot procesos)
    {
        var ws = workbook.Worksheets.Add(sheetName);
        int row = 1;

        ws.Cell(row, 1).Value = $"Pestaña: {sheetName}";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row += 2;

        WriteSectionTitle(ws, ref row, "Resumen de Procesos en Ejecución");
        AddKeyValueRow(ws, ref row, "Procesos activos", procesos.TotalProcesses.ToString("N0"));
        AddKeyValueRow(ws, ref row, "Memoria de trabajo total (Working Set)", procesos.TotalMemoryFormatted);
        row += 1;

        WriteSectionTitle(ws, ref row, $"Listado de Procesos ({procesos.Processes.Count})");
        string[] processHeaders =
        [
            "#",
            "PID",
            "Proceso",
            "Memoria",
            "Hilos",
            "Inicio",
            "Ventana",
            "Ruta del Ejecutable"
        ];
        WriteTableHeader(ws, ref row, processHeaders);

        foreach (RunningProcessInfo proc in procesos.Processes)
        {
            ws.Cell(row, 1).Value = proc.Index;
            ws.Cell(row, 2).Value = proc.ProcessId;
            ws.Cell(row, 3).Value = proc.ProcessName;
            ws.Cell(row, 4).Value = proc.MemoryFormatted;
            ws.Cell(row, 5).Value = proc.ThreadsCount;
            ws.Cell(row, 6).Value = proc.StartTimeFormatted;
            ws.Cell(row, 7).Value = proc.WindowTitle;
            ws.Cell(row, 8).Value = proc.ExecutablePath;
            row++;
        }

        ApplyFastColumnWidths(ws, [8, 12, 28, 16, 10, 22, 32, 58]);
    }

    private static void BuildSaludTabSheet(XLWorkbook workbook, string sheetName, HealthAuditSummary salud)
    {
        var ws = workbook.Worksheets.Add(sheetName);
        int row = 1;

        ws.Cell(row, 1).Value = $"Pestaña: {sheetName}";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row += 2;

        WriteSectionTitle(ws, ref row, "Resumen de Salud y Mantenimiento Preventivo");
        AddKeyValueRow(ws, ref row, "Estado general", salud.OverallStatus);
        AddKeyValueRow(ws, ref row, "Tiempo activo (Uptime)", salud.UptimeSummary);
        AddKeyValueRow(ws, ref row, "Batería", salud.BatterySummary);
        AddKeyValueRow(ws, ref row, "Plan de energía", salud.PowerPlanSummary);
        AddKeyValueRow(ws, ref row, "Chequeos correctos", salud.HealthyCount.ToString());
        AddKeyValueRow(ws, ref row, "Chequeos en atención", salud.WarningCount.ToString());
        AddKeyValueRow(ws, ref row, "Chequeos críticos", salud.CriticalCount.ToString());
        row += 1;

        WriteSectionTitle(ws, ref row, $"1. Diagnóstico del Equipo ({salud.Checks.Count})");
        string[] checkHeaders =
        [
            "Área",
            "Chequeo",
            "Estado",
            "Valor Actual",
            "Tipo",
            "Recomendación"
        ];
        WriteTableHeader(ws, ref row, checkHeaders);

        foreach (HealthCheckItem chk in salud.Checks)
        {
            ws.Cell(row, 1).Value = chk.Category;
            ws.Cell(row, 2).Value = chk.CheckName;
            ws.Cell(row, 3).Value = chk.Severity;
            ws.Cell(row, 4).Value = chk.CurrentValue;
            ws.Cell(row, 5).Value = chk.MaintenanceType;
            ws.Cell(row, 6).Value = chk.Recommendation;
            row++;
        }
        row += 2;

        WriteSectionTitle(ws, ref row, $"2. Recomendaciones de Mantenimiento Físico / Hardware ({salud.HardwareRecommendations.Count})");
        string[] adviceHeaders =
        [
            "Área Física",
            "Prioridad",
            "Intervención Sugerida",
            "Detalle y Motivo"
        ];
        WriteTableHeader(ws, ref row, adviceHeaders);

        foreach (HardwareMaintenanceAdvice adv in salud.HardwareRecommendations)
        {
            ws.Cell(row, 1).Value = adv.Area;
            ws.Cell(row, 2).Value = adv.Priority;
            ws.Cell(row, 3).Value = adv.Title;
            ws.Cell(row, 4).Value = adv.Description;
            row++;
        }

        ApplyFastColumnWidths(ws, [24, 28, 22, 34, 26, 62]);
    }

    private static void BuildRedTabSheet(XLWorkbook workbook, string sheetName, NetworkAuditSnapshot red)
    {
        var ws = workbook.Worksheets.Add(sheetName);
        int row = 1;

        ws.Cell(row, 1).Value = $"Pestaña: {sheetName}";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row += 2;

        WriteSectionTitle(ws, ref row, "1. Direcciones MAC y Conexión Actual");
        AddKeyValueRow(ws, ref row, "MAC Ethernet", $"{red.Endpoints.EthernetMac} ({red.Endpoints.EthernetState})");
        AddKeyValueRow(ws, ref row, "MAC Wi-Fi", $"{red.Endpoints.WifiMac} ({red.Endpoints.WifiState})");
        AddKeyValueRow(ws, ref row, "Modo de conexión", red.Endpoints.ConnectionMode);
        AddKeyValueRow(ws, ref row, "IP Local Activa", red.Endpoints.ActiveIp);
        AddKeyValueRow(ws, ref row, "Máscara de Subred", red.Endpoints.SubnetMask);
        AddKeyValueRow(ws, ref row, "Gateway", red.Endpoints.GatewayIp);
        row += 1;

        WriteSectionTitle(ws, ref row, "2. Nodo de Conexión (LLDP / CDP / SNMP)");
        AddKeyValueRow(ws, ref row, "Switch", red.Topology.SwitchName);
        AddKeyValueRow(ws, ref row, "Puerto", red.Topology.PortName);
        AddKeyValueRow(ws, ref row, "MDF / IDF", red.Topology.MdfOrIdf);
        AddKeyValueRow(ws, ref row, "VLAN", red.Topology.VlanId);
        AddKeyValueRow(ws, ref row, "Detalle", red.Topology.StatusNote);
        row += 1;

        if (red.ScannedHosts.Count > 0)
        {
            WriteSectionTitle(ws, ref row, $"3. Escáner de Red Local ({red.ScannedHosts.Count} IPs)");
            string[] hostHeaders =
            [
                "#",
                "Dirección IP",
                "Estado",
                "Nombre de Host",
                "Dirección MAC",
                "Fabricante / Ref.",
                "Respuesta",
                "Nota"
            ];
            WriteTableHeader(ws, ref row, hostHeaders);

            foreach (ScannedHostInfo host in red.ScannedHosts)
            {
                ws.Cell(row, 1).Value = host.Index;
                ws.Cell(row, 2).Value = host.IpAddress;
                ws.Cell(row, 3).Value = host.StatusLabel;
                ws.Cell(row, 4).Value = host.HostName;
                ws.Cell(row, 5).Value = host.MacAddress;
                ws.Cell(row, 6).Value = host.VendorHint;
                ws.Cell(row, 7).Value = host.ResponseTimeMs;
                ws.Cell(row, 8).Value = host.TopologySummary;
                row++;
            }
        }

        ApplyFastColumnWidths(ws, [26, 24, 16, 28, 22, 22, 16, 30]);
    }

    private static void ApplyFastColumnWidths(IXLWorksheet ws, double[] widths)
    {
        for (int i = 0; i < widths.Length; i++)
        {
            ws.Column(i + 1).Width = widths[i];
        }
    }

    private static void WriteSectionTitle(IXLWorksheet ws, ref int row, string title)
    {
        ws.Cell(row, 1).Value = title;
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 12;
        ws.Cell(row, 1).Style.Font.FontColor = XLColor.FromHtml("#2563EB");
        row++;
    }

    private static void AddKeyValueRow(IXLWorksheet ws, ref int row, string key, string value)
    {
        ws.Cell(row, 1).Value = key;
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 2).Value = value;
        row++;
    }

    private static void WriteTableHeader(IXLWorksheet ws, ref int row, string[] headers)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(row, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
        }
        row++;
    }
}