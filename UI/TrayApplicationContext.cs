using System.Net;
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
    private readonly Font _boldMenuFont;
    private readonly SynchronizationContext _uiSyncContext;
    private readonly CancellationTokenSource _shutdownCts = new();

    private bool _isHandlingHotkey;
    private bool _disposed;

    public TrayApplicationContext()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(4),
            AutomaticDecompression = DecompressionMethods.All
        };

        _httpClient = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 2 * 1024 * 1024
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("TraductorRapido/1.1");

        _configService = new ConfigService();
        _ = _configService.Load();

        _translationService = new TranslationService(_httpClient);
        _captureService = new SelectionCaptureService();
        _translatorForm = new FloatingTranslatorForm(_configService, _translationService);

        if (SynchronizationContext.Current is null)
        {
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        }
        _uiSyncContext = SynchronizationContext.Current!;

        _hotkeyWindow = new GlobalHotkeyWindow();
        _hotkeyWindow.HotkeyPressed += OnGlobalHotkeyPressed;

        _trayIcon = TrayIconFactory.CreateTrayIcon();

        var menu = new ContextMenuStrip();
        _boldMenuFont = new Font(menu.Font, FontStyle.Bold);
        var openItem = new ToolStripMenuItem("Abrir")
        {
            Font = _boldMenuFont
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

    public void RequestActivateFromExternalInstance()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (_translatorForm.IsHandleCreated && !_translatorForm.IsDisposed)
            {
                _translatorForm.BeginInvoke(OpenManualTranslator);
            }
            else
            {
                _uiSyncContext.Post(_ => OpenManualTranslator(), null);
            }
        }
        catch (ObjectDisposedException)
        {
            // Ignorar si la aplicación se está cerrando.
        }
        catch (InvalidOperationException)
        {
            // Ignorar si el bucle de mensajes ya terminó.
        }
    }

    private void OpenManualTranslator()
    {
        if (_disposed || _translatorForm.IsDisposed)
        {
            return;
        }

        _translatorForm.ShowAndTranslate(capturedText: null, anchorPoint: null);
    }

    private async void OnGlobalHotkeyPressed(object? sender, EventArgs e)
    {
        if (_disposed || _isHandlingHotkey || _translatorForm.IsDisposed)
        {
            return;
        }

        _isHandlingHotkey = true;
        try
        {
            Point cursorPos = Cursor.Position;
            SelectionCaptureResult captureResult = await _captureService
                .CaptureSelectedTextAsync(_shutdownCts.Token)
                .ConfigureAwait(true);

            if (_disposed || _translatorForm.IsDisposed)
            {
                return;
            }

            _translatorForm.ShowAndTranslate(captureResult, cursorPos);
        }
        catch (OperationCanceledException)
        {
            // Cancelado limpiamente al cerrar la aplicación.
        }
        catch (ObjectDisposedException)
        {
            // Liberado durante el cierre.
        }
        catch (Exception)
        {
            if (_disposed || _translatorForm.IsDisposed)
            {
                return;
            }

            _translatorForm.ShowAndTranslate(
                new SelectionCaptureResult(null, CaptureOutcome.NoSelection),
                Cursor.Position);
        }
        finally
        {
            _isHandlingHotkey = false;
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
            _shutdownCts.Cancel();

            _hotkeyWindow.HotkeyPressed -= OnGlobalHotkeyPressed;
            _hotkeyWindow.Dispose();

            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
            _boldMenuFont.Dispose();
            _trayIcon.Dispose();

            _translatorForm.Dispose();
            _httpClient.Dispose();
            _shutdownCts.Dispose();
        }

        base.Dispose(disposing);
    }
}
