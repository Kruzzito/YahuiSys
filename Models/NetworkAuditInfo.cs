namespace YahuiSys.Models;

public sealed class MacEndpointsSummary
{
    public string EthernetMac { get; init; } = "No disponible";
    public string EthernetState { get; init; } = "No detectado";
    public string WifiMac { get; init; } = "No disponible";
    public string WifiState { get; init; } = "No detectado";
    public string ActiveIp { get; init; } = "Sin IPv4";
    public string SubnetMask { get; init; } = "255.255.255.0";
    public string GatewayIp { get; init; } = "No disponible";
    public string ConnectionMode { get; init; } = "Sin red activa";
}

public sealed class NodeTopologyInfo
{
    public string SwitchName { get; init; } = "No reportado por el nodo";
    public string PortName { get; init; } = "No reportado por el nodo";
    public string VlanId { get; init; } = "No reportada por el nodo";
    public string MdfOrIdf { get; init; } = "No determinado";
    public string StatusNote { get; init; } = "Pulsa 'Consultar Nodo' para verificar Switch, Puerto, MDF/IDF y VLAN disponibles.";
}

public sealed class ScannedHostInfo
{
    public int Index { get; init; }
    public string IpAddress { get; init; } = string.Empty;
    public uint IpNumeric { get; init; }
    public bool IsAlive { get; init; }
    public string StatusLabel { get; init; } = "Sin respuesta";
    public string HostName { get; init; } = "—";
    public string MacAddress { get; init; } = "—";
    public string VendorHint { get; init; } = "—";
    public string ResponseTimeMs { get; init; } = "—";
    public string TopologySummary { get; init; } = "—";
}