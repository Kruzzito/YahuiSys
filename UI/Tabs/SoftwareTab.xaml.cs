using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using YahuiSys.Models;
using YahuiSys.Services;

namespace YahuiSys.UI.Tabs;

public partial class SoftwareTab : UserControl
{
    private readonly SoftwareAuditService _softwareService = new();
    private readonly ObservableCollection<UninstalledSoftwareTraceInfo> _uninstalledObservable = [];
    private List<InstalledSoftwareInfo> _allInstalled = [];
    private List<UninstalledSoftwareTraceInfo> _allUninstalled = [];
    private bool _hasCollectedData;

    public bool HasCollectedData => _hasCollectedData;

    public SoftwareTab()
    {
        InitializeComponent();
        UninstalledTracesGrid.ItemsSource = _uninstalledObservable;
    }

    private void SoftwareTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_hasCollectedData)
        {
            StatusTextBlock.Text = "Pulsa el botón Actualizar para auditar software instalado y rastros.";
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow main)
            await main.RunWithArcadeOverlayAsync("Auditando software instalado y rastros...", LoadSoftwareAsync);
        else
            await LoadSoftwareAsync();
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplySearchFilter();
    }

    private async void UninstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not InstalledSoftwareInfo program)
        {
            return;
        }

        MessageBoxResult confirm = MessageBox.Show(
            $"¿Deseas desinstalar '{program.Name}' (Versión: {program.Version})?",
            "Confirmar desinstalación",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        btn.IsEnabled = false;
        StatusTextBlock.Text = $"Desinstalando '{program.Name}'...";

        try
        {
            var (success, message) = await _softwareService.UninstallProgramAsync(program);
            StatusTextBlock.Text = message;

            if (success)
            {
                await LoadSoftwareAsync();
            }
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al desinstalar: {ex.Message}";
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    private async void RemoveTracesButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not UninstalledSoftwareTraceInfo trace)
        {
            return;
        }

        MessageBoxResult confirm = MessageBox.Show(
            $"¿Deseas eliminar los rastros residuales seguros de '{trace.Name}'?\n\nSolo se eliminarán carpetas residuales y claves asociadas fuera de rutas críticas del sistema.",
            "Confirmar eliminación de rastros",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        btn.IsEnabled = false;
        StatusTextBlock.Text = $"Eliminando rastros de '{trace.Name}'...";

        try
        {
            var (_, message) = await _softwareService.RemoveSoftwareTracesAsync(trace);

            _allUninstalled.RemoveAll(t =>
                string.Equals(t.Name, trace.Name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.RegistryKeyPath, trace.RegistryKeyPath, StringComparison.OrdinalIgnoreCase));

            ApplySearchFilter();

            StatusTextBlock.Text = message;
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al eliminar rastros: {ex.Message}";
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    public SoftwareAuditResult? GetCollectedSnapshot()
    {
        if (!_hasCollectedData)
        {
            return null;
        }

        return new SoftwareAuditResult
        {
            InstalledPrograms = _allInstalled,
            UninstalledPrograms = _allUninstalled
        };
    }

    public Task RefreshAsync() => LoadSoftwareAsync();

    private void ApplySearchFilter()
    {
        if (InstalledSoftwareGrid == null || UninstalledTracesGrid == null || !_hasCollectedData)
        {
            return;
        }

        string query = SearchTextBox?.Text?.Trim() ?? string.Empty;
        bool hasQuery = !string.IsNullOrWhiteSpace(query);

        IEnumerable<InstalledSoftwareInfo> filteredInstalled = _allInstalled;
        if (hasQuery)
        {
            filteredInstalled = filteredInstalled.Where(p =>
                p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.Version.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.Publisher.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.LicenseOrSerial.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        List<InstalledSoftwareInfo> installedView = filteredInstalled
            .Select((item, idx) => new InstalledSoftwareInfo
            {
                No = idx + 1,
                Name = item.Name,
                Version = item.Version,
                InstallDateFormatted = item.InstallDateFormatted,
                LastUpdateDateFormatted = item.LastUpdateDateFormatted,
                LicenseOrSerial = item.LicenseOrSerial,
                Publisher = item.Publisher,
                InstallLocation = item.InstallLocation,
                UninstallString = item.UninstallString
            })
            .ToList();

        InstalledSoftwareGrid.ItemsSource = installedView;

        IEnumerable<UninstalledSoftwareTraceInfo> filteredUninstalled = _allUninstalled;
        if (hasQuery)
        {
            filteredUninstalled = filteredUninstalled.Where(t =>
                t.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.LastKnownVersion.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.Publisher.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.TracesSummary.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        List<UninstalledSoftwareTraceInfo> uninstalledView = filteredUninstalled
            .Select((item, idx) => new UninstalledSoftwareTraceInfo
            {
                No = idx + 1,
                Name = item.Name,
                Publisher = item.Publisher,
                LastKnownVersion = item.LastKnownVersion,
                DetectedDateFormatted = item.DetectedDateFormatted,
                RegistryKeyPath = item.RegistryKeyPath,
                CandidatePaths = item.CandidatePaths,
                TracesSummary = item.TracesSummary
            })
            .ToList();

        _uninstalledObservable.Clear();
        foreach (UninstalledSoftwareTraceInfo item in uninstalledView)
        {
            _uninstalledObservable.Add(item);
        }

        if (hasQuery)
        {
            InstalledHeaderText.Text = $"Programas Instalados Actualmente ({installedView.Count} de {_allInstalled.Count})";
            UninstalledHeaderText.Text = $"Programas que Estuvieron Instalados ({uninstalledView.Count} de {_allUninstalled.Count})";
            FilterSummaryTextBlock.Text = $"Coincidencias: {installedView.Count + uninstalledView.Count}";
        }
        else
        {
            InstalledHeaderText.Text = $"Programas Instalados Actualmente ({_allInstalled.Count})";
            UninstalledHeaderText.Text = $"Programas que Estuvieron Instalados ({_allUninstalled.Count})";
            FilterSummaryTextBlock.Text = string.Empty;
        }
    }

    private async Task LoadSoftwareAsync()
    {
        RefreshButton.IsEnabled = false;
        StatusTextBlock.Text = "Consultando programas instalados y rastros...";

        try
        {
            SoftwareAuditResult result = await _softwareService.GetSoftwareAuditAsync();

            _allInstalled = result.InstalledPrograms;
            _allUninstalled = [.. result.UninstalledPrograms];
            _hasCollectedData = true;

            ApplySearchFilter();

            StatusTextBlock.Text = $"Actualizado: {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al consultar software: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }
}