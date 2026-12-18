using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using YahuiSys.Models;
using YahuiSys.Services;

namespace YahuiSys.UI.Tabs;

public partial class SaludTab : UserControl
{
    private readonly HealthAuditService _healthService = new();
    private HealthAuditSummary? _cachedSnapshot;

    public bool HasCollectedData => _cachedSnapshot is not null;

    public SaludTab()
    {
        InitializeComponent();
    }

    private void SaludTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (!HasCollectedData)
        {
            StatusTextBlock.Text = "Pulsa el botón Actualizar para ejecutar el diagnóstico de salud.";
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow main)
            await main.RunWithArcadeOverlayAsync("Ejecutando diagnóstico de salud...", LoadHealthAsync);
        else
            await LoadHealthAsync();
    }

    public HealthAuditSummary? GetCollectedSnapshot() => _cachedSnapshot;

    public Task RefreshAsync() => LoadHealthAsync();

    private async Task LoadHealthAsync()
    {
        RefreshButton.IsEnabled = false;
        StatusTextBlock.Text = "Evaluando estado y mantenimiento preventivo...";

        try
        {
            HealthAuditSummary summary = await _healthService.GetHealthAuditAsync();
            _cachedSnapshot = summary;

            OverallStatusText.Text = summary.OverallStatus;
            UptimeValueText.Text = summary.UptimeSummary;
            BatteryValueText.Text = summary.BatterySummary;
            PowerPlanValueText.Text = summary.PowerPlanSummary;

            HealthChecksGrid.ItemsSource = summary.Checks;
            HardwareRecommendationsGrid.ItemsSource = summary.HardwareRecommendations;

            StatusTextBlock.Text = $"Actualizado: {DateTime.Now:HH:mm:ss} ({summary.HealthyCount} OK, {summary.WarningCount} atención, {summary.CriticalCount} críticos)";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al diagnosticar: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private async void CleanTempButton_Click(object sender, RoutedEventArgs e)
    {
        MessageBoxResult confirm = MessageBox.Show(
            Window.GetWindow(this),
            "Se eliminarán archivos temporales desbloqueados de la carpeta %TEMP% del usuario actual.\n¿Deseas continuar?",
            "Limpiar temporales",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        int deletedCount = 0;
        long freedBytes = 0;

        await Task.Run(() =>
        {
            string tempPath = Path.GetTempPath();
            if (!Directory.Exists(tempPath))
            {
                return;
            }

            System.IO.EnumerationOptions options = new()
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true
            };

            foreach (string file in Directory.EnumerateFiles(tempPath, "*", options))
            {
                try
                {
                    FileInfo info = new(file);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                    long len = info.Length;
                    info.IsReadOnly = false;
                    File.Delete(file);
                    deletedCount++;
                    freedBytes += len;
                }
                catch
                {
                    // Omitir archivos en uso o sin permisos
                }
            }
        });

        double freedMb = freedBytes / (1024.0 * 1024.0);
        MessageBox.Show(
            Window.GetWindow(this),
            $"Limpieza completada.\nArchivos eliminados: {deletedCount}\nEspacio liberado: {freedMb:0.0} MB",
            "Limpieza de temporales",
            MessageBoxButton.OK,
            MessageBoxImage.Information);

        if (HasCollectedData)
        {
            await LoadHealthAsync();
        }
    }

    private void FlushDnsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ProcessStartInfo psi = new("ipconfig", "/flushdns")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using Process? proc = Process.Start(psi);
            proc?.WaitForExit(5000);

            MessageBox.Show(
                Window.GetWindow(this),
                "Se ejecutó el vaciado de caché DNS (ipconfig /flushdns).",
                "Caché DNS",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                $"No se pudo vaciar la caché DNS: {ex.Message}",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OpenDiskCleanupButton_Click(object sender, RoutedEventArgs e)
        => LaunchSystemTool("cleanmgr.exe", "Liberador de espacio");

    private void OpenTaskManagerButton_Click(object sender, RoutedEventArgs e)
        => LaunchSystemTool("taskmgr.exe", "Administrador de tareas");

    private void OpenEventViewerButton_Click(object sender, RoutedEventArgs e)
        => LaunchSystemTool("eventvwr.msc", "Visor de eventos", useShellExecute: true);

    private void OpenPowerOptionsButton_Click(object sender, RoutedEventArgs e)
        => LaunchSystemTool("powercfg.cpl", "Opciones de energía", useShellExecute: true);

    private void OpenDeviceManagerButton_Click(object sender, RoutedEventArgs e)
        => LaunchSystemTool("devmgmt.msc", "Administrador de dispositivos", useShellExecute: true);

    private void LaunchSystemTool(string fileName, string title, bool useShellExecute = false)
    {
        try
        {
            ProcessStartInfo psi = new(fileName)
            {
                UseShellExecute = useShellExecute
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                $"No se pudo abrir {title}: {ex.Message}",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}