using System.Windows;
using System.Windows.Controls;
using YahuiSys.Models;
using YahuiSys.Services;

namespace YahuiSys.UI.Tabs;

public partial class ProcesosTab : UserControl
{
    private readonly ProcessAuditService _processService = new();
    private List<RunningProcessInfo> _allProcesses = [];
    private ProcessAuditSnapshot? _cachedSnapshot;

    public bool HasCollectedData => _cachedSnapshot is not null;

    public ProcesosTab()
    {
        InitializeComponent();
    }

    private void ProcesosTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (!HasCollectedData)
        {
            StatusTextBlock.Text = "Pulsa el botón Actualizar para listar los procesos en ejecución.";
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow main)
            await main.RunWithArcadeOverlayAsync("Listando procesos en ejecución...", LoadProcessesAsync);
        else
            await LoadProcessesAsync();
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    public ProcessAuditSnapshot? GetCollectedSnapshot() => _cachedSnapshot;

    public Task RefreshAsync() => LoadProcessesAsync();

    private async Task LoadProcessesAsync()
    {
        RefreshButton.IsEnabled = false;
        StatusTextBlock.Text = "Recolectando procesos en ejecución...";

        try
        {
            ProcessAuditSnapshot snapshot = await _processService.GetProcessesAsync();
            _cachedSnapshot = snapshot;
            _allProcesses = snapshot.Processes;

            TotalProcessesText.Text = snapshot.TotalProcesses.ToString("N0");
            TotalMemoryText.Text = snapshot.TotalMemoryFormatted;

            ApplyFilter();

            StatusTextBlock.Text = $"Actualizado: {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al consultar procesos: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private void ApplyFilter()
    {
        if (ProcessesGrid == null || FilteredCountText == null || !HasCollectedData)
        {
            return;
        }

        string query = SearchTextBox?.Text?.Trim() ?? string.Empty;

        IEnumerable<RunningProcessInfo> filtered = _allProcesses;

        if (!string.IsNullOrWhiteSpace(query))
        {
            filtered = filtered.Where(p =>
                p.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.ProcessId.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.WindowTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.ExecutablePath.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        List<RunningProcessInfo> list = filtered
            .Select((p, idx) => new RunningProcessInfo
            {
                Index = idx + 1,
                ProcessId = p.ProcessId,
                ProcessName = p.ProcessName,
                MemoryMb = p.MemoryMb,
                MemoryFormatted = p.MemoryFormatted,
                ThreadsCount = p.ThreadsCount,
                StartTimeFormatted = p.StartTimeFormatted,
                ExecutablePath = p.ExecutablePath,
                WindowTitle = p.WindowTitle
            })
            .ToList();

        ProcessesGrid.ItemsSource = list;
        FilteredCountText.Text = $"{list.Count:N0} de {_allProcesses.Count:N0} procesos";
    }
}