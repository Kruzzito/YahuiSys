using System.Windows;
using System.Windows.Controls;
using YahuiSys.Models;
using YahuiSys.Services;

namespace YahuiSys.UI.Tabs;

public partial class MiPcTab : UserControl
{
    private readonly GeneralSystemInfoService _generalService = new();
    private readonly MiPcDetailsService _detailsService = new();
    private List<TrackedFolderInfo> _currentUserFolders = [];
    private SystemFolderSummary _currentWindowsFolder = new()
    {
        FolderPath = @"C:\Windows",
        TotalSizeFormatted = "Omitido (escaneo opcional)",
        Notes = "Pulsa 'Calcular y buscar usuarios' para calcular el tamaño real."
    };
    private MiPcAuditSnapshot? _cachedSnapshot;

    public bool HasCollectedData => _cachedSnapshot is not null;

    public MiPcTab()
    {
        InitializeComponent();
    }

    private void MiPcTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (!HasCollectedData)
        {
            StatusTextBlock.Text = "Pulsa Actualizar para cargar Mi PC en segundos (el escaneo de carpetas es opcional).";
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow main)
        {
            await main.RunWithArcadeOverlayAsync("Recolectando información de Mi PC...", LoadAllDataAsync);
        }
        else
        {
            await LoadAllDataAsync();
        }
    }

    private async void ScanFoldersButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow main)
        {
            await main.RunWithArcadeOverlayAsync("Calculando C:\\Windows y buscando usuarios...", RunFolderScanAsync);
        }
        else
        {
            await RunFolderScanAsync();
        }
    }

    private async Task RunFolderScanAsync()
    {
        ScanFoldersButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        FoldersExpander.IsExpanded = true;
        WindowsFolderSizeText.Text = "Calculando...";
        WindowsFolderNotesText.Text = "Recorriendo C:\\Windows y C:\\Users, esto puede tardar unos segundos...";
        StatusTextBlock.Text = "Ejecutando escaneo profundo de carpetas...";

        try
        {
            var (windowsFolder, userFolders) = await _detailsService.GetSystemAndUserFoldersAsync();

            _currentWindowsFolder = windowsFolder;
            _currentUserFolders = userFolders;

            WindowsFolderPathText.Text = $"Carpeta del Sistema ({windowsFolder.FolderPath})";
            WindowsFolderSizeText.Text = windowsFolder.TotalSizeFormatted;
            WindowsFolderNotesText.Text = windowsFolder.Notes;

            UserFoldersItemsControl.ItemsSource = null;
            UserFoldersItemsControl.ItemsSource = _currentUserFolders;

            if (_cachedSnapshot is not null)
            {
                _cachedSnapshot = new MiPcAuditSnapshot
                {
                    IncludeMiPc = true,
                    General = _cachedSnapshot.General,
                    Ram = _cachedSnapshot.Ram,
                    StorageDevices = _cachedSnapshot.StorageDevices,
                    WindowsFolder = _currentWindowsFolder,
                    UserFolders = _currentUserFolders
                };
            }

            StatusTextBlock.Text = $"Escaneo profundo completado: {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            WindowsFolderSizeText.Text = "Error";
            WindowsFolderNotesText.Text = ex.Message;
            StatusTextBlock.Text = $"Error en escaneo profundo: {ex.Message}";
        }
        finally
        {
            ScanFoldersButton.IsEnabled = true;
            RefreshButton.IsEnabled = true;
        }
    }

    private async void CleanUserFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not TrackedFolderInfo targetFolder)
        {
            return;
        }

        MessageBoxResult confirm = MessageBox.Show(
            $"¿Deseas limpiar archivos temporales, caché y archivos de internet seguros del perfil:\n{targetFolder.FolderPath}?\n\nNo se eliminarán Documentos, Descargas, Escritorio ni archivos personales.",
            "Confirmar limpieza segura",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        btn.IsEnabled = false;
        StatusTextBlock.Text = $"Limpiando temporales y caché de {targetFolder.Title}...";

        try
        {
            TrackedFolderInfo updatedFolder = await _detailsService.CleanSafeUserTempAndCacheAsync(targetFolder);

            int idx = _currentUserFolders.FindIndex(f =>
                string.Equals(f.FolderPath, targetFolder.FolderPath, StringComparison.OrdinalIgnoreCase));

            if (idx >= 0)
            {
                _currentUserFolders[idx] = updatedFolder;
                UserFoldersItemsControl.ItemsSource = null;
                UserFoldersItemsControl.ItemsSource = _currentUserFolders;
            }

            StatusTextBlock.Text = $"Limpieza completada ({updatedFolder.Title}) · {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al limpiar carpeta de usuario: {ex.Message}";
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    public Task RefreshAsync() => LoadAllDataAsync();

    private async Task LoadAllDataAsync()
    {
        RefreshButton.IsEnabled = false;
        StatusTextBlock.Text = "Recolectando información rápida del equipo...";

        try
        {
            Task<GeneralSystemInfo> generalTask = _generalService.GetSystemInfoAsync();
            Task<RamInfoSummary> ramTask = _detailsService.GetRamInfoAsync();
            Task<List<StorageDeviceInfo>> storageTask = _detailsService.GetStorageDevicesAsync();

            await Task.WhenAll(generalTask, ramTask, storageTask);

            GeneralSystemInfo general = generalTask.Result;
            RamInfoSummary ram = ramTask.Result;
            List<StorageDeviceInfo> storage = storageTask.Result;

            MachineNameText.Text = general.MachineName;
            DomainText.Text = general.DomainOrWorkgroup;
            EthernetMacText.Text = general.EthernetMac;
            WifiMacText.Text = general.WifiMac;
            BluetoothMacText.Text = general.BluetoothMac;
            ManufacturerText.Text = general.Manufacturer;
            ModelText.Text = general.Model;
            SerialText.Text = general.BiosSerialNumber;
            OsNameText.Text = general.OsName;
            OsVersionText.Text = general.OsVersion;
            OsArchitectureText.Text = general.OsArchitecture;
            CurrentUserText.Text = general.CurrentUser;
            LastBootText.Text = general.LastBootTime;
            UptimeText.Text = general.Uptime;

            RamTotalTitleText.Text = $"Total RAM: {ram.TotalPhysicalMemory}";
            RamSlotsSummaryText.Text = ram.SlotsSummary;
            RamCombinedBar.Minimum = 0;
            RamCombinedBar.Maximum = ram.TotalMemoryValue;
            RamCombinedBar.Value = Math.Min(ram.TotalMemoryValue, ram.UsedMemoryValue + ram.AvailableMemoryValue);

            RamUsedOverlayBar.Minimum = 0;
            RamUsedOverlayBar.Maximum = ram.TotalMemoryValue;
            RamUsedOverlayBar.Value = Math.Min(ram.TotalMemoryValue, ram.UsedMemoryValue);

            RamUsedLegendText.Text = $"En uso: {ram.UsedPhysicalMemory} ({ram.UsedPercentageLabel})";
            RamAvailLegendText.Text = $"Libre: {ram.AvailablePhysicalMemory} ({ram.AvailablePercentageLabel})";
            RamModulesGrid.ItemsSource = ram.Modules;

            StorageVisualItemsControl.ItemsSource = storage;
            StorageGrid.ItemsSource = storage;

            _cachedSnapshot = new MiPcAuditSnapshot
            {
                IncludeMiPc = true,
                General = general,
                Ram = ram,
                StorageDevices = storage,
                WindowsFolder = _currentWindowsFolder,
                UserFolders = _currentUserFolders
            };

            StatusTextBlock.Text = $"Actualizado: {DateTime.Now:HH:mm:ss} (escaneo de carpetas opcional)";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Error al recolectar información: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    public MiPcAuditSnapshot? GetCollectedSnapshot()
    {
        if (_cachedSnapshot is null)
        {
            return null;
        }

        return new MiPcAuditSnapshot
        {
            IncludeMiPc = true,
            General = _cachedSnapshot.General,
            Ram = _cachedSnapshot.Ram,
            StorageDevices = _cachedSnapshot.StorageDevices,
            WindowsFolder = _currentWindowsFolder,
            UserFolders = _currentUserFolders
        };
    }
}