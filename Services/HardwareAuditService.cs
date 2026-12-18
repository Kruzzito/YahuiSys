using System.Management;
using YahuiSys.Models;
using Microsoft.Win32;

namespace YahuiSys.Services;

public sealed class HardwareAuditService
{
    public Task<HardwareAuditSummary> GetHardwareAuditAsync()
    {
        return Task.Run(() =>
        {
            List<HardwareComponentInfo> components = [];
            List<ConnectedDeviceInfo> devices = [];

            LoadCpuInfo(components);
            LoadMotherboardAndBiosInfo(components);
            LoadRamSummaryInfo(components);
            LoadPhysicalStorageInfo(components);
            LoadGpuInfo(components);
            LoadDisplayInfo(components);
            LoadKeyboardInfo(components);
            LoadPointingDeviceInfo(components);
            LoadCameraInfo(components);
            LoadAudioInfo(components);
            LoadNetworkAndBluetoothHardware(components);
            LoadBatteryInfo(components);
            LoadUsbControllersAndPorts(components);
            LoadBiometricAndSensors(components);

            LoadPnPEntities(devices);
            LoadUsbHistoryFromRegistry(devices);

            List<ConnectedDeviceInfo> orderedDevices = devices
                .GroupBy(d => $"{d.DeviceName}|{d.DeviceId}".ToLowerInvariant())
                .Select(g => g.First())
                .OrderBy(d => d.DeviceClass)
                .ThenBy(d => d.DeviceName)
                .Select((d, idx) => new ConnectedDeviceInfo
                {
                    Index = idx + 1,
                    DeviceName = d.DeviceName,
                    DeviceClass = d.DeviceClass,
                    Manufacturer = d.Manufacturer,
                    Status = d.Status,
                    ConnectionType = d.ConnectionType,
                    DeviceId = d.DeviceId
                })
                .ToList();

            string cpuSummary = components.FirstOrDefault(c => c.Category == "CPU")?.Name ?? "No disponible";
            string gpuSummary = string.Join(" | ",
                components.Where(c => c.Category == "GPU").Select(c => c.Name).Distinct());
            if (string.IsNullOrWhiteSpace(gpuSummary))
            {
                gpuSummary = "No disponible";
            }

            string boardSummary = components.FirstOrDefault(c => c.Category == "Tarjeta Madre")?.Name ?? "No disponible";

            return new HardwareAuditSummary
            {
                CpuSummary = cpuSummary,
                GpuSummary = gpuSummary,
                MotherboardSummary = boardSummary,
                ConnectedDevicesCountLabel = $"{orderedDevices.Count} dispositivos detectados",
                HardwareComponents = components,
                ConnectedDevices = orderedDevices
            };
        });
    }

    private static void LoadCpuInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, SocketDesignation FROM Win32_Processor");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string clock = SafeString(obj["MaxClockSpeed"]);
                string clockFormatted = double.TryParse(clock, out double mhz) && mhz > 0
                    ? $"{mhz / 1000.0:0.00} GHz"
                    : "N/D";

                components.Add(new HardwareComponentInfo
                {
                    Category = "CPU",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Manufacturer"]),
                    Details = $"Núcleos: {SafeString(obj["NumberOfCores"])} | Hilos: {SafeString(obj["NumberOfLogicalProcessors"])} | Vel. máx.: {clockFormatted} | Socket: {SafeString(obj["SocketDesignation"])}",
                    Status = "Activo"
                });
            }
        }
        catch (Exception ex)
        {
            components.Add(new HardwareComponentInfo
            {
                Category = "CPU",
                Name = "Error al consultar CPU",
                Details = ex.Message,
                Status = "Error"
            });
        }
    }

    private static void LoadMotherboardAndBiosInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher boardSearcher = new(
                "SELECT Product, Manufacturer, SerialNumber, Version FROM Win32_BaseBoard");

            foreach (ManagementBaseObject obj in boardSearcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "Tarjeta Madre",
                    Name = SafeString(obj["Product"]),
                    Manufacturer = SafeString(obj["Manufacturer"]),
                    Details = $"Versión: {SafeString(obj["Version"])} | Serie: {SafeString(obj["SerialNumber"])}",
                    Status = "Activo"
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }

        try
        {
            using ManagementObjectSearcher biosSearcher = new(
                "SELECT Name, Manufacturer, SMBIOSBIOSVersion, SerialNumber FROM Win32_BIOS");

            foreach (ManagementBaseObject obj in biosSearcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "BIOS / Firmware",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Manufacturer"]),
                    Details = $"SMBIOS: {SafeString(obj["SMBIOSBIOSVersion"])} | Serie: {SafeString(obj["SerialNumber"])}",
                    Status = "Activo"
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadRamSummaryInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT DeviceLocator, Capacity, Speed, Manufacturer, PartNumber FROM Win32_PhysicalMemory");

            int slot = 1;
            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string capText = "N/D";
                if (ulong.TryParse(obj["Capacity"]?.ToString(), out ulong bytes) && bytes > 0)
                {
                    capText = $"{bytes / (1024.0 * 1024.0 * 1024.0):0.##} GB";
                }

                string locator = SafeString(obj["DeviceLocator"], $"Ranura {slot}");
                string speed = SafeString(obj["Speed"], "N/D");
                string part = SafeString(obj["PartNumber"], "N/D");

                components.Add(new HardwareComponentInfo
                {
                    Category = "Memoria RAM",
                    Name = $"{locator} — {capText}",
                    Manufacturer = SafeString(obj["Manufacturer"], "No disponible"),
                    Details = $"Velocidad: {speed} MHz | Parte: {part}",
                    Status = "Instalado"
                });
                slot++;
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadPhysicalStorageInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Model, InterfaceType, MediaType, Size, SerialNumber, Status FROM Win32_DiskDrive");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string sizeText = "N/D";
                if (ulong.TryParse(obj["Size"]?.ToString(), out ulong bytes) && bytes > 0)
                {
                    sizeText = $"{bytes / (1024.0 * 1024.0 * 1024.0):0.##} GB";
                }

                components.Add(new HardwareComponentInfo
                {
                    Category = "Almacenamiento",
                    Name = SafeString(obj["Model"], "Disco físico"),
                    Manufacturer = SafeString(obj["InterfaceType"], "No disponible"),
                    Details = $"Capacidad: {sizeText} | Tipo: {SafeString(obj["MediaType"], "N/D")} | Serie: {SafeString(obj["SerialNumber"], "N/D")}",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadGpuInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, AdapterCompatibility, DriverVersion, AdapterRAM, VideoModeDescription FROM Win32_VideoController");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string vramText = "VRAM N/D";
                if (obj["AdapterRAM"] != null && ulong.TryParse(obj["AdapterRAM"].ToString(), out ulong vramBytes) && vramBytes > 0)
                {
                    double gb = vramBytes / (1024.0 * 1024.0 * 1024.0);
                    vramText = gb >= 1
                        ? $"VRAM: {gb:0.0} GB"
                        : $"VRAM: {vramBytes / (1024.0 * 1024.0):0} MB";
                }

                components.Add(new HardwareComponentInfo
                {
                    Category = "GPU",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["AdapterCompatibility"]),
                    Details = $"{vramText} | Driver: {SafeString(obj["DriverVersion"])} | Resolución: {SafeString(obj["VideoModeDescription"])}",
                    Status = "Activo"
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadDisplayInfo(List<HardwareComponentInfo> components)
    {
        bool addedAny = false;

        try
        {
            using ManagementObjectSearcher monitorSearcher = new(
                "SELECT Name, MonitorManufacturer, ScreenWidth, ScreenHeight, Status FROM Win32_DesktopMonitor");

            foreach (ManagementBaseObject obj in monitorSearcher.Get())
            {
                string width = SafeString(obj["ScreenWidth"], "—");
                string height = SafeString(obj["ScreenHeight"], "—");
                string res = (width != "—" && height != "—") ? $"{width}x{height} px" : "Resolución nativa del sistema";

                components.Add(new HardwareComponentInfo
                {
                    Category = "Pantalla",
                    Name = SafeString(obj["Name"], "Monitor / Pantalla integrada"),
                    Manufacturer = SafeString(obj["MonitorManufacturer"], "Genérico"),
                    Details = $"Resolución reportada: {res}",
                    Status = SafeString(obj["Status"], "OK")
                });
                addedAny = true;
            }
        }
        catch
        {
            // Respaldo con PnP Monitor
        }

        if (!addedAny)
        {
            try
            {
                using ManagementObjectSearcher pnpMonitorSearcher = new(
                    "SELECT Name, Manufacturer, Status FROM Win32_PnPEntity WHERE PNPClass = 'Monitor' AND Name IS NOT NULL");

                foreach (ManagementBaseObject obj in pnpMonitorSearcher.Get())
                {
                    components.Add(new HardwareComponentInfo
                    {
                        Category = "Pantalla",
                        Name = SafeString(obj["Name"]),
                        Manufacturer = SafeString(obj["Manufacturer"], "Genérico"),
                        Details = "Dispositivo de pantalla PnP",
                        Status = SafeString(obj["Status"], "OK")
                    });
                }
            }
            catch
            {
                // Ignorado de forma segura
            }
        }
    }

    private static void LoadKeyboardInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, Description, NumberOfFunctionKeys, Status FROM Win32_Keyboard");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "Teclado",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Description"], "Estándar"),
                    Details = $"Teclas de función: {SafeString(obj["NumberOfFunctionKeys"], "N/D")}",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadPointingDeviceInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, Description, Manufacturer, NumberOfButtons, Status FROM Win32_PointingDevice");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string name = SafeString(obj["Name"]);
                string desc = SafeString(obj["Description"], "Dispositivo apuntador");

                string category = name.Contains("touchpad", StringComparison.OrdinalIgnoreCase) ||
                                  desc.Contains("touchpad", StringComparison.OrdinalIgnoreCase) ||
                                  desc.Contains("precision", StringComparison.OrdinalIgnoreCase) ||
                                  name.Contains("i2c", StringComparison.OrdinalIgnoreCase)
                    ? "Touchpad"
                    : "Mouse / Apuntador";

                components.Add(new HardwareComponentInfo
                {
                    Category = category,
                    Name = name,
                    Manufacturer = SafeString(obj["Manufacturer"], "Desconocido"),
                    Details = $"Descripción: {desc} | Botones: {SafeString(obj["NumberOfButtons"], "N/D")}",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadCameraInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, Manufacturer, Status FROM Win32_PnPEntity WHERE (PNPClass = 'Camera' OR PNPClass = 'Image') AND Name IS NOT NULL");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "Cámara / Webcam",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Manufacturer"], "Desconocido"),
                    Details = "Dispositivo de captura de video / imagen",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadAudioInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher soundSearcher = new(
                "SELECT Name, Manufacturer, Status FROM Win32_SoundDevice");

            foreach (ManagementBaseObject obj in soundSearcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "Audio",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Manufacturer"]),
                    Details = "Controlador de sonido del sistema",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadNetworkAndBluetoothHardware(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher nicSearcher = new(
                "SELECT Name, Manufacturer, MACAddress, NetEnabled FROM Win32_NetworkAdapter WHERE PhysicalAdapter = True");

            foreach (ManagementBaseObject obj in nicSearcher.Get())
            {
                string name = SafeString(obj["Name"]);
                bool enabled = obj["NetEnabled"] is bool b && b;

                components.Add(new HardwareComponentInfo
                {
                    Category = "Red Física",
                    Name = name,
                    Manufacturer = SafeString(obj["Manufacturer"]),
                    Details = $"MAC: {SafeString(obj["MACAddress"], "Sin MAC")}",
                    Status = enabled ? "Habilitado" : "Deshabilitado"
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }

        try
        {
            using ManagementObjectSearcher btSearcher = new(
                "SELECT Name, Manufacturer, Status FROM Win32_PnPEntity WHERE PNPClass = 'Bluetooth' AND Name IS NOT NULL");

            foreach (ManagementBaseObject obj in btSearcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "Bluetooth",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Manufacturer"], "Desconocido"),
                    Details = "Adaptador / Radio Bluetooth",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadBatteryInfo(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, EstimatedChargeRemaining, DesignVoltage, Status FROM Win32_Battery");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string charge = SafeString(obj["EstimatedChargeRemaining"], "N/D");
                string voltage = SafeString(obj["DesignVoltage"], "N/D");

                components.Add(new HardwareComponentInfo
                {
                    Category = "Batería",
                    Name = SafeString(obj["Name"], "Batería del equipo"),
                    Manufacturer = "Sistema de energía",
                    Details = $"Carga estimada: {(charge != "N/D" ? $"{charge}%" : "N/D")} | Voltaje diseño: {(voltage != "N/D" ? $"{voltage} mV" : "N/D")}",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Normal en PCs de escritorio sin batería
        }
    }

    private static void LoadUsbControllersAndPorts(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher usbSearcher = new(
                "SELECT Name, Manufacturer, Status FROM Win32_USBController");

            foreach (ManagementBaseObject obj in usbSearcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "Controlador USB",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Manufacturer"], "Desconocido"),
                    Details = "Controlador host USB de la placa base",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }

        try
        {
            using ManagementObjectSearcher serialSearcher = new(
                "SELECT Name, Description, Status FROM Win32_SerialPort");

            foreach (ManagementBaseObject obj in serialSearcher.Get())
            {
                components.Add(new HardwareComponentInfo
                {
                    Category = "Puerto Serie",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Description"], "Sistema"),
                    Details = "Puerto de comunicación COM",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadBiometricAndSensors(List<HardwareComponentInfo> components)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, PNPClass, Manufacturer, Status FROM Win32_PnPEntity WHERE (PNPClass = 'Biometric' OR PNPClass = 'Sensor') AND Name IS NOT NULL");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string pnpClass = SafeString(obj["PNPClass"], "Sensor");
                components.Add(new HardwareComponentInfo
                {
                    Category = pnpClass.Equals("Biometric", StringComparison.OrdinalIgnoreCase) ? "Biometría" : "Sensores",
                    Name = SafeString(obj["Name"]),
                    Manufacturer = SafeString(obj["Manufacturer"], "Desconocido"),
                    Details = $"Clase PnP: {pnpClass}",
                    Status = SafeString(obj["Status"], "OK")
                });
            }
        }
        catch
        {
            // Ignorado de forma segura
        }
    }

    private static void LoadPnPEntities(List<ConnectedDeviceInfo> devices)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, PNPClass, Manufacturer, Status, DeviceID FROM Win32_PnPEntity WHERE Name IS NOT NULL");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                string name = SafeString(obj["Name"]);
                string pnpClass = SafeString(obj["PNPClass"], "General");
                string manufacturer = SafeString(obj["Manufacturer"], "Desconocido");
                string status = SafeString(obj["Status"], "Desconocido");
                string deviceId = SafeString(obj["DeviceID"]);

                string connType = deviceId.StartsWith("USB", StringComparison.OrdinalIgnoreCase)
                    ? "USB"
                    : deviceId.StartsWith("BTHENUM", StringComparison.OrdinalIgnoreCase) ||
                      deviceId.StartsWith("BT", StringComparison.OrdinalIgnoreCase)
                        ? "Bluetooth"
                        : deviceId.StartsWith("HID", StringComparison.OrdinalIgnoreCase)
                            ? "HID"
                            : "PnP / Sistema";

                devices.Add(new ConnectedDeviceInfo
                {
                    DeviceName = name,
                    DeviceClass = pnpClass,
                    Manufacturer = manufacturer,
                    Status = status,
                    ConnectionType = connType,
                    DeviceId = deviceId
                });
            }
        }
        catch
        {
            // Continuar con registro aunque WMI PnP tenga restricciones
        }
    }

    private static void LoadUsbHistoryFromRegistry(List<ConnectedDeviceInfo> devices)
    {
        string[] usbRootPaths =
        [
            @"SYSTEM\CurrentControlSet\Enum\USB",
            @"SYSTEM\CurrentControlSet\Enum\USBSTOR"
        ];

        foreach (string rootPath in usbRootPaths)
        {
            try
            {
                using RegistryKey? rootKey = Registry.LocalMachine.OpenSubKey(rootPath);
                if (rootKey == null)
                {
                    continue;
                }

                foreach (string deviceSubKeyName in rootKey.GetSubKeyNames())
                {
                    try
                    {
                        using RegistryKey? deviceSubKey = rootKey.OpenSubKey(deviceSubKeyName);
                        if (deviceSubKey == null)
                        {
                            continue;
                        }

                        foreach (string instanceName in deviceSubKey.GetSubKeyNames())
                        {
                            try
                            {
                                using RegistryKey? instanceKey = deviceSubKey.OpenSubKey(instanceName);
                                if (instanceKey == null)
                                {
                                    continue;
                                }

                                string friendlyName = instanceKey.GetValue("FriendlyName") as string
                                                    ?? instanceKey.GetValue("DeviceDesc") as string
                                                    ?? string.Empty;

                                if (string.IsNullOrWhiteSpace(friendlyName))
                                {
                                    continue;
                                }

                                int semicolonIndex = friendlyName.LastIndexOf(';');
                                if (semicolonIndex >= 0 && semicolonIndex + 1 < friendlyName.Length)
                                {
                                    friendlyName = friendlyName[(semicolonIndex + 1)..].Trim();
                                }

                                string mfg = instanceKey.GetValue("Mfg") as string ?? "Desconocido";
                                string service = instanceKey.GetValue("Service") as string ?? "USB";
                                string fullId = $@"{rootPath}\{deviceSubKeyName}\{instanceName}";

                                devices.Add(new ConnectedDeviceInfo
                                {
                                    DeviceName = friendlyName,
                                    DeviceClass = rootPath.EndsWith("USBSTOR", StringComparison.OrdinalIgnoreCase)
                                        ? "Almacenamiento USB"
                                        : $"USB ({service})",
                                    Manufacturer = mfg,
                                    Status = "Registrado en equipo",
                                    ConnectionType = "Historial USB / Registro",
                                    DeviceId = fullId
                                });
                            }
                            catch
                            {
                                // Omitir subclave restringida
                            }
                        }
                    }
                    catch
                    {
                        // Omitir subclave restringida
                    }
                }
            }
            catch
            {
                // Omitir rama del registro si no hay permisos
            }
        }
    }

    private static string SafeString(object? value, string fallback = "No disponible")
    {
        string? text = value?.ToString()?.Trim();
        return string.IsNullOrWhiteSpace(text) ? fallback : text;
    }
}