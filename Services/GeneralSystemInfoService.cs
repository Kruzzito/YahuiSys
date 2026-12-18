using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using YahuiSys.Models;

namespace YahuiSys.Services;

public sealed class GeneralSystemInfoService
{
    public async Task<GeneralSystemInfo> GetSystemInfoAsync()
    {
        return await Task.Run(() =>
        {
            string machineName = SafeGet(() => Environment.MachineName);
            var (ethernetMac, wifiMac, bluetoothMac) = ResolveAdapterMacs();
            string osArchitecture = SafeGet(() => Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit");
            string currentUser = SafeGet(() =>
                !string.IsNullOrWhiteSpace(Environment.UserDomainName)
                    ? $"{Environment.UserDomainName}\\{Environment.UserName}"
                    : Environment.UserName);

            string domainOrWorkgroup = "No disponible";
            string manufacturer = "No disponible";
            string model = "No disponible";
            string biosSerial = "No disponible";
            string osName = SafeGet(() => RuntimeInformation.OSDescription.Trim());
            string osVersion = SafeGet(() => Environment.OSVersion.Version.ToString());
            string lastBootFormatted = "No disponible";
            string uptimeFormatted = "No disponible";

            try
            {
                using var computerSearcher = new ManagementObjectSearcher(
                    "SELECT Name, Domain, Manufacturer, Model FROM Win32_ComputerSystem");
                foreach (ManagementObject obj in computerSearcher.Get())
                {
                    machineName = CleanValue(obj["Name"]?.ToString(), machineName);
                    domainOrWorkgroup = CleanValue(obj["Domain"]?.ToString(), domainOrWorkgroup);
                    manufacturer = CleanValue(obj["Manufacturer"]?.ToString(), manufacturer);
                    model = CleanValue(obj["Model"]?.ToString(), model);
                    break;
                }
            }
            catch
            {
                // Valores de respaldo.
            }

            try
            {
                using var biosSearcher = new ManagementObjectSearcher(
                    "SELECT SerialNumber FROM Win32_BIOS");
                foreach (ManagementObject obj in biosSearcher.Get())
                {
                    biosSerial = CleanValue(obj["SerialNumber"]?.ToString(), biosSerial);
                    break;
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }

            try
            {
                using var osSearcher = new ManagementObjectSearcher(
                    "SELECT Caption, Version, LastBootUpTime FROM Win32_OperatingSystem");
                foreach (ManagementObject obj in osSearcher.Get())
                {
                    osName = CleanValue(obj["Caption"]?.ToString(), osName);
                    osVersion = CleanValue(obj["Version"]?.ToString(), osVersion);

                    string? rawBoot = obj["LastBootUpTime"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(rawBoot))
                    {
                        DateTime bootDate = ManagementDateTimeConverter.ToDateTime(rawBoot);
                        lastBootFormatted = bootDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

                        TimeSpan uptime = DateTime.Now - bootDate;
                        if (uptime.TotalSeconds >= 0)
                        {
                            uptimeFormatted = $"{(int)uptime.TotalDays}d {uptime.Hours:D2}h {uptime.Minutes:D2}m";
                        }
                    }
                    break;
                }
            }
            catch
            {
                long tickMs = Environment.TickCount64;
                if (tickMs > 0)
                {
                    TimeSpan uptime = TimeSpan.FromMilliseconds(tickMs);
                    uptimeFormatted = $"{(int)uptime.TotalDays}d {uptime.Hours:D2}h {uptime.Minutes:D2}m";
                    lastBootFormatted = (DateTime.Now - uptime).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                }
            }

            return new GeneralSystemInfo
            {
                MachineName = machineName,
                DomainOrWorkgroup = domainOrWorkgroup,
                EthernetMac = ethernetMac,
                WifiMac = wifiMac,
                BluetoothMac = bluetoothMac,
                Manufacturer = manufacturer,
                Model = model,
                BiosSerialNumber = biosSerial,
                OsName = osName,
                OsVersion = osVersion,
                OsArchitecture = osArchitecture,
                CurrentUser = currentUser,
                LastBootTime = lastBootFormatted,
                Uptime = uptimeFormatted
            };
        });
    }

    private static (string EthernetMac, string WifiMac, string BluetoothMac) ResolveAdapterMacs()
    {
        string? ethernet = null;
        string? wifi = null;
        string? bluetooth = null;

        try
        {
            var nics = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .ToList();

            // Ethernet: incluye Ethernet tradicional y adaptadores físicos/USB/Dock aunque el cable esté desconectado
            var ethNic = nics
                .Where(n => IsEthernetCandidate(n) && !IsVirtualAdapter(n.Name, n.Description))
                .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up)
                .ThenByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                                       n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                .ThenByDescending(n => n.Speed)
                .FirstOrDefault(n => IsValidMac(FormatHexMac(n.GetPhysicalAddress().ToString())));

            if (ethNic is not null)
            {
                string mac = FormatHexMac(ethNic.GetPhysicalAddress().ToString());
                string statusTag = ethNic.OperationalStatus == OperationalStatus.Up ? "Conectado" : "Desconectado";
                ethernet = $"{mac} ({ethNic.Name} · {statusTag})";
            }

            // Wi-Fi
            var wifiNic = nics
                .Where(n =>
                    n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                    !IsVirtualAdapter(n.Name, n.Description))
                .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up)
                .ThenByDescending(n => n.Speed)
                .FirstOrDefault(n => IsValidMac(FormatHexMac(n.GetPhysicalAddress().ToString())));

            if (wifiNic is not null)
            {
                string mac = FormatHexMac(wifiNic.GetPhysicalAddress().ToString());
                wifi = $"{mac} ({wifiNic.Name})";
            }

            // Bluetooth
            var btNic = nics
                .Where(n => IsBluetoothAdapter(n.Name, n.Description))
                .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up)
                .FirstOrDefault(n => IsValidMac(FormatHexMac(n.GetPhysicalAddress().ToString())));

            if (btNic is not null)
            {
                string mac = FormatHexMac(btNic.GetPhysicalAddress().ToString());
                bluetooth = $"{mac} ({btNic.Name})";
            }
        }
        catch
        {
            // Continuar con respaldo WMI.
        }

        // Respaldo WMI: no exige IPEnabled = TRUE para que aparezca la MAC aunque no haya cable/IP
        if (string.IsNullOrWhiteSpace(ethernet) || string.IsNullOrWhiteSpace(wifi) || string.IsNullOrWhiteSpace(bluetooth))
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, MACAddress, NetConnectionID, AdapterTypeId, PhysicalAdapter FROM Win32_NetworkAdapter WHERE MACAddress IS NOT NULL");
                foreach (ManagementObject obj in searcher.Get())
                {
                    string mac = FormatHexMac(obj["MACAddress"]?.ToString());
                    if (!IsValidMac(mac))
                    {
                        continue;
                    }

                    string name = obj["Name"]?.ToString()?.Trim() ?? string.Empty;
                    string connId = obj["NetConnectionID"]?.ToString()?.Trim() ?? string.Empty;
                    string combined = $"{name} {connId}";
                    string label = !string.IsNullOrWhiteSpace(connId) ? connId : name;

                    if (string.IsNullOrWhiteSpace(bluetooth) && IsBluetoothAdapter(name, connId))
                    {
                        bluetooth = string.IsNullOrWhiteSpace(label) ? mac : $"{mac} ({label})";
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(wifi) &&
                        (combined.Contains("wi-fi", StringComparison.OrdinalIgnoreCase) ||
                         combined.Contains("wireless", StringComparison.OrdinalIgnoreCase) ||
                         combined.Contains("802.11", StringComparison.OrdinalIgnoreCase)) &&
                        !IsVirtualAdapter(name, connId))
                    {
                        wifi = string.IsNullOrWhiteSpace(label) ? mac : $"{mac} ({label})";
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(ethernet) &&
                        !IsVirtualAdapter(name, connId) &&
                        (combined.Contains("ethernet", StringComparison.OrdinalIgnoreCase) ||
                         combined.Contains("gigabit", StringComparison.OrdinalIgnoreCase) ||
                         combined.Contains("realtek", StringComparison.OrdinalIgnoreCase) ||
                         combined.Contains("intel(r) ethernet", StringComparison.OrdinalIgnoreCase) ||
                         combined.Contains("usb lan", StringComparison.OrdinalIgnoreCase) ||
                         combined.Contains("usb ethernet", StringComparison.OrdinalIgnoreCase) ||
                         obj["AdapterTypeId"]?.ToString() == "0"))
                    {
                        ethernet = string.IsNullOrWhiteSpace(label) ? mac : $"{mac} ({label})";
                    }
                }
            }
            catch
            {
                // Ignorado de forma segura.
            }
        }

        return (
            ethernet ?? "No disponible",
            wifi ?? "No disponible",
            bluetooth ?? "No disponible"
        );
    }

    private static bool IsEthernetCandidate(NetworkInterface nic)
    {
        if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
            nic.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ||
            nic.NetworkInterfaceType == NetworkInterfaceType.FastEthernetFx ||
            nic.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT)
        {
            return true;
        }

        if (IsBluetoothAdapter(nic.Name, nic.Description) ||
            nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
        {
            return false;
        }

        string combined = $"{nic.Name} {nic.Description}";
        return combined.Contains("ethernet", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("lan", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("rj45", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("dock", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBluetoothAdapter(string? name, string? description)
    {
        string text = $"{name} {description}".ToLowerInvariant();
        return text.Contains("bluetooth");
    }

    private static bool IsVirtualAdapter(string? name, string? description)
    {
        string text = $"{name} {description}".ToLowerInvariant();
        string[] keywords =
        [
            "virtual", "vmware", "hyper-v", "vethernet", "vbox", "virtualbox",
            "docker", "wsl", "loopback", "pseudo", "wi-fi direct", "microsoft wi-fi direct"
        ];
        return keywords.Any(k => text.Contains(k));
    }

    private static bool IsValidMac(string mac) =>
        !string.IsNullOrWhiteSpace(mac) && mac != "00:00:00:00:00:00";

    private static string FormatHexMac(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string hexOnly = new string(raw.Where(Uri.IsHexDigit).ToArray());
        if (hexOnly.Length < 12)
        {
            return string.Empty;
        }

        hexOnly = hexOnly[..12].ToUpperInvariant();
        IEnumerable<string> octets = Enumerable.Range(0, 6).Select(i => hexOnly.Substring(i * 2, 2));
        return string.Join(":", octets);
    }

    private static string SafeGet(Func<string?> getter)
    {
        try
        {
            string? value = getter();
            return string.IsNullOrWhiteSpace(value) ? "No disponible" : value.Trim();
        }
        catch
        {
            return "No disponible";
        }
    }

    private static string CleanValue(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }
}