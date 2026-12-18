using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using YahuiSys.Models;

namespace YahuiSys.Services;

public sealed class NetworkAuditService
{
    private readonly LinkDiscoveryService _linkDiscoveryService = new();

    public Task<MacEndpointsSummary> GetMacAndActiveNetworkAsync()
    {
        return Task.Run(() =>
        {
            string ethernetMac = "No disponible";
            string ethernetState = "No detectado";
            string wifiMac = "No disponible";
            string wifiState = "No detectado";
            string activeIp = "Sin IPv4";
            string subnetMask = "255.255.255.0";
            string gatewayIp = "No disponible";
            string connectionMode = "Sin red activa";

            List<NetworkInterface> nics = [];
            try
            {
                nics = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .ToList();
            }
            catch
            {
                // Continuar con respaldo WMI si aplica
            }

            NetworkInterface? ethNic = nics
                .Where(n => IsEthernetCandidate(n) && !IsVirtualAdapter(n.Name, n.Description))
                .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up)
                .ThenByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                                       n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                .ThenByDescending(n => n.Speed)
                .FirstOrDefault(n => IsValidMac(FormatMac(n.GetPhysicalAddress())));

            if (ethNic != null)
            {
                ethernetMac = FormatMac(ethNic.GetPhysicalAddress());
                ethernetState = ethNic.OperationalStatus == OperationalStatus.Up
                    ? $"Conectado ({ethNic.Name})"
                    : $"Desconectado ({ethNic.Name})";
            }

            NetworkInterface? wifiNic = nics
                .Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                            !IsVirtualAdapter(n.Name, n.Description))
                .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up)
                .ThenByDescending(n => n.Speed)
                .FirstOrDefault(n => IsValidMac(FormatMac(n.GetPhysicalAddress())));

            if (wifiNic != null)
            {
                wifiMac = FormatMac(wifiNic.GetPhysicalAddress());
                wifiState = wifiNic.OperationalStatus == OperationalStatus.Up
                    ? $"Conectado ({wifiNic.Name})"
                    : $"Inactivo ({wifiNic.Name})";
            }

            if (ethernetMac == "No disponible" || wifiMac == "No disponible")
            {
                try
                {
                    using ManagementObjectSearcher searcher = new(
                        "SELECT Name, MACAddress, NetConnectionID, AdapterTypeId FROM Win32_NetworkAdapter WHERE MACAddress IS NOT NULL");

                    foreach (ManagementBaseObject obj in searcher.Get())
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

                        if (ethernetMac == "No disponible" &&
                            !IsVirtualAdapter(name, connId) &&
                            !IsWifiAdapter(name, connId) &&
                            (combined.Contains("ethernet", StringComparison.OrdinalIgnoreCase) ||
                             combined.Contains("gigabit", StringComparison.OrdinalIgnoreCase) ||
                             combined.Contains("usb lan", StringComparison.OrdinalIgnoreCase) ||
                             obj["AdapterTypeId"]?.ToString() == "0"))
                        {
                            ethernetMac = mac;
                            ethernetState = string.IsNullOrWhiteSpace(label) ? "Detectado" : label;
                        }
                        else if (wifiMac == "No disponible" &&
                                 !IsVirtualAdapter(name, connId) &&
                                 IsWifiAdapter(name, connId))
                        {
                            wifiMac = mac;
                            wifiState = string.IsNullOrWhiteSpace(label) ? "Detectado" : label;
                        }
                    }
                }
                catch
                {
                    // Ignorado de forma segura
                }
            }

            NetworkInterface? activeNic = nics
                .Where(n => n.OperationalStatus == OperationalStatus.Up && !IsVirtualAdapter(n.Name, n.Description))
                .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                .ThenByDescending(n => n.Speed)
                .FirstOrDefault(n => n.GetIPProperties().UnicastAddresses
                    .Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(u.Address)));

            if (activeNic != null)
            {
                IPInterfaceProperties props = activeNic.GetIPProperties();
                UnicastIPAddressInformation? uip4 = props.UnicastAddresses
                    .FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(u.Address));

                if (uip4 != null)
                {
                    activeIp = uip4.Address.ToString();
                    subnetMask = uip4.IPv4Mask?.ToString() ?? "255.255.255.0";
                }

                string? gw = props.GatewayAddresses
                    .Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(g => g.Address.ToString())
                    .FirstOrDefault();

                if (!string.IsNullOrWhiteSpace(gw))
                {
                    gatewayIp = gw;
                }

                connectionMode = activeNic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                    ? "Wi-Fi"
                    : "Ethernet";
            }

            return new MacEndpointsSummary
            {
                EthernetMac = ethernetMac,
                EthernetState = ethernetState,
                WifiMac = wifiMac,
                WifiState = wifiState,
                ActiveIp = activeIp,
                SubnetMask = subnetMask,
                GatewayIp = gatewayIp,
                ConnectionMode = connectionMode
            };
        });
    }

    public Task<NodeTopologyInfo> DiscoverNodeTopologyAsync(
        MacEndpointsSummary networkInfo,
        IProgress<string>? progress,
        CancellationToken cancellationToken,
        int listenSeconds = 60)
    {
        return _linkDiscoveryService.DiscoverNodeTopologyAsync(
            networkInfo,
            progress,
            cancellationToken,
            listenSeconds);
    }

    public Task<NodeTopologyInfo> CaptureLinkLikeMiniTSharkAsync(
        MacEndpointsSummary networkInfo,
        IProgress<string>? progress,
        CancellationToken cancellationToken,
        int listenSeconds = 60)
    {
        return _linkDiscoveryService.DiscoverNodeTopologyAsync(
            networkInfo,
            progress,
            cancellationToken,
            listenSeconds);
    }

    public async Task<List<ScannedHostInfo>> ScanSubnetAsync(
        string localIpText,
        string subnetMaskText,
        IProgress<(int Percent, string Status)>? progress,
        CancellationToken cancellationToken)
    {
        if (!IPAddress.TryParse(localIpText, out IPAddress? localIp) ||
            !IPAddress.TryParse(subnetMaskText, out IPAddress? mask) ||
            localIp.AddressFamily != AddressFamily.InterNetwork ||
            mask.AddressFamily != AddressFamily.InterNetwork)
        {
            return [];
        }

        uint ipNum = IpToUInt32(localIp);
        uint maskNum = IpToUInt32(mask);
        uint networkNum = ipNum & maskNum;
        uint broadcastNum = networkNum | ~maskNum;

        if (broadcastNum <= networkNum + 1)
        {
            return [];
        }

        uint firstHost = networkNum + 1;
        uint lastHost = broadcastNum - 1;
        long totalHosts = lastHost - firstHost + 1;

        if (totalHosts > 1024)
        {
            lastHost = firstHost + 1023;
            totalHosts = 1024;
        }

        Dictionary<string, string> arpTable = await Task.Run(GetArpTableMap, cancellationToken);

        List<ScannedHostInfo> results = new((int)totalHosts);
        object syncLock = new();
        int completed = 0;

        using SemaphoreSlim throttler = new(48);
        List<Task> tasks = [];

        for (uint current = firstHost; current <= lastHost; current++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            uint hostNumeric = current;
            string hostIp = UInt32ToIp(hostNumeric).ToString();

            await throttler.WaitAsync(cancellationToken);

            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    bool alive = false;
                    long elapsedMs = -1;

                    try
                    {
                        using Ping ping = new();
                        PingReply reply = await ping.SendPingAsync(hostIp, 350);
                        if (reply.Status == IPStatus.Success)
                        {
                            alive = true;
                            elapsedMs = reply.RoundtripTime;
                        }
                    }
                    catch
                    {
                        // Ignorar error puntual de ping
                    }

                    arpTable.TryGetValue(hostIp, out string? mac);
                    bool hasArpMac = !string.IsNullOrWhiteSpace(mac) &&
                                     !mac.Equals("00-00-00-00-00-00", StringComparison.OrdinalIgnoreCase);

                    if (!alive && hasArpMac)
                    {
                        alive = true;
                    }

                    string hostName = "—";
                    if (alive)
                    {
                        try
                        {
                            IPHostEntry entry = await Dns.GetHostEntryAsync(hostIp);
                            if (!string.IsNullOrWhiteSpace(entry.HostName))
                            {
                                hostName = entry.HostName;
                            }
                        }
                        catch
                        {
                            // Sin resolución DNS inversa
                        }
                    }

                    ScannedHostInfo item = new()
                    {
                        IpAddress = hostIp,
                        IpNumeric = hostNumeric,
                        IsAlive = alive,
                        StatusLabel = alive ? "Activo" : "Sin respuesta",
                        HostName = hostName,
                        MacAddress = hasArpMac ? mac! : "—",
                        VendorHint = hasArpMac ? GetVendorHintFromMac(mac!) : "—",
                        ResponseTimeMs = elapsedMs >= 0 ? $"{elapsedMs} ms" : (hasArpMac ? "ARP" : "—"),
                        TopologySummary = hostIp == localIpText ? "Equipo local" : (alive ? "En subred activa" : "—")
                    };

                    lock (syncLock)
                    {
                        results.Add(item);
                        completed++;
                        if (completed % 8 == 0 || completed == totalHosts)
                        {
                            int pct = (int)((completed * 100.0) / totalHosts);
                            progress?.Report((Math.Clamp(pct, 1, 100), $"Escaneando red... {completed}/{totalHosts} IPs ({hostIp})"));
                        }
                    }
                }
                finally
                {
                    throttler.Release();
                }
            }, cancellationToken));
        }

        await Task.WhenAll(tasks);

        return results
            .OrderBy(r => r.IpNumeric)
            .Select((r, idx) => new ScannedHostInfo
            {
                Index = idx + 1,
                IpAddress = r.IpAddress,
                IpNumeric = r.IpNumeric,
                IsAlive = r.IsAlive,
                StatusLabel = r.StatusLabel,
                HostName = r.HostName,
                MacAddress = r.MacAddress,
                VendorHint = r.VendorHint,
                ResponseTimeMs = r.ResponseTimeMs,
                TopologySummary = r.TopologySummary
            })
            .ToList();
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

        if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
        {
            return false;
        }

        string combined = $"{nic.Name} {nic.Description}";
        return combined.Contains("ethernet", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("lan", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("dock", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWifiAdapter(string? name, string? description)
    {
        string text = $"{name} {description}".ToLowerInvariant();
        return text.Contains("wi-fi") || text.Contains("wireless") || text.Contains("802.11");
    }

    private static bool IsVirtualAdapter(string? name, string? description)
    {
        string text = $"{name} {description}".ToLowerInvariant();
        string[] keywords =
        [
            "virtual", "vmware", "hyper-v", "vethernet", "vbox", "virtualbox",
            "docker", "wsl", "loopback", "pseudo", "wi-fi direct", "bluetooth", "vpn", "tap-"
        ];
        return keywords.Any(k => text.Contains(k));
    }

    private static bool IsValidMac(string mac) =>
        !string.IsNullOrWhiteSpace(mac) && mac != "00:00:00:00:00:00" && mac != "No disponible";

    private static string FormatMac(PhysicalAddress? address)
    {
        byte[]? bytes = address?.GetAddressBytes();
        if (bytes == null || bytes.Length < 6)
        {
            return "No disponible";
        }
        return string.Join(":", bytes.Take(6).Select(b => b.ToString("X2")));
    }

    private static string FormatHexMac(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "No disponible";
        }

        string hex = new string(raw.Where(Uri.IsHexDigit).ToArray());
        if (hex.Length < 12)
        {
            return "No disponible";
        }

        hex = hex[..12].ToUpperInvariant();
        return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    private static string GetVendorHintFromMac(string mac)
    {
        string clean = mac.Replace("-", string.Empty).Replace(":", string.Empty).ToUpperInvariant();
        if (clean.Length < 6)
        {
            return "—";
        }

        return clean[..6] switch
        {
            "005056" or "000C29" or "000569" => "VMware",
            "080027" => "VirtualBox",
            "00155D" => "Microsoft Hyper-V",
            "B827EB" or "DCA632" or "E45F01" => "Raspberry Pi",
            "001A11" or "3C5AB4" or "F4F5D8" => "Google",
            "ACDE48" or "A483E7" or "3C22FB" => "Apple",
            _ => $"OUI {clean[..2]}:{clean[2..4]}:{clean[4..6]}"
        };
    }

    private static uint IpToUInt32(IPAddress ip)
    {
        byte[] bytes = ip.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static IPAddress UInt32ToIp(uint value)
    {
        byte[] bytes =
        [
            (byte)((value >> 24) & 0xFF),
            (byte)((value >> 16) & 0xFF),
            (byte)((value >> 8) & 0xFF),
            (byte)(value & 0xFF)
        ];
        return new IPAddress(bytes);
    }

    private static Dictionary<string, string> GetArpTableMap()
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);

        try
        {
            int size = 0;
            GetIpNetTable(IntPtr.Zero, ref size, false);
            if (size <= 0)
            {
                return map;
            }

            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (GetIpNetTable(buffer, ref size, false) != 0)
                {
                    return map;
                }

                int entries = Marshal.ReadInt32(buffer);
                int rowSize = Marshal.SizeOf<MibIpNetRow>();
                IntPtr current = IntPtr.Add(buffer, 4);

                for (int i = 0; i < entries; i++)
                {
                    MibIpNetRow row = Marshal.PtrToStructure<MibIpNetRow>(current);
                    if (row.PhysAddrLen > 0)
                    {
                        string ip = new IPAddress(row.Addr).ToString();
                        string mac = string.Join("-", row.PhysAddr.Take((int)row.PhysAddrLen).Select(b => b.ToString("X2")));
                        map[ip] = mac;
                    }
                    current = IntPtr.Add(current, rowSize);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            // Ignorado
        }

        return map;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern int GetIpNetTable(IntPtr pIpNetTable, ref int pdwSize, bool bOrder);

    [StructLayout(LayoutKind.Sequential)]
    private struct MibIpNetRow
    {
        public uint Index;
        public uint PhysAddrLen;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] PhysAddr;
        public uint Addr;
        public uint Type;
    }
}