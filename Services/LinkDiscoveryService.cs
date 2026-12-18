using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using YahuiSys.Models;

namespace YahuiSys.Services;

public sealed class LinkDiscoveryService
{
    private static readonly string[] VirtualInterfaceKeywords =
    [
        "loopback",
        "vethernet",
        "hyper-v",
        "vmware",
        "virtualbox",
        "vbox",
        "virtual",
        "docker",
        "wsl",
        "bluetooth",
        "npcap",
        "pseudo",
        "teredo",
        "isatap",
        "6to4",
        "wan miniport",
        "wi-fi direct",
        "vpn",
        "tap-",
        "tun"
    ];

    public async Task<NodeTopologyInfo> DiscoverNodeTopologyAsync(
        MacEndpointsSummary networkInfo,
        IProgress<string>? progress,
        CancellationToken cancellationToken,
        int listenSeconds = 60)
    {
        string switchName = "No reportado por el nodo";
        string portName = "No reportado por el nodo";
        string vlanId = "No reportada por el nodo";
        string mdfOrIdf = "No determinado";
        string note = "No se obtuvieron datos de Switch, Puerto o VLAN desde el nodo.";

        string? vlanReg = await Task.Run(TryGetVlanFromRegistry, cancellationToken);
        if (!string.IsNullOrWhiteSpace(vlanReg))
        {
            vlanId = vlanReg;
            note = "VLAN detectada desde la configuración del adaptador.";
        }

        if (networkInfo.ConnectionMode == "Wi-Fi")
        {
            string? ssid = await Task.Run(TryGetCurrentWifiSsid, cancellationToken);
            if (!string.IsNullOrWhiteSpace(ssid))
            {
                portName = $"SSID: {ssid}";
            }
        }

        string? tsharkPath = FindTSharkExecutable();
        if (!string.IsNullOrWhiteSpace(tsharkPath))
        {
            progress?.Report("Consultando interfaces físicas disponibles en TShark...");
            (List<string> candidateIndices, string ifaceListOutput) = await GetOrderedCandidateInterfacesAsync(
                tsharkPath,
                networkInfo,
                cancellationToken);

            if (candidateIndices.Count > 0)
            {
                int perInterfaceSeconds = Math.Max(8, listenSeconds / candidateIndices.Count);
                List<string> triedInterfaces = [];

                foreach (string ifaceIndex in candidateIndices)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    triedInterfaces.Add($"#{ifaceIndex}");

                    NodeTopologyInfo? tsharkResult = await CaptureWithTSharkAsync(
                        tsharkPath,
                        ifaceIndex,
                        $"Interfaz #{ifaceIndex} ({triedInterfaces.Count}/{candidateIndices.Count})",
                        progress,
                        cancellationToken,
                        perInterfaceSeconds);

                    if (tsharkResult != null)
                    {
                        string resolvedSwitch = !string.IsNullOrWhiteSpace(tsharkResult.SwitchName) &&
                                                tsharkResult.SwitchName != "No reportado por el nodo"
                            ? tsharkResult.SwitchName
                            : switchName;

                        string resolvedPort = !string.IsNullOrWhiteSpace(tsharkResult.PortName) &&
                                              tsharkResult.PortName != "No reportado por el nodo"
                            ? tsharkResult.PortName
                            : portName;

                        string resolvedVlan = !string.IsNullOrWhiteSpace(tsharkResult.VlanId) &&
                                              tsharkResult.VlanId != "No reportada por el nodo"
                            ? tsharkResult.VlanId
                            : vlanId;

                        string resolvedMdfIdf = ClassifyMdfIdf($"{resolvedSwitch} {resolvedPort}");

                        return new NodeTopologyInfo
                        {
                            SwitchName = resolvedSwitch,
                            PortName = resolvedPort,
                            VlanId = resolvedVlan,
                            MdfOrIdf = resolvedMdfIdf,
                            StatusNote = tsharkResult.StatusNote
                        };
                    }
                }

                note = $"TShark revisó {string.Join(", ", triedInterfaces)} ({perInterfaceSeconds}s c/u) sin recibir tramas LLDP/CDP.";
            }
            else
            {
                string firstErr = ifaceListOutput
                    .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault() ?? "sin salida en tshark -D";
                note = $"TShark hallado ({tsharkPath}), pero no se listaron interfaces ({firstErr}).";
            }
        }
        else
        {
            note = $"No se encontró tshark.exe junto a '{AppContext.BaseDirectory}' ni en Wireshark.";
        }

        if (IPAddress.TryParse(networkInfo.GatewayIp, out IPAddress? gwAddr) &&
            gwAddr.AddressFamily == AddressFamily.InterNetwork)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report($"Consultando respuesta SNMP básica en gateway ({gwAddr})...");

            string? sysName = await Task.Run(
                () => TryQuerySnmpV2GetString(gwAddr, "public", "1.3.6.1.2.1.1.5.0"),
                cancellationToken);
            string? sysLoc = await Task.Run(
                () => TryQuerySnmpV2GetString(gwAddr, "public", "1.3.6.1.2.1.1.6.0"),
                cancellationToken);

            if (!string.IsNullOrWhiteSpace(sysName))
            {
                switchName = sysName;
                if (!string.IsNullOrWhiteSpace(sysLoc))
                {
                    portName = sysLoc;
                }
                mdfOrIdf = ClassifyMdfIdf($"{sysName} {sysLoc}");
                note = "Información obtenida vía SNMP del gateway.";
            }
        }

        if (mdfOrIdf == "No determinado")
        {
            mdfOrIdf = ClassifyMdfIdf($"{switchName} {portName}");
        }

        return new NodeTopologyInfo
        {
            SwitchName = switchName,
            PortName = portName,
            VlanId = vlanId,
            MdfOrIdf = mdfOrIdf,
            StatusNote = note
        };
    }

    private static string? FindTSharkExecutable()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidatePaths =
        [
            System.IO.Path.Combine(baseDir, "tshark", "tshark.exe"),
            System.IO.Path.Combine(baseDir, "TShark", "tshark.exe"),
            System.IO.Path.Combine(baseDir, "Tools", "TShark", "tshark.exe"),
            System.IO.Path.Combine(baseDir, "Wireshark", "tshark.exe"),
            System.IO.Path.Combine(baseDir, "tshark.exe"),
            @"C:\Program Files\Wireshark\tshark.exe",
            @"C:\Program Files (x86)\Wireshark\tshark.exe"
        ];

        string? direct = candidatePaths.FirstOrDefault(System.IO.File.Exists);
        if (!string.IsNullOrWhiteSpace(direct))
        {
            return direct;
        }

        try
        {
            if (System.IO.Directory.Exists(baseDir))
            {
                foreach (string subDir in System.IO.Directory.GetDirectories(baseDir))
                {
                    string candidate = System.IO.Path.Combine(subDir, "tshark.exe");
                    if (System.IO.File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }
        catch
        {
            // Ignorado de forma segura
        }

        return null;
    }

    private static bool IsVirtualInterfaceLine(string line)
    {
        return VirtualInterfaceKeywords.Any(k => line.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<(List<string> Indices, string RawOutput)> GetOrderedCandidateInterfacesAsync(
        string tsharkPath,
        MacEndpointsSummary networkInfo,
        CancellationToken cancellationToken)
    {
        try
        {
            ProcessStartInfo psi = new(tsharkPath, "-D")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = System.IO.Path.GetDirectoryName(tsharkPath) ?? AppContext.BaseDirectory
            };

            using Process? proc = Process.Start(psi);
            if (proc == null)
            {
                return ([], "No se pudo iniciar tshark -D");
            }

            string stdout = await proc.StandardOutput.ReadToEndAsync(cancellationToken);
            string stderr = await proc.StandardError.ReadToEndAsync(cancellationToken);
            await proc.WaitForExitAsync(cancellationToken);

            string combined = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
            string targetMacDash = networkInfo.EthernetMac.Replace(":", "-").ToLowerInvariant();
            string targetMacColon = networkInfo.EthernetMac.ToLowerInvariant();
            string targetIp = networkInfo.ActiveIp;

            List<(string Index, string Line)> allParsed = [];
            foreach (string rawLine in stdout.Split('\n'))
            {
                string line = rawLine.Trim();
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                int dotIdx = line.IndexOf('.');
                if (dotIdx <= 0)
                {
                    continue;
                }

                string idxToken = line[..dotIdx].Trim();
                if (int.TryParse(idxToken, out _))
                {
                    allParsed.Add((idxToken, line));
                }
            }

            int ScoreInterface((string Index, string Line) item)
            {
                string l = item.Line;
                if (IsVirtualInterfaceLine(l))
                {
                    return 999;
                }

                if ((!string.IsNullOrWhiteSpace(targetIp) && targetIp != "Sin IPv4" && l.Contains(targetIp, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(targetMacDash) && targetMacDash != "no disponible" && l.Contains(targetMacDash, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(targetMacColon) && targetMacColon != "no disponible" && l.Contains(targetMacColon, StringComparison.OrdinalIgnoreCase)))
                {
                    return 0;
                }

                if (networkInfo.ConnectionMode == "Wi-Fi" && l.Contains("(Wi-Fi)", StringComparison.OrdinalIgnoreCase))
                {
                    return 1;
                }

                if (l.Contains("(Ethernet)", StringComparison.OrdinalIgnoreCase) &&
                    !l.Contains("área local", StringComparison.OrdinalIgnoreCase) &&
                    !l.Contains("area local", StringComparison.OrdinalIgnoreCase))
                {
                    return 2;
                }

                if (l.Contains("(Wi-Fi)", StringComparison.OrdinalIgnoreCase))
                {
                    return 3;
                }

                if (!l.Contains("área local", StringComparison.OrdinalIgnoreCase) &&
                    !l.Contains("area local", StringComparison.OrdinalIgnoreCase))
                {
                    return 4;
                }

                return 10;
            }

            // Excluir adaptadores virtuales y loopback para evitar esperas inútiles
            List<string> physicalOnly = allParsed
                .Where(x => !IsVirtualInterfaceLine(x.Line))
                .OrderBy(ScoreInterface)
                .Select(x => x.Index)
                .Distinct()
                .ToList();

            // Respaldo por si el equipo corre dentro de una VM donde todas las NIC parezcan virtuales
            if (physicalOnly.Count == 0)
            {
                physicalOnly = allParsed
                    .Where(x => !x.Line.Contains("loopback", StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.Index)
                    .Distinct()
                    .ToList();
            }

            return (physicalOnly, combined);
        }
        catch (Exception ex)
        {
            return ([], ex.Message);
        }
    }

    private static async Task<NodeTopologyInfo?> CaptureWithTSharkAsync(
        string tsharkPath,
        string interfaceIndex,
        string ifaceLabel,
        IProgress<string>? progress,
        CancellationToken cancellationToken,
        int listenSeconds)
    {
        string args =
            $"-i {interfaceIndex} -c 1 " +
            "-f \"ether proto 0x88cc or ether[20:2] = 0x2000\" " +
            "-Y \"lldp || cdp\" -T fields -E \"separator=|\" -E quote=n -E occurrence=f " +
            "-e lldp.tlv.system.name -e lldp.port.id -e lldp.port.desc -e lldp.ieee.802_1.port_vlan.id " +
            "-e cdp.deviceid -e cdp.portid -e cdp.native_vlan";

        ProcessStartInfo psi = new(tsharkPath, args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = System.IO.Path.GetDirectoryName(tsharkPath) ?? AppContext.BaseDirectory
        };

        using Process? proc = Process.Start(psi);
        if (proc == null)
        {
            return null;
        }

        Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);

        Stopwatch sw = Stopwatch.StartNew();
        while (!proc.HasExited)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int elapsed = (int)sw.Elapsed.TotalSeconds;
            int remaining = Math.Max(0, listenSeconds - elapsed);
            progress?.Report($"Escuchando LLDP/CDP en {ifaceLabel}... {elapsed}s ({remaining}s restantes)");

            if (sw.Elapsed.TotalSeconds >= listenSeconds)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Ignorado al detener proceso por tiempo límite
                }
                break;
            }

            await Task.Delay(250, cancellationToken);
        }

        string stdout = string.Empty;
        try
        {
            stdout = await stdoutTask;
            _ = await stderrTask;
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignorado
            }
            throw;
        }
        catch
        {
            // Ignorado si se detuvo por tiempo límite
        }

        string? line = stdout
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(l => l.Contains('|'));

        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        string[] cols = line.Split('|');
        string GetCol(int index) => index < cols.Length ? cols[index].Trim() : string.Empty;

        string lldpSysName = GetCol(0);
        string lldpPortId = GetCol(1);
        string lldpPortDesc = GetCol(2);
        string lldpVlan = GetCol(3);
        string cdpDeviceId = GetCol(4);
        string cdpPortId = GetCol(5);
        string cdpVlan = GetCol(6);

        string swName = !string.IsNullOrWhiteSpace(lldpSysName)
            ? lldpSysName
            : (!string.IsNullOrWhiteSpace(cdpDeviceId) ? cdpDeviceId : "No reportado por el nodo");

        string port = !string.IsNullOrWhiteSpace(lldpPortId)
            ? lldpPortId
            : (!string.IsNullOrWhiteSpace(lldpPortDesc)
                ? lldpPortDesc
                : (!string.IsNullOrWhiteSpace(cdpPortId) ? cdpPortId : "No reportado por el nodo"));

        string vlan = !string.IsNullOrWhiteSpace(lldpVlan)
            ? lldpVlan
            : (!string.IsNullOrWhiteSpace(cdpVlan) ? cdpVlan : "No reportada por el nodo");

        return new NodeTopologyInfo
        {
            SwitchName = swName,
            PortName = port,
            VlanId = vlan,
            MdfOrIdf = ClassifyMdfIdf($"{swName} {port}"),
            StatusNote = $"Información capturada vía TShark en {ifaceLabel}."
        };
    }

    private static string ClassifyMdfIdf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "No determinado";
        }

        if (text.Contains("MDF", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("CORE", StringComparison.OrdinalIgnoreCase))
        {
            return "MDF (Principal)";
        }

        if (text.Contains("IDF", StringComparison.OrdinalIgnoreCase))
        {
            return "IDF (Intermedio)";
        }

        return "No determinado";
    }

    private static string? TryGetVlanFromRegistry()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}",
                writable: false);
            if (key == null)
            {
                return null;
            }

            foreach (string sub in key.GetSubKeyNames())
            {
                try
                {
                    using var subKey = key.OpenSubKey(sub, writable: false);
                    string? vlan = subKey?.GetValue("VlanID")?.ToString()
                                  ?? subKey?.GetValue("VLANID")?.ToString();
                    if (!string.IsNullOrWhiteSpace(vlan) && vlan != "0")
                    {
                        return vlan;
                    }
                }
                catch (System.Security.SecurityException)
                {
                    // Omitir subclaves protegidas
                }
            }
        }
        catch
        {
            // Ignorado
        }

        return null;
    }

    private static string? TryGetCurrentWifiSsid()
    {
        try
        {
            ProcessStartInfo psi = new("netsh", "wlan show interfaces")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true
            };
            using Process? proc = Process.Start(psi);
            if (proc == null)
            {
                return null;
            }

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(2500);

            foreach (string rawLine in output.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("SSID", StringComparison.OrdinalIgnoreCase) &&
                    !line.StartsWith("BSSID", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = line.IndexOf(':');
                    if (idx >= 0 && idx + 1 < line.Length)
                    {
                        string ssid = line[(idx + 1)..].Trim();
                        if (!string.IsNullOrWhiteSpace(ssid))
                        {
                            return ssid;
                        }
                    }
                }
            }
        }
        catch
        {
            // Ignorado
        }

        return null;
    }

    private static string? TryQuerySnmpV2GetString(IPAddress targetIp, string community, string oid)
    {
        try
        {
            byte[] packet = BuildSnmpV2GetRequest(community, oid);
            using UdpClient udp = new();
            udp.Client.ReceiveTimeout = 350;
            udp.Client.SendTimeout = 350;

            udp.Send(packet, packet.Length, new IPEndPoint(targetIp, 161));
            IPEndPoint? remote = null;
            byte[] response = udp.Receive(ref remote);
            return ExtractFirstOctetString(response);
        }
        catch
        {
            return null;
        }
    }

    private static byte[] BuildSnmpV2GetRequest(string community, string oid)
    {
        byte[] commBytes = Encoding.ASCII.GetBytes(community);
        byte[] oidBytes = EncodeOid(oid);
        byte[] nullVal = [0x05, 0x00];
        byte[] varBind = WrapTlv(0x30, [.. oidBytes, .. nullVal]);
        byte[] varBindList = WrapTlv(0x30, varBind);
        byte[] reqId = [0x02, 0x01, 0x01];
        byte[] errStatus = [0x02, 0x01, 0x00];
        byte[] errIndex = [0x02, 0x01, 0x00];
        byte[] pdu = WrapTlv(0xA0, [.. reqId, .. errStatus, .. errIndex, .. varBindList]);
        byte[] version = [0x02, 0x01, 0x01];
        byte[] commTlv = WrapTlv(0x04, commBytes);
        return WrapTlv(0x30, [.. version, .. commTlv, .. pdu]);
    }

    private static byte[] EncodeOid(string oid)
    {
        int[] parts = oid.Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, out int n) ? n : 0)
            .ToArray();

        if (parts.Length < 2)
        {
            return [0x06, 0x01, 0x00];
        }

        List<byte> body = [(byte)(parts[0] * 40 + parts[1])];
        for (int i = 2; i < parts.Length; i++)
        {
            int val = parts[i];
            if (val < 128)
            {
                body.Add((byte)val);
            }
            else
            {
                Stack<byte> stack = new();
                stack.Push((byte)(val & 0x7F));
                val >>= 7;
                while (val > 0)
                {
                    stack.Push((byte)((val & 0x7F) | 0x80));
                    val >>= 7;
                }
                while (stack.Count > 0)
                {
                    body.Add(stack.Pop());
                }
            }
        }

        return WrapTlv(0x06, [.. body]);
    }

    private static byte[] WrapTlv(byte tag, byte[] content)
    {
        if (content.Length < 128)
        {
            return [tag, (byte)content.Length, .. content];
        }

        List<byte> lenBytes = [];
        int len = content.Length;
        while (len > 0)
        {
            lenBytes.Insert(0, (byte)(len & 0xFF));
            len >>= 8;
        }
        return [tag, (byte)(0x80 | lenBytes.Count), .. lenBytes, .. content];
    }

    private static string? ExtractFirstOctetString(byte[] data)
    {
        for (int i = 0; i < data.Length - 2; i++)
        {
            if (data[i] == 0x04)
            {
                int len = data[i + 1];
                int start = i + 2;
                if (len > 0 && len < 200 && start + len <= data.Length)
                {
                    string candidate = Encoding.UTF8.GetString(data, start, len).Trim();
                    if (candidate.Length > 0 && candidate.All(c => !char.IsControl(c)))
                    {
                        return candidate;
                    }
                }
            }
        }
        return null;
    }
}