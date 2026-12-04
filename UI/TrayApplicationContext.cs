using TraductorRapido.Interop;
using TraductorRapido.Services;

namespace TraductorRapido.UI;

/// <summary>
/// Contexto principal de ejecución en segundo plano (bandeja del sistema + atajo global).
/// </summary>
public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly HttpClient _httpClient;
    private readonly ConfigService _configService;
    private readonly TranslationService _translationService;
    private readonly SelectionCaptureService _captureService;
    private readonly GlobalHotkeyWindow _hotkeyWindow;
    private readonly FloatingTranslatorForm _translatorForm;
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private bool _disposed;

    public TrayApplicationContext()
    {
        _httpClient = new HttpClient
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("TraductorRapido/1.0");

        _configService = new ConfigService();
        _ = _configService.Load();

        _translationService = new TranslationService(_httpClient);
        _captureService = new SelectionCaptureService();
        _translatorForm = new FloatingTranslatorForm(_configService, _translationService);

        _hotkeyWindow = new GlobalHotkeyWindow();
        _hotkeyWindow.HotkeyPressed += OnGlobalHotkeyPressed;

        _trayIcon = TrayIconFactory.CreateTrayIcon();

        var menu = new ContextMenuStrip();
        var openItem = new ToolStripMenuItem("Abrir")
        {
            Font = new Font(menu.Font, FontStyle.Bold)
        };
        openItem.Click += (_, _) => OpenManualTranslator();

        var exitItem = new ToolStripMenuItem("Salir");
        exitItem.Click += (_, _) => ExitApplication();

        menu.Items.Add(openItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Traductor Rápido (Ctrl+Shift+T)",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => OpenManualTranslator();

        if (!_hotkeyWindow.IsRegistered)
        {
            _notifyIcon.ShowBalloonTip(
                4000,
                "Traductor Rápido",
                "No se pudo registrar el atajo Ctrl+Shift+T (puede estar en uso por otra aplicación).",
                ToolTipIcon.Warning);
        }
    }

    private void OpenManualTranslator()
    {
        _translatorForm.ShowAndTranslate(capturedText: null, anchorPoint: null);
    }

    private async void OnGlobalHotkeyPressed(object? sender, EventArgs e)
    {
        try
        {
            Point cursorPos = Cursor.Position;
            string? captured = await _captureService.CaptureSelectedTextAsync().ConfigureAwait(true);
            _translatorForm.ShowAndTranslate(captured, cursorPos);
        }
        catch
        {
            _translatorForm.ShowAndTranslate(null, Cursor.Position);
        }
    }

    private void ExitApplication()
    {
        Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed && disposing)
        {
            _disposed = true;
            _hotkeyWindow.HotkeyPressed -= OnGlobalHotkeyPressed;
            _hotkeyWindow.Dispose();

            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
            _trayIcon.Dispose();

            _translatorForm.Dispose();
            _httpClient.Dispose();
        }

        base.Dispose(disposing);
    }
}
