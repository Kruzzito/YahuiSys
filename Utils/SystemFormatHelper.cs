using System.Net.NetworkInformation;

namespace YahuiSys.Utils;

public static class SystemFormatHelper
{
    private static readonly string[] VirtualAdapterKeywords =
    [
        "virtual", "vmware", "hyper-v", "vethernet", "vbox", "virtualbox",
        "docker", "wsl", "loopback", "pseudo", "wi-fi direct", "microsoft wi-fi direct",
        "bluetooth", "vpn", "tap-", "tun"
    ];

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "0 B";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unitIndex = 0;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{(long)value:N0} {units[unitIndex]}"
            : $"{value:0.##} {units[unitIndex]}";
    }

    public static string FormatMac(PhysicalAddress? address)
    {
        byte[]? bytes = address?.GetAddressBytes();
        if (bytes == null || bytes.Length < 6)
        {
            return "No disponible";
        }
        return string.Join(":", bytes.Take(6).Select(b => b.ToString("X2")));
    }

    public static string FormatHexMac(string? raw)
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

    public static bool IsValidMac(string? mac) =>
        !string.IsNullOrWhiteSpace(mac) &&
        mac != "00:00:00:00:00:00" &&
        !mac.Equals("No disponible", StringComparison.OrdinalIgnoreCase);

    public static bool IsVirtualAdapter(string? name, string? description)
    {
        string text = $"{name} {description}".ToLowerInvariant();
        return VirtualAdapterKeywords.Any(k => text.Contains(k));
    }

    public static string CleanValue(string? value, string fallback = "No disponible")
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }
}