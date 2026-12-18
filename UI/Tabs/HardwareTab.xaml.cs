using System.Windows;
using System.Windows.Controls;
using YahuiSys.Models;
using YahuiSys.Services;

namespace YahuiSys.UI.Tabs;

public partial class HardwareTab : UserControl
{
    private readonly HardwareAuditService _hardwareService = new();
    private List<ConnectedDeviceInfo> _allDevices = [];
    private HardwareAuditSummary? _cachedSnapshot;

    public bool HasCollectedData => _cachedSnapshot is not null;

    public HardwareTab()
    {
        InitializeComponent();
    }

    private void HardwareTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (!HasCollectedData)
        {
            StatusTextBlock.Text = "Pulsa el botón Actualizar para detectar hardware y dispositivos conectados.";
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow main)
            await main.RunWithArcadeOverlayAsync("Detectando hardware y dispositivos conectados...", LoadHardwareAsync);
        else
            await LoadHardwareAsync();
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        ApplyDeviceFilter();
    }

    public HardwareAuditSummary? GetCollectedSnapshot() => _cachedSnapshot;

    public Task RefreshAsync() => LoadHardwareAsync();

    private async Task LoadHardwareAsync()
    {
        RefreshButton.IsEnabled = false;
        StatusTextBlock.Text = "Recolectando información de hardware y dispositivos conectados...";

        try
        {
            HardwareAuditSummary summary = await _hardwareService.GetHardwareAuditAsync();
            _cachedSnapshot = summary;

            CpuSummaryText.Text = summary.CpuSummary;
            MotherboardSummaryText.Text = summary.MotherboardSummary;
            GpuSummaryText.Text = summary.GpuSummary;
            HardwareComponentsGrid.ItemsSource = summary.HardwareComponents;

            _allDevices = summary.ConnectedDevices;
            ApplyDeviceFilter();

            StatusTextBlock.Text = $"Actualizado: {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al consultar hardware: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private void ApplyDeviceFilter()
    {
        if (ConnectedDevicesGrid == null || DevicesCountText == null || !HasCollectedData)
        {
            return;
        }

        string searchText = DeviceSearchTextBox?.Text?.Trim().ToLowerInvariant() ?? string.Empty;
        string selectedType = (ConnectionFilterComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Todos";

        IEnumerable<ConnectedDeviceInfo> filtered = _allDevices;

        if (!string.Equals(selectedType, "Todos", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(d => string.Equals(d.ConnectionType, selectedType, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            filtered = filtered.Where(d =>
                d.DeviceName.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                d.DeviceClass.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                d.Manufacturer.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                d.DeviceId.Contains(searchText, StringComparison.OrdinalIgnoreCase));
        }

        List<ConnectedDeviceInfo> list = filtered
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

        ConnectedDevicesGrid.ItemsSource = list;
        DevicesCountText.Text = $"{list.Count} de {_allDevices.Count} dispositivos";
    }
}