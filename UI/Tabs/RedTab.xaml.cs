using System.Windows;
using System.Windows.Controls;
using YahuiSys.Models;
using YahuiSys.Services;

namespace YahuiSys.UI.Tabs;

public partial class RedTab : UserControl
{
    private readonly NetworkAuditService _networkService = new();
    private MacEndpointsSummary? _currentNetwork;
    private NodeTopologyInfo _currentTopology = new();
    private List<ScannedHostInfo> _scannedHosts = [];
    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _nodeCts;

    public bool HasCollectedData => _currentNetwork is not null || _scannedHosts.Count > 0;

    public RedTab()
    {
        InitializeComponent();
    }

    private void RedTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (!HasCollectedData)
        {
            StatusTextBlock.Text = "Pulsa Actualizar, Consultar Nodo o Escanear Red según lo que necesites.";
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow main)
            await main.RunWithArcadeOverlayAsync("Consultando MACs y red activa...", LoadNetworkInfoAsync);
        else
            await LoadNetworkInfoAsync();
    }

    private async void QueryNodeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentNetwork is null)
        {
            await LoadNetworkInfoAsync();
        }

        _nodeCts?.Cancel();
        _nodeCts = new CancellationTokenSource();

        QueryNodeButton.IsEnabled = false;
        IProgress<string> progress = new Progress<string>(msg => NodeNoteText.Text = msg);

        try
        {
            NodeTopologyInfo topo = await _networkService.DiscoverNodeTopologyAsync(
                _currentNetwork ?? new MacEndpointsSummary(),
                progress,
                _nodeCts.Token,
                listenSeconds: 60);

            _currentTopology = topo;
            SwitchValueText.Text = topo.SwitchName;
            PortValueText.Text = topo.PortName;
            MdfIdfValueText.Text = topo.MdfOrIdf;
            VlanValueText.Text = topo.VlanId;
            NodeNoteText.Text = topo.StatusNote;
        }
        catch (OperationCanceledException)
        {
            NodeNoteText.Text = "Consulta de nodo cancelada.";
        }
        catch (Exception ex)
        {
            NodeNoteText.Text = $"Error al consultar el nodo: {ex.Message}";
        }
        finally
        {
            QueryNodeButton.IsEnabled = true;
            _nodeCts?.Dispose();
            _nodeCts = null;
        }
    }

    private async void ScanNetworkButton_Click(object sender, RoutedEventArgs e)
    {
        string ipText = ScanIpTextBox.Text.Trim();
        string maskText = ScanMaskTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(ipText) || string.IsNullOrWhiteSpace(maskText))
        {
            MessageBox.Show(
                Window.GetWindow(this),
                "Indica una IP local y una máscara de subred válidas (o pulsa Actualizar arriba para detectarlas).",
                "Datos incompletos",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();

        ScanNetworkButton.IsEnabled = false;
        CancelScanButton.IsEnabled = true;
        ScanProgressText.Text = "Iniciando escaneo...";

        IProgress<(int Percent, string Status)> progress = new Progress<(int Percent, string Status)>(report =>
        {
            ScanProgressText.Text = $"{report.Percent}% — {report.Status}";
        });

        try
        {
            _scannedHosts = await _networkService.ScanSubnetAsync(ipText, maskText, progress, _scanCts.Token);
            ApplyHostFilter();
            int aliveCount = _scannedHosts.Count(h => h.IsAlive);
            ScanProgressText.Text = $"Completado: {aliveCount} activos de {_scannedHosts.Count} IPs escaneadas";
        }
        catch (OperationCanceledException)
        {
            ScanProgressText.Text = "Escaneo cancelado por el usuario.";
        }
        catch (Exception ex)
        {
            ScanProgressText.Text = $"Error en el escaneo: {ex.Message}";
        }
        finally
        {
            ScanNetworkButton.IsEnabled = true;
            CancelScanButton.IsEnabled = false;
            _scanCts?.Dispose();
            _scanCts = null;
        }
    }

    private void CancelScanButton_Click(object sender, RoutedEventArgs e)
    {
        _scanCts?.Cancel();
    }

    private void OnlyAliveCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        ApplyHostFilter();
    }

    public NetworkAuditSnapshot? GetCollectedSnapshot()
    {
        if (!HasCollectedData)
        {
            return null;
        }

        return new NetworkAuditSnapshot
        {
            Endpoints = _currentNetwork ?? new MacEndpointsSummary(),
            Topology = _currentTopology,
            ScannedHosts = _scannedHosts
        };
    }

    public Task RefreshAsync() => LoadNetworkInfoAsync();

    private async Task LoadNetworkInfoAsync()
    {
        RefreshButton.IsEnabled = false;
        StatusTextBlock.Text = "Consultando MACs y red activa...";

        try
        {
            _currentNetwork = await _networkService.GetMacAndActiveNetworkAsync();

            EthernetMacText.Text = _currentNetwork.EthernetMac;
            EthernetStateText.Text = _currentNetwork.EthernetState;

            WifiMacText.Text = _currentNetwork.WifiMac;
            WifiStateText.Text = _currentNetwork.WifiState;

            ActiveNetworkText.Text = _currentNetwork.ActiveIp == "Sin IPv4"
                ? _currentNetwork.ConnectionMode
                : $"{_currentNetwork.ConnectionMode} · {_currentNetwork.ActiveIp}";
            GatewayDetailText.Text = $"Máscara: {_currentNetwork.SubnetMask} | Gateway: {_currentNetwork.GatewayIp}";

            if (_currentNetwork.ActiveIp != "Sin IPv4")
            {
                ScanIpTextBox.Text = _currentNetwork.ActiveIp;
                ScanMaskTextBox.Text = _currentNetwork.SubnetMask;
            }

            NodeNoteText.Text = "Pulsa 'Consultar Nodo' para verificar Switch, Puerto, MDF/IDF y VLAN disponibles.";
            StatusTextBlock.Text = $"Actualizado: {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al consultar red: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private void ApplyHostFilter()
    {
        if (ScannedHostsGrid == null)
        {
            return;
        }

        bool onlyAlive = OnlyAliveCheckBox.IsChecked == true;
        IEnumerable<ScannedHostInfo> source = onlyAlive
            ? _scannedHosts.Where(h => h.IsAlive)
            : _scannedHosts;

        List<ScannedHostInfo> filtered = source
            .Select((h, idx) => new ScannedHostInfo
            {
                Index = idx + 1,
                IpAddress = h.IpAddress,
                IpNumeric = h.IpNumeric,
                IsAlive = h.IsAlive,
                StatusLabel = h.StatusLabel,
                HostName = h.HostName,
                MacAddress = h.MacAddress,
                VendorHint = h.VendorHint,
                ResponseTimeMs = h.ResponseTimeMs,
                TopologySummary = h.TopologySummary
            })
            .ToList();

        ScannedHostsGrid.ItemsSource = filtered;
        ScanProgressText.Text = $"Mostrando {filtered.Count} de {_scannedHosts.Count} IPs";
    }
}