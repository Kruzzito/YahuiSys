using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using YahuiSys.Models;
using YahuiSys.Services;

namespace YahuiSys;

public partial class MainWindow : Window
{
    private static readonly string[] FunExportMessages =
    [
        "1. Abriendo el módulo del hasware (sí, con 's', no te preocupes)...",
        "2. Descompilando la compilación compilada en modo turbo...",
        "3. Convenciendo a Windows de que diga la verdad sobre su licencia...",
        "4. Contando núcleos de CPU... si ves uno escondido, avisa.",
        "5. Peinando los cables USB y despertando a los procesos dormilones...",
        "6. Preguntándole al Registro qué hizo el verano pasado...",
        "7. ¿Por qué los ingenieros confunden Halloween y Navidad? Porque Oct 31 == Dec 25.",
        "8. A mí en mi máquina sí me compila rápido...",
        "9. Haciendo que el Excel quepa sin que parezca jeroglífico...",
        "10. La flama del Yahui está quemando los bytes duplicados...",
        "11. Buscando el famoso botón 'Cualquier tecla'...",
        "12. Negociando paz mundial con las impresoras en red...",
        "13. Limpiando telarañas en System32 sin tocar nada importante...",
        "14. Traduciendo códigos de error de Windows al español humano...",
        "15. Calibrando el condensador de flujo de la tarjeta madre...",
        "16. Verificando que los ventiladores giren hacia el lado correcto...",
        "17. Preguntándole a la RAM si todavía se acuerda de lo que abrió ayer...",
        "18. Desenredando paquetes IP que tomaron el camino largo...",
        "19. Sobornando a svchost.exe para que suelte tantita memoria...",
        "20. Revisando si el cable de red está conectado o solo fingiendo...",
        "21. Alineando los píxeles del Excel con escuadra y cartabón...",
        "22. Espantando fantasmas del registro de Windows...",
        "23. Confirmando que 1024 bytes siguen valiendo un Kilobyte...",
        "24. Poniéndole corbata a los datos para la junta directiva...",
        "25. Trazando la órbita de fuego sobre las 6 capas del sistema...",
        "26. Revisando cuántos programas se inician solos sin pedir permiso...",
        "27. Buscando dónde quedaron los megas que prometía el disco duro...",
        "28. Puliendo las celdas para que brillen más que el logo...",
        "29. Ya casi terminamos... no reinicies la máquina ahora...",
        "30. Última chispa en camino, preparando entrega del reporte..."
    ];

    private sealed class FlameSpark
    {
        public required Ellipse Shape { get; init; }
        public double AngleRad { get; set; }
        public double Radius { get; set; }
        public double Life { get; set; }
        public double MaxLife { get; set; }
        public double DriftSpeed { get; set; }
    }

    private readonly ExcelExportService _excelExportService = new();
    private readonly List<Ellipse> _trailDots = [];
    private readonly List<FlameSpark> _sparks = [];
    private DispatcherTimer? _funMessageTimer;
    private DispatcherTimer? _flameTimer;
    private int _funMessageIndex;
    private double _orbitAngle;
    private double _radarAngle;
    private int _frameCounter;

    // Degradado de fuego neón: Amarillo -> Naranja -> Magenta -> Cian YahuiSys
    private static readonly Color[] FlameGradient =
    [
        Color.FromRgb(253, 224, 71),
        Color.FromRgb(249, 115, 22),
        Color.FromRgb(236, 72, 153),
        Color.FromRgb(10, 226, 215)
    ];

    public MainWindow()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.MaximizedPrimaryScreenHeight;
        ApplyAppVersionInfo();
    }

    private void ApplyAppVersionInfo()
    {
        Version? version = Assembly.GetExecutingAssembly().GetName().Version;
        string versionText = version is not null
            ? $"{version.Major}.{version.Minor}"
            : "1.0";

        FooterVersionTextBlock.Text = $"YahuiSys - Versión {versionText}";
        AboutVersionTextBlock.Text = $"Versión {versionText}  ·  Mixteco Studio";
        AboutCopyrightTextBlock.Text = $"© {DateTime.Now.Year} Mixteco Studio. Todos los derechos reservados.";
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        SystemCommands.MinimizeWindow(this);
    }

    private void MaximizeRestoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        SystemCommands.CloseWindow(this);
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            RootWindowBorder.Padding = new Thickness(6);
            MaximizeRestoreButton.ToolTip = "Restaurar";
            MaximizeRestoreIcon.Data = Geometry.Parse("M 2,0 L 10,0 L 10,8 M 0,2 L 8,2 L 8,10 L 0,10 Z");
        }
        else
        {
            RootWindowBorder.Padding = new Thickness(0);
            MaximizeRestoreButton.ToolTip = "Maximizar";
            MaximizeRestoreIcon.Data = Geometry.Parse("M 0,0 L 10,0 L 10,10 L 0,10 Z");
        }
    }

    // --- Modal "Acerca de" ---
    private void AboutButton_Click(object sender, RoutedEventArgs e)
    {
        AboutOverlayGrid.Visibility = Visibility.Visible;
    }

    private void CloseAboutButton_Click(object sender, RoutedEventArgs e)
    {
        AboutOverlayGrid.Visibility = Visibility.Collapsed;
    }

    private void AboutOverlayGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        AboutOverlayGrid.Visibility = Visibility.Collapsed;
    }

    private void AboutCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Evita que un clic dentro de la tarjeta cierre el modal.
        e.Handled = true;
    }

    private void AboutHyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"No se pudo abrir el enlace:\n{e.Uri.AbsoluteUri}\n\n{ex.Message}",
                "Error al abrir enlace",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            e.Handled = true;
        }
    }

    // --- Overlay Flama / Cola de Fuego ---
    public async Task RunWithArcadeOverlayAsync(string title, Func<Task> action)
    {
        SetArcadeLockState(true, title);
        StartFlameAnimation();
        StartFunMessageTimer();

        try
        {
            await action();
        }
        finally
        {
            StopFlameAnimation();
            StopFunMessageTimer();
            SetArcadeLockState(false);
        }
    }

    private async void CollectAllButton_Click(object sender, RoutedEventArgs e)
    {
        await RunWithArcadeOverlayAsync("Recopilando información de las 6 pestañas...", async () =>
        {
            await Task.WhenAll(
                MiPcTabControl.RefreshAsync(),
                SoftwareTabControl.RefreshAsync(),
                HardwareTabControl.RefreshAsync(),
                ProcesosTabControl.RefreshAsync(),
                SaludTabControl.RefreshAsync(),
                RedTabControl.RefreshAsync());
        });

        MessageBox.Show(
            this,
            "Se ha recopilado correctamente la información de las 6 pestañas (Mi PC, Software, Hardware, Procesos, Salud y Red).",
            "Recopilación completa",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private async void ExportExcelButton_Click(object sender, RoutedEventArgs e)
    {
        MiPcAuditSnapshot? miPc = MiPcTabControl.GetCollectedSnapshot();
        SoftwareAuditResult? software = SoftwareTabControl.GetCollectedSnapshot();
        HardwareAuditSummary? hardware = HardwareTabControl.GetCollectedSnapshot();
        ProcessAuditSnapshot? procesos = ProcesosTabControl.GetCollectedSnapshot();
        HealthAuditSummary? salud = SaludTabControl.GetCollectedSnapshot();
        NetworkAuditSnapshot? red = RedTabControl.GetCollectedSnapshot();

        bool hasAnyCollected = miPc is not null ||
                               software is not null ||
                               hardware is not null ||
                               procesos is not null ||
                               salud is not null ||
                               red is not null;

        if (!hasAnyCollected)
        {
            MessageBox.Show(
                this,
                "Aún no has recopilado información en ninguna pestaña.\n\nPulsa el botón de Recopilar Todo (izquierda) o actualiza las pestañas que desees auditar y después vuelve a exportar.",
                "Sin información recopilada",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Exportar auditoría a Excel",
            Filter = "Archivo de Excel (*.xlsx)|*.xlsx",
            DefaultExt = ".xlsx",
            FileName = $"YahuiSys_Auditoria_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx",
            AddExtension = true
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        MiPcAuditSnapshot exportSnapshot = miPc ?? new MiPcAuditSnapshot { IncludeMiPc = false };
        exportSnapshot.Software = software;
        exportSnapshot.Hardware = hardware;
        exportSnapshot.Procesos = procesos;
        exportSnapshot.Salud = salud;
        exportSnapshot.Red = red;

        try
        {
            await RunWithArcadeOverlayAsync("Generando reporte de auditoría...", async () =>
            {
                await Task.WhenAll(
                    _excelExportService.ExportAuditToExcelAsync(exportSnapshot, dialog.FileName),
                    Task.Delay(1400));
            });

            List<string> exportedSheets = [];
            if (exportSnapshot.IncludeMiPc) exportedSheets.Add("Mi PC");
            if (exportSnapshot.Software is not null) exportedSheets.Add("Software");
            if (exportSnapshot.Hardware is not null) exportedSheets.Add("Hardware");
            if (exportSnapshot.Procesos is not null) exportedSheets.Add("Procesos");
            if (exportSnapshot.Salud is not null) exportedSheets.Add("Salud");
            if (exportSnapshot.Red is not null) exportedSheets.Add("Red");

            MessageBox.Show(
                this,
                $"Archivo exportado correctamente en:\n{dialog.FileName}\n\nHojas incluidas ({exportedSheets.Count}): {string.Join(", ", exportedSheets)}",
                "Exportación a Excel",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"No se pudo exportar a Excel: {ex.Message}",
                "Error al exportar",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void StartFlameAnimation()
    {
        StopFlameAnimation();
        FlameOrbitCanvas.Children.Clear();
        _trailDots.Clear();
        _sparks.Clear();
        _orbitAngle = 0;
        _radarAngle = 0;
        _frameCounter = 0;

        var baseRing = new Ellipse
        {
            Width = 104,
            Height = 104,
            Stroke = new SolidColorBrush(Color.FromArgb(45, 10, 226, 215)),
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(baseRing, 16);
        Canvas.SetTop(baseRing, 16);
        FlameOrbitCanvas.Children.Add(baseRing);

        const int trailCount = 26;
        for (int i = 0; i < trailCount; i++)
        {
            double t = i / (double)(trailCount - 1);
            double size = 14.0 * (1.0 - (t * 0.72));
            Color c = SampleFlameColor(t);

            var dot = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(c),
                Opacity = Math.Max(0.08, 1.0 - (t * 0.92))
            };

            if (i < 4)
            {
                dot.Effect = new DropShadowEffect
                {
                    Color = c,
                    BlurRadius = 10,
                    ShadowDepth = 0,
                    Opacity = 0.85
                };
            }

            FlameOrbitCanvas.Children.Add(dot);
            _trailDots.Add(dot);
        }

        UpdateFlamePositions();

        _flameTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _flameTimer.Tick += FlameTimer_Tick;
        _flameTimer.Start();
    }

    private void StopFlameAnimation()
    {
        if (_flameTimer != null)
        {
            _flameTimer.Stop();
            _flameTimer.Tick -= FlameTimer_Tick;
            _flameTimer = null;
        }
    }

    private void FlameTimer_Tick(object? sender, EventArgs e)
    {
        _orbitAngle += 0.085;
        _radarAngle -= 1.2;
        InnerRadarRotate.Angle = _radarAngle;

        UpdateFlamePositions();

        _frameCounter++;
        if (_frameCounter % 3 == 0 && _sparks.Count < 14)
        {
            double sparkAngle = _orbitAngle - (Random.Shared.NextDouble() * 0.35);
            double sparkSize = 2.0 + (Random.Shared.NextDouble() * 2.5);
            Color sparkColor = FlameGradient[Random.Shared.Next(FlameGradient.Length)];

            var sparkEllipse = new Ellipse
            {
                Width = sparkSize,
                Height = sparkSize,
                Fill = new SolidColorBrush(sparkColor),
                Opacity = 0.9
            };
            FlameOrbitCanvas.Children.Add(sparkEllipse);

            _sparks.Add(new FlameSpark
            {
                Shape = sparkEllipse,
                AngleRad = sparkAngle,
                Radius = 52 + (Random.Shared.NextDouble() * 4 - 2),
                Life = 0,
                MaxLife = 22 + Random.Shared.Next(14),
                DriftSpeed = 0.45 + (Random.Shared.NextDouble() * 0.5)
            });
        }

        const double center = 68.0;
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            FlameSpark s = _sparks[i];
            s.Life++;
            s.Radius += s.DriftSpeed;
            s.AngleRad -= 0.015;

            if (s.Life >= s.MaxLife)
            {
                FlameOrbitCanvas.Children.Remove(s.Shape);
                _sparks.RemoveAt(i);
                continue;
            }

            double x = center + Math.Cos(s.AngleRad) * s.Radius - (s.Shape.Width / 2.0);
            double y = center + Math.Sin(s.AngleRad) * s.Radius - (s.Shape.Height / 2.0);
            Canvas.SetLeft(s.Shape, x);
            Canvas.SetTop(s.Shape, y);
            s.Shape.Opacity = Math.Max(0, 1.0 - (s.Life / s.MaxLife));
        }
    }

    private void UpdateFlamePositions()
    {
        const double center = 68.0;
        const double orbitRadius = 52.0;

        for (int i = 0; i < _trailDots.Count; i++)
        {
            double angle = _orbitAngle - (i * 0.115);
            Ellipse dot = _trailDots[i];
            double x = center + Math.Cos(angle) * orbitRadius - (dot.Width / 2.0);
            double y = center + Math.Sin(angle) * orbitRadius - (dot.Height / 2.0);
            Canvas.SetLeft(dot, x);
            Canvas.SetTop(dot, y);
        }
    }

    private static Color SampleFlameColor(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double scaled = t * (FlameGradient.Length - 1);
        int idx = (int)Math.Floor(scaled);
        int next = Math.Min(idx + 1, FlameGradient.Length - 1);
        double f = scaled - idx;

        Color a = FlameGradient[idx];
        Color b = FlameGradient[next];

        return Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * f),
            (byte)(a.G + (b.G - a.G) * f),
            (byte)(a.B + (b.B - a.B) * f));
    }

    private void StartFunMessageTimer()
    {
        StopFunMessageTimer();
        _funMessageIndex = Random.Shared.Next(FunExportMessages.Length);
        ExportFunPhraseTextBlock.Text = FunExportMessages[_funMessageIndex];
        _funMessageIndex++;

        _funMessageTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _funMessageTimer.Tick += FunMessageTimer_Tick;
        _funMessageTimer.Start();
    }

    private void StopFunMessageTimer()
    {
        if (_funMessageTimer != null)
        {
            _funMessageTimer.Stop();
            _funMessageTimer.Tick -= FunMessageTimer_Tick;
            _funMessageTimer = null;
        }
    }

    private void FunMessageTimer_Tick(object? sender, EventArgs e)
    {
        if (ExportOverlayGrid.Visibility != Visibility.Visible)
        {
            return;
        }

        ExportFunPhraseTextBlock.Text = FunExportMessages[_funMessageIndex % FunExportMessages.Length];
        _funMessageIndex++;
    }

    private void SetArcadeLockState(bool isLocked, string title = "Recopilando información...")
    {
        MainTabControl.IsEnabled = !isLocked;
        CollectAllButton.IsEnabled = !isLocked;
        ExportExcelButton.IsEnabled = !isLocked;
        OverlayTitleTextBlock.Text = title;
        ExportOverlayGrid.Visibility = isLocked ? Visibility.Visible : Visibility.Collapsed;
    }
}