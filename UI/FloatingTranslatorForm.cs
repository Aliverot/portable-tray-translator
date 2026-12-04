using System.Drawing.Drawing2D;
using TraductorRapido.Interop;
using TraductorRapido.Models;
using TraductorRapido.Services;

namespace TraductorRapido.UI;

/// <summary>
/// Ventana flotante minimalista con selección de motor, respaldo automático y gestión inline de API keys.
/// </summary>
public sealed class FloatingTranslatorForm : Form
{
    private static readonly Color BgColor = Color.FromArgb(30, 31, 36);
    private static readonly Color SurfaceColor = Color.FromArgb(39, 41, 48);
    private static readonly Color PanelColor = Color.FromArgb(35, 38, 48);
    private static readonly Color ButtonColor = Color.FromArgb(47, 50, 59);
    private static readonly Color ButtonHoverColor = Color.FromArgb(58, 62, 74);
    private static readonly Color BorderColor = Color.FromArgb(58, 61, 71);
    private static readonly Color AccentColor = Color.FromArgb(79, 140, 255);
    private static readonly Color AccentHoverColor = Color.FromArgb(98, 154, 255);
    private static readonly Color TextPrimary = Color.FromArgb(243, 244, 246);
    private static readonly Color TextMuted = Color.FromArgb(156, 163, 175);
    private static readonly Color ErrorColor = Color.FromArgb(248, 113, 113);

    private const int FormClientWidth = 460;
    private const int OuterPad = 12;
    private const int SectionGap = 8;

    private readonly ConfigService _configService;
    private readonly TranslationService _translationService;
    private readonly ToolTip _toolTip = new();
    private readonly Icon _windowIcon;

    // 5 fuentes compartidas en GraphicsUnit.Pixel escaladas por DeviceDpi
    private Font _fontBase = null!;
    private Font _fontSmall = null!;
    private Font _fontMedium = null!;
    private Font _fontMediumBold = null!;
    private Font _fontOutput = null!;

    private AppConfig _config;
    private ProviderMode _currentMode;
    private ProviderMode? _pendingKeyMode;
    private string _sourceLang = LanguageCatalog.AutoCode;
    private string _targetLang = "es";
    private string _lastDetectedSourceLang = "en";
    private bool _isAutoDetectedDirection = true;
    private bool _suppressComboEvents;
    private bool _suppressLangEvents;
    private DateTime _lastShownUtc = DateTime.MinValue;
    private CancellationTokenSource? _translationCts;
    private CancellationTokenSource? _copyFlashCts;

    // Header controls
    private readonly Panel _headerPanel;
    private readonly DarkComboBox _providerCombo;
    private readonly Button _keysButton;
    private readonly Button _closeButton;

    // Language bar controls
    private readonly Panel _languageBarPanel;
    private readonly DarkComboBox _sourceLangCombo;
    private readonly Button _swapLangButton;
    private readonly DarkComboBox _targetLangCombo;

    internal ComboBox ProviderSelector => _providerCombo;
    internal ComboBox SourceLanguageSelector => _sourceLangCombo;
    internal ComboBox TargetLanguageSelector => _targetLangCombo;
    internal TextBox QuickKeyInput => _quickKeyTextBox;
    internal TextBox ManagerDeepLKeyInput => _mgrDeepLTextBox;
    internal TextBox ManagerAzureKeyInput => _mgrAzureTextBox;
    internal Label StatusLabel => _statusLabel;

    // Inline Quick Key Prompt
    private readonly Panel _quickKeyPanel;
    private readonly Label _quickKeyTitleLabel;
    private readonly TextBox _quickKeyTextBox;
    private readonly TextBox _quickRegionTextBox;
    private readonly Button _quickKeyToggleButton;
    private readonly Button _quickKeySaveButton;
    private readonly Button _quickKeyCancelButton;

    // Inline Keys Manager
    private readonly Panel _keysManagerPanel;
    private readonly Label _mgrTitleLabel;
    private readonly Label _lblDeepL;
    private readonly Label _lblAzure;
    private readonly Label _lblRegion;
    private readonly Label _lblEmail;
    private readonly TextBox _mgrDeepLTextBox;
    private readonly Button _mgrDeepLClearButton;
    private readonly TextBox _mgrAzureTextBox;
    private readonly Button _mgrAzureClearButton;
    private readonly TextBox _mgrAzureRegionTextBox;
    private readonly TextBox _mgrMyMemoryEmailTextBox;
    private readonly Button _mgrMyMemoryClearButton;
    private readonly Button _mgrToggleKeysButton;
    private readonly Button _mgrSaveButton;
    private readonly Button _mgrCloseButton;

    // Translation Area
    private readonly DarkScrollTextBox _sourceTextBox;
    private readonly DarkScrollTextBox _outputTextBox;

    // Footer
    private readonly Panel _footerPanel;
    private readonly Label _statusLabel;
    private readonly Button _translateButton;
    private readonly Button _copyButton;

    public FloatingTranslatorForm(ConfigService configService, TranslationService translationService)
    {
        _configService = configService;
        _translationService = translationService;
        _config = _configService.Load();
        _currentMode = ProviderModeHelper.FromConfigKey(_config.SelectedProvider);
        _sourceLang = _config.SourceLanguage;
        _targetLang = _config.TargetLanguage;

        _windowIcon = TrayIconFactory.CreateWindowIcon();
        CreateSharedFonts(out _fontBase, out _fontSmall, out _fontMedium, out _fontMediumBold, out _fontOutput);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        BackColor = BgColor;
        ForeColor = TextPrimary;
        Font = _fontBase;
        Icon = _windowIcon;
        Padding = new Padding(1);

        // Header
        _headerPanel = new Panel { BackColor = BgColor };
        _headerPanel.MouseDown += OnDragMouseDown;

        _providerCombo = new DarkComboBox { Font = _fontMedium };
        foreach (ProviderMode mode in ProviderModeHelper.AllModes)
        {
            _providerCombo.Items.Add(ProviderModeHelper.ToDisplayLabel(mode));
        }
        _suppressComboEvents = true;
        int initialModeIdx = ProviderModeHelper.IndexOf(_currentMode);
        if (initialModeIdx < 0)
        {
            initialModeIdx = 0;
            _currentMode = ProviderMode.Auto;
        }
        _providerCombo.SelectedIndex = initialModeIdx;
        _suppressComboEvents = false;
        _providerCombo.SelectedIndexChanged += OnProviderComboChanged;

        _keysButton = CreateFlatButton(string.Empty, ButtonColor, ButtonHoverColor);
        _keysButton.Paint += PaintKeyIconButton;
        _keysButton.Click += OnKeysButtonClick;
        _toolTip.SetToolTip(_keysButton, "Editar o borrar API keys (config.json)");

        _closeButton = CreateFlatButton("✕", BgColor, Color.FromArgb(65, 42, 46));
        _closeButton.ForeColor = TextMuted;
        _closeButton.Click += (_, _) => HideWindow();
        _toolTip.SetToolTip(_closeButton, "Cerrar (Esc)");

        _headerPanel.Controls.AddRange([_providerCombo, _keysButton, _closeButton]);

        // Language bar
        _languageBarPanel = new Panel { BackColor = BgColor };
        _languageBarPanel.MouseDown += OnDragMouseDown;

        _sourceLangCombo = new DarkComboBox { Font = _fontMedium };
        _sourceLangCombo.SelectedIndexChanged += OnLanguageComboChanged;
        _toolTip.SetToolTip(_sourceLangCombo, "Idioma de origen");

        _swapLangButton = CreateFlatButton("⇄", ButtonColor, ButtonHoverColor);
        _swapLangButton.Font = _fontMediumBold;
        _swapLangButton.Click += OnSwapLanguagesClick;
        _toolTip.SetToolTip(_swapLangButton, "Intercambiar idiomas");

        _targetLangCombo = new DarkComboBox { Font = _fontMedium };
        _targetLangCombo.SelectedIndexChanged += OnLanguageComboChanged;
        _toolTip.SetToolTip(_targetLangCombo, "Idioma de destino");

        _languageBarPanel.Controls.AddRange([_sourceLangCombo, _swapLangButton, _targetLangCombo]);
        PopulateLanguageCombos(_currentMode);

        // Inline Quick API Key Panel
        _quickKeyPanel = new Panel
        {
            BackColor = PanelColor,
            Visible = false
        };
        _quickKeyPanel.Paint += (_, e) => DrawPanelBorder(e.Graphics, _quickKeyPanel.ClientRectangle, AccentColor);

        _quickKeyTitleLabel = new Label
        {
            ForeColor = TextPrimary,
            Font = _fontMediumBold,
            AutoSize = false
        };
        _quickKeyTextBox = CreateDarkTextBox("Pega tu API key aquí...");
        _quickKeyTextBox.UseSystemPasswordChar = true;
        _quickKeyTextBox.KeyDown += OnQuickKeyInputKeyDown;

        _quickRegionTextBox = CreateDarkTextBox("Región Azure (opcional, ej. eastus)");
        _quickRegionTextBox.Visible = false;
        _quickRegionTextBox.KeyDown += OnQuickKeyInputKeyDown;

        _quickKeyToggleButton = CreateFlatButton("Ver", ButtonColor, ButtonHoverColor);
        _quickKeyToggleButton.Click += OnQuickKeyToggleVisibilityClick;

        _quickKeySaveButton = CreateFlatButton("Guardar", AccentColor, AccentHoverColor);
        _quickKeySaveButton.Font = _fontMediumBold;
        _quickKeySaveButton.Click += OnQuickKeySaveClick;

        _quickKeyCancelButton = CreateFlatButton("Cancelar", ButtonColor, ButtonHoverColor);
        _quickKeyCancelButton.Click += OnQuickKeyCancelClick;

        _quickKeyPanel.Controls.AddRange(
        [
            _quickKeyTitleLabel, _quickKeyTextBox, _quickRegionTextBox,
            _quickKeyToggleButton, _quickKeySaveButton, _quickKeyCancelButton
        ]);

        // Inline Keys Manager Panel
        _keysManagerPanel = new Panel
        {
            BackColor = PanelColor,
            Visible = false
        };
        _keysManagerPanel.Paint += (_, e) => DrawPanelBorder(e.Graphics, _keysManagerPanel.ClientRectangle, BorderColor);

        _mgrDeepLTextBox = CreateDarkTextBox("API Key DeepL (opcional)");
        _mgrDeepLTextBox.UseSystemPasswordChar = true;
        _mgrDeepLClearButton = CreateFlatButton("Borrar", ButtonColor, ButtonHoverColor);
        _mgrDeepLClearButton.Click += (_, _) => _mgrDeepLTextBox.Text = string.Empty;

        _mgrAzureTextBox = CreateDarkTextBox("API Key Azure Translator (opcional)");
        _mgrAzureTextBox.UseSystemPasswordChar = true;
        _mgrAzureClearButton = CreateFlatButton("Borrar", ButtonColor, ButtonHoverColor);
        _mgrAzureClearButton.Click += (_, _) => _mgrAzureTextBox.Text = string.Empty;

        _mgrAzureRegionTextBox = CreateDarkTextBox("Región Azure (opcional, ej. eastus)");
        _mgrMyMemoryEmailTextBox = CreateDarkTextBox("Correo MyMemory (opcional, amplía límite)");
        _mgrMyMemoryClearButton = CreateFlatButton("Borrar", ButtonColor, ButtonHoverColor);
        _mgrMyMemoryClearButton.Click += (_, _) => _mgrMyMemoryEmailTextBox.Text = string.Empty;

        _mgrToggleKeysButton = CreateFlatButton("Mostrar claves", ButtonColor, ButtonHoverColor);
        _mgrToggleKeysButton.Click += OnManagerToggleKeysVisibilityClick;

        _mgrSaveButton = CreateFlatButton("Guardar", AccentColor, AccentHoverColor);
        _mgrSaveButton.Font = _fontMediumBold;
        _mgrSaveButton.Click += OnKeysManagerSaveClick;

        _mgrCloseButton = CreateFlatButton("Cerrar", ButtonColor, ButtonHoverColor);
        _mgrCloseButton.Click += (_, _) => CloseKeysManagerPanel();

        _mgrTitleLabel = new Label
        {
            Text = "Claves API portables (config.json)",
            ForeColor = TextPrimary,
            Font = _fontMediumBold,
            AutoSize = false
        };
        _lblDeepL = CreateFieldLabel("DeepL:");
        _lblAzure = CreateFieldLabel("Azure:");
        _lblRegion = CreateFieldLabel("Región:");
        _lblEmail = CreateFieldLabel("Email:");

        _keysManagerPanel.Controls.AddRange(
        [
            _mgrTitleLabel,
            _lblDeepL, _mgrDeepLTextBox, _mgrDeepLClearButton,
            _lblAzure, _mgrAzureTextBox, _mgrAzureClearButton,
            _lblRegion, _mgrAzureRegionTextBox,
            _lblEmail, _mgrMyMemoryEmailTextBox, _mgrMyMemoryClearButton,
            _mgrToggleKeysButton, _mgrSaveButton, _mgrCloseButton
        ]);

        // Source & Output
        _sourceTextBox = new DarkScrollTextBox
        {
            BackColor = SurfaceColor,
            ForeColor = TextPrimary,
            Font = _fontBase,
            PlaceholderText = "Escribe o pega texto y pulsa Enter..."
        };
        _sourceTextBox.KeyDown += OnSourceKeyDown;

        _outputTextBox = new DarkScrollTextBox
        {
            ReadOnly = true,
            BackColor = Color.FromArgb(33, 35, 42),
            ForeColor = TextPrimary,
            Font = _fontOutput,
            PlaceholderText = "La traducción aparecerá aquí..."
        };

        // Footer
        _footerPanel = new Panel { BackColor = BgColor };
        _footerPanel.MouseDown += OnDragMouseDown;

        _statusLabel = new Label
        {
            Text = "Listo",
            ForeColor = TextMuted,
            Font = _fontSmall,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _statusLabel.MouseDown += OnDragMouseDown;

        _translateButton = CreateFlatButton("Traducir", ButtonColor, ButtonHoverColor);
        _translateButton.Click += (_, _) =>
            StartTranslationFromSource(allowAutoFlip: string.Equals(_sourceLang, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase));

        _copyButton = CreateFlatButton("Copiar", AccentColor, AccentHoverColor);
        _copyButton.Font = _fontMediumBold;
        _copyButton.Click += OnCopyClick;

        _footerPanel.Controls.AddRange([_statusLabel, _translateButton, _copyButton]);

        Controls.AddRange(
        [
            _headerPanel,
            _languageBarPanel,
            _quickKeyPanel,
            _keysManagerPanel,
            _sourceTextBox,
            _outputTextBox,
            _footerPanel
        ]);

        Relayout();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        int darkMode = 1;
        _ = NativeMethods.DwmSetWindowAttribute(
            Handle,
            NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
            ref darkMode,
            sizeof(int));

        int roundPref = NativeMethods.DWMWCP_ROUND;
        _ = NativeMethods.DwmSetWindowAttribute(
            Handle,
            NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
            ref roundPref,
            sizeof(int));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);

        RecreateSharedFontsAndApply();
        _providerCombo.ApplyDpiScale();
        _sourceLangCombo.ApplyDpiScale();
        _targetLangCombo.ApplyDpiScale();

        Relayout();
        ClampBoundsToWorkingArea();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        DrawPanelBorder(e.Graphics, ClientRectangle, BorderColor);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (_quickKeyPanel.Visible)
            {
                CancelQuickKeyPrompt();
                return true;
            }

            if (_keysManagerPanel.Visible)
            {
                CloseKeysManagerPanel();
                return true;
            }

            HideWindow();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);

        if (!Visible)
        {
            return;
        }

        if (_quickKeyPanel.Visible ||
            _keysManagerPanel.Visible ||
            _providerCombo.DroppedDown ||
            _sourceLangCombo.DroppedDown ||
            _targetLangCombo.DroppedDown)
        {
            return;
        }

        if ((DateTime.UtcNow - _lastShownUtc).TotalMilliseconds < 250)
        {
            return;
        }

        HideWindow();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideWindow();
            return;
        }

        CancelInFlightTranslation();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelInFlightTranslation();
            _copyFlashCts?.Cancel();
            _copyFlashCts?.Dispose();
            _copyFlashCts = null;

            _toolTip.Dispose();
            _windowIcon.Dispose();

            _fontBase?.Dispose();
            _fontSmall?.Dispose();
            _fontMedium?.Dispose();
            _fontMediumBold?.Dispose();
            _fontOutput?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Muestra la ventana flotante junto al cursor (o centrada) y traduce el texto capturado si existe.
    /// </summary>
    public void ShowAndTranslate(string? capturedText, Point? anchorPoint)
    {
        CaptureOutcome outcome = string.IsNullOrWhiteSpace(capturedText)
            ? CaptureOutcome.NoSelection
            : CaptureOutcome.Captured;
        ShowAndTranslate(new SelectionCaptureResult(capturedText, outcome), anchorPoint);
    }

    /// <summary>
    /// Muestra la ventana flotante con el resultado completo de la captura (UIA / Portapapeles / Consola / UIPI).
    /// </summary>
    public void ShowAndTranslate(SelectionCaptureResult captureResult, Point? anchorPoint)
    {
        CancelInFlightTranslation();

        _config = _configService.Load();
        _currentMode = ProviderModeHelper.FromConfigKey(_config.SelectedProvider);
        _sourceLang = _config.SourceLanguage;
        _targetLang = _config.TargetLanguage;

        SyncProviderComboSelection(_currentMode);
        PopulateLanguageCombos(_currentMode);

        ResetKeyVisibility();
        _keysManagerPanel.Visible = false;
        _quickKeyPanel.Visible = false;
        _pendingKeyMode = null;

        string cleanText = captureResult.Text?.Trim() ?? string.Empty;
        _sourceTextBox.Text = cleanText;

        string effectiveSource = _sourceLang;
        string effectiveTarget = _targetLang;
        bool isAuto = string.Equals(_sourceLang, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrEmpty(cleanText))
        {
            (effectiveSource, effectiveTarget, isAuto) = ResolveEffectiveDirection(cleanText);
            _isAutoDetectedDirection = isAuto;

            if (RequiresMissingKey(_currentMode))
            {
                ShowQuickKeyPrompt(_currentMode);
                _outputTextBox.Text = string.Empty;
                SetStatus($"Ingresa API key de {ProviderModeHelper.ToConfigKey(_currentMode)}", isError: false);
            }
            else
            {
                _outputTextBox.Text = "Traduciendo...";
                SetStatus("Consultando motor...", isError: false);
            }
        }
        else
        {
            _isAutoDetectedDirection = isAuto;
            _outputTextBox.Text = string.Empty;

            if (captureResult.Outcome == CaptureOutcome.SkippedConsole)
            {
                SetStatus("Terminal detectada: pega el texto manualmente", isError: false);
            }
            else if (captureResult.Outcome == CaptureOutcome.BlockedByElevatedWindow)
            {
                SetStatus("Ventana como Administrador: copia manualmente o ejecuta como Admin", isError: false);
            }
            else if (!string.IsNullOrWhiteSpace(_configService.LastLoadWarning))
            {
                SetStatus("Aviso config.json (ver tooltip)", isError: false, _configService.LastLoadWarning);
            }
            else
            {
                SetStatus("Listo (Ctrl+Shift+T)", isError: false);
            }
        }

        Relayout();
        PositionNearAnchor(anchorPoint);

        _lastShownUtc = DateTime.UtcNow;
        if (!Visible)
        {
            Show();
        }

        ForceForegroundActivation();

        if (_quickKeyPanel.Visible)
        {
            _quickKeyTextBox.Focus();
            return;
        }

        if (!string.IsNullOrEmpty(cleanText))
        {
            _ = ExecuteTranslationAsync(cleanText, effectiveSource, effectiveTarget, isAuto);
        }
        else
        {
            _sourceTextBox.Focus();
            _sourceTextBox.SelectAll();
        }
    }

    private int S(int px) => (int)Math.Round(px * (DeviceDpi / 96f));

    private void CreateSharedFonts(
        out Font fontBase,
        out Font fontSmall,
        out Font fontMedium,
        out Font fontMediumBold,
        out Font fontOutput)
    {
        float pxPerPoint = DeviceDpi / 72f;
        fontBase = new Font("Segoe UI", 9.5f * pxPerPoint, FontStyle.Regular, GraphicsUnit.Pixel);
        fontSmall = new Font("Segoe UI", 8.5f * pxPerPoint, FontStyle.Regular, GraphicsUnit.Pixel);
        fontMedium = new Font("Segoe UI", 8.75f * pxPerPoint, FontStyle.Regular, GraphicsUnit.Pixel);
        fontMediumBold = new Font("Segoe UI", 8.75f * pxPerPoint, FontStyle.Bold, GraphicsUnit.Pixel);
        fontOutput = new Font("Segoe UI", 10.5f * pxPerPoint, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private void RecreateSharedFontsAndApply()
    {
        Font oldBase = _fontBase;
        Font oldSmall = _fontSmall;
        Font oldMedium = _fontMedium;
        Font oldMediumBold = _fontMediumBold;
        Font oldOutput = _fontOutput;

        CreateSharedFonts(out _fontBase, out _fontSmall, out _fontMedium, out _fontMediumBold, out _fontOutput);

        Font = _fontBase;
        _providerCombo.Font = _fontMedium;
        _keysButton.Font = _fontSmall;
        _closeButton.Font = _fontSmall;

        _sourceLangCombo.Font = _fontMedium;
        _swapLangButton.Font = _fontMediumBold;
        _targetLangCombo.Font = _fontMedium;

        _quickKeyTitleLabel.Font = _fontMediumBold;
        _quickKeyTextBox.Font = _fontMedium;
        _quickRegionTextBox.Font = _fontMedium;
        _quickKeyToggleButton.Font = _fontSmall;
        _quickKeySaveButton.Font = _fontMediumBold;
        _quickKeyCancelButton.Font = _fontSmall;

        _mgrTitleLabel.Font = _fontMediumBold;
        _lblDeepL.Font = _fontSmall;
        _lblAzure.Font = _fontSmall;
        _lblRegion.Font = _fontSmall;
        _lblEmail.Font = _fontSmall;
        _mgrDeepLTextBox.Font = _fontMedium;
        _mgrDeepLClearButton.Font = _fontSmall;
        _mgrAzureTextBox.Font = _fontMedium;
        _mgrAzureClearButton.Font = _fontSmall;
        _mgrAzureRegionTextBox.Font = _fontMedium;
        _mgrMyMemoryEmailTextBox.Font = _fontMedium;
        _mgrMyMemoryClearButton.Font = _fontSmall;
        _mgrToggleKeysButton.Font = _fontSmall;
        _mgrSaveButton.Font = _fontMediumBold;
        _mgrCloseButton.Font = _fontSmall;

        _sourceTextBox.Font = _fontBase;
        _outputTextBox.Font = _fontOutput;

        _statusLabel.Font = _fontSmall;
        _translateButton.Font = _fontSmall;
        _copyButton.Font = _fontMediumBold;

        oldBase?.Dispose();
        oldSmall?.Dispose();
        oldMedium?.Dispose();
        oldMediumBold?.Dispose();
        oldOutput?.Dispose();
    }

    private void HideWindow()
    {
        CancelInFlightTranslation();
        ResetKeyVisibility();
        _quickKeyPanel.Visible = false;
        _keysManagerPanel.Visible = false;
        _pendingKeyMode = null;
        Hide();
    }

    private void ResetKeyVisibility()
    {
        _quickKeyTextBox.UseSystemPasswordChar = true;
        _quickKeyToggleButton.Text = "Ver";

        _mgrDeepLTextBox.UseSystemPasswordChar = true;
        _mgrAzureTextBox.UseSystemPasswordChar = true;
        _mgrToggleKeysButton.Text = "Mostrar claves";
    }

    private void CloseKeysManagerPanel()
    {
        ResetKeyVisibility();
        _keysManagerPanel.Visible = false;
        Relayout();
    }

    private void CancelInFlightTranslation()
    {
        _translationCts?.Cancel();
        _translationCts?.Dispose();
        _translationCts = null;
    }

    private void StartTranslationFromSource(bool allowAutoFlip)
    {
        string text = _sourceTextBox.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            _outputTextBox.Text = string.Empty;
            SetStatus("Escribe texto para traducir", isError: false);
            return;
        }

        (string effectiveSource, string effectiveTarget, bool isAuto) = allowAutoFlip
            ? ResolveEffectiveDirection(text)
            : (_sourceLang, _targetLang, false);

        _isAutoDetectedDirection = isAuto;

        if (RequiresMissingKey(_currentMode))
        {
            ShowQuickKeyPrompt(_currentMode);
            return;
        }

        _ = ExecuteTranslationAsync(text, effectiveSource, effectiveTarget, isAuto);
    }

    private (string Source, string Target, bool IsAuto) ResolveEffectiveDirection(string text)
    {
        if (!string.Equals(_sourceLang, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            return (_sourceLang, _targetLang, false);
        }

        string? localDetected = LanguageDetector.DetectLanguage(text);
        if (!string.IsNullOrEmpty(localDetected) &&
            LanguageCatalog.AreSameBaseLanguage(localDetected, _targetLang))
        {
            string opposite = TranslationService.ResolveFallbackTarget(_targetLang, _lastDetectedSourceLang);
            // Mantener SourceLanguage="auto" para que los motores en la nube confirmen el idioma real de origen.
            return (LanguageCatalog.AutoCode, opposite, true);
        }

        return (LanguageCatalog.AutoCode, _targetLang, true);
    }

    private async Task ExecuteTranslationAsync(
        string text,
        string sourceLang,
        string targetLang,
        bool isAutoDetected)
    {
        CancelInFlightTranslation();
        var cts = new CancellationTokenSource();
        _translationCts = cts;
        CancellationToken ct = cts.Token;

        ProviderMode mode = _currentMode;
        AppConfig configSnapshot = _config.Clone();

        _outputTextBox.ForeColor = TextMuted;
        _outputTextBox.Text = "Traduciendo...";
        SetStatus("Traduciendo...", isError: false);

        try
        {
            var request = new TranslationRequest(
                text,
                sourceLang,
                targetLang,
                isAutoDetected,
                PreferredFallbackTargetLanguage: _lastDetectedSourceLang);

            TranslationResult result = await _translationService
                .TranslateAsync(request, mode, configSnapshot, ct)
                .ConfigureAwait(true);

            if (ct.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(result.DetectedSourceLanguage) &&
                !string.Equals(result.DetectedSourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase))
            {
                _lastDetectedSourceLang = result.DetectedSourceLanguage;
            }

            _outputTextBox.ForeColor = TextPrimary;
            _outputTextBox.Text = result.TranslatedText;

            string srcTag = LanguageCatalog.GetShortTag(result.DetectedSourceLanguage);
            string tgtTag = LanguageCatalog.GetShortTag(result.TargetLanguage);
            string viaText = result.UsedFallback
                ? $"{srcTag} → {tgtTag} · Vía {result.ProviderName} (respaldo)"
                : $"{srcTag} → {tgtTag} · Vía {result.ProviderName}";
            string? tooltip = result.FailureNotes is { Count: > 0 }
                ? string.Join(Environment.NewLine, result.FailureNotes)
                : _configService.LastLoadWarning;

            SetStatus(viaText, isError: false, tooltip);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Cancelado por nueva petición o cierre de ventana.
        }
        catch (TranslationProviderException ex) when (ex.Kind == ProviderFailureKind.MissingApiKey)
        {
            if (IsDisposed)
            {
                return;
            }

            _outputTextBox.ForeColor = TextMuted;
            _outputTextBox.Text = string.Empty;
            ShowQuickKeyPrompt(mode);
        }
        catch (TranslationFailedException ex)
        {
            if (ct.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            _outputTextBox.ForeColor = ErrorColor;
            _outputTextBox.Text = "No se pudo traducir:\r\n" + string.Join("\r\n", ex.AttemptErrors);
            SetStatus("Todos los motores fallaron", isError: true, ex.Message);
        }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            _outputTextBox.ForeColor = ErrorColor;
            _outputTextBox.Text = $"Error: {ex.Message}";
            SetStatus("Error al traducir", isError: true, ex.Message);
        }
    }

    private void OnProviderComboChanged(object? sender, EventArgs e)
    {
        if (_suppressComboEvents)
        {
            return;
        }

        ProviderMode selected = ProviderModeHelper.FromDisplayLabel(_providerCombo.SelectedItem?.ToString());
        _currentMode = selected;
        _config.SelectedProvider = ProviderModeHelper.ToConfigKey(selected);

        bool langAdjusted = PopulateLanguageCombos(selected);
        _configService.Save(_config);

        if (RequiresMissingKey(selected))
        {
            ShowQuickKeyPrompt(selected);
            return;
        }

        if (_quickKeyPanel.Visible)
        {
            ResetKeyVisibility();
            _quickKeyPanel.Visible = false;
            _pendingKeyMode = null;
            Relayout();
        }

        if (!string.IsNullOrWhiteSpace(_sourceTextBox.Text))
        {
            StartTranslationFromSource(_isAutoDetectedDirection);
        }
        else if (langAdjusted)
        {
            SetStatus($"Idiomas ajustados para {ProviderModeHelper.ToConfigKey(selected)}", isError: false);
        }
    }

    private void OnLanguageComboChanged(object? sender, EventArgs e)
    {
        if (_suppressLangEvents)
        {
            return;
        }

        if (_sourceLangCombo.SelectedItem is LanguageOption srcOpt)
        {
            _sourceLang = srcOpt.Code;
            _config.SourceLanguage = srcOpt.Code;
        }

        if (_targetLangCombo.SelectedItem is LanguageOption tgtOpt)
        {
            _targetLang = tgtOpt.Code;
            _config.TargetLanguage = tgtOpt.Code;
        }

        _configService.Save(_config);

        if (!string.IsNullOrWhiteSpace(_sourceTextBox.Text))
        {
            bool allowAutoFlip = string.Equals(_sourceLang, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase);
            StartTranslationFromSource(allowAutoFlip);
        }
    }

    private void OnSwapLanguagesClick(object? sender, EventArgs e)
    {
        string newSource;
        string newTarget;

        if (string.Equals(_sourceLang, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            newSource = _targetLang;
            newTarget = TranslationService.ResolveFallbackTarget(_targetLang, _lastDetectedSourceLang);
        }
        else
        {
            newSource = _targetLang;
            newTarget = _sourceLang;
        }

        _sourceLang = newSource;
        _targetLang = newTarget;
        PopulateLanguageCombos(_currentMode);
        _configService.Save(_config);

        _isAutoDetectedDirection = false;

        if (!string.IsNullOrWhiteSpace(_sourceTextBox.Text))
        {
            StartTranslationFromSource(allowAutoFlip: false);
        }
    }

    private bool PopulateLanguageCombos(ProviderMode mode)
    {
        _suppressLangEvents = true;
        try
        {
            IReadOnlyList<LanguageOption> sourceItems = LanguageCatalog.GetLanguagesForMode(mode, includeAuto: true);
            IReadOnlyList<LanguageOption> targetItems = LanguageCatalog.GetLanguagesForMode(mode, includeAuto: false);

            _sourceLangCombo.BeginUpdate();
            _sourceLangCombo.Items.Clear();
            foreach (LanguageOption item in sourceItems)
            {
                _sourceLangCombo.Items.Add(item);
            }
            _sourceLangCombo.EndUpdate();

            _targetLangCombo.BeginUpdate();
            _targetLangCombo.Items.Clear();
            foreach (LanguageOption item in targetItems)
            {
                _targetLangCombo.Items.Add(item);
            }
            _targetLangCombo.EndUpdate();

            int srcIdx = FindLanguageIndex(sourceItems, _sourceLang);
            bool adjusted = false;
            if (srcIdx < 0)
            {
                srcIdx = 0; // Auto
                adjusted = true;
            }
            _sourceLangCombo.SelectedIndex = srcIdx;
            _sourceLang = sourceItems[srcIdx].Code;
            _config.SourceLanguage = _sourceLang;

            int tgtIdx = FindLanguageIndex(targetItems, _targetLang);
            if (tgtIdx < 0)
            {
                tgtIdx = FindLanguageIndex(targetItems, "es");
                if (tgtIdx < 0)
                {
                    tgtIdx = FindLanguageIndex(targetItems, "en");
                }
                if (tgtIdx < 0)
                {
                    tgtIdx = 0;
                }
                adjusted = true;
            }
            _targetLangCombo.SelectedIndex = tgtIdx;
            _targetLang = targetItems[tgtIdx].Code;
            _config.TargetLanguage = _targetLang;

            return adjusted;
        }
        finally
        {
            _suppressLangEvents = false;
        }
    }

    private static int FindLanguageIndex(IReadOnlyList<LanguageOption> items, string code)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Code, code, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    private bool RequiresMissingKey(ProviderMode mode)
    {
        return (mode == ProviderMode.DeepL || mode == ProviderMode.Azure) &&
               !_translationService.IsProviderConfigured(mode, _config);
    }

    private void ShowQuickKeyPrompt(ProviderMode mode)
    {
        _pendingKeyMode = mode;
        ResetKeyVisibility();
        _keysManagerPanel.Visible = false;
        _quickKeyPanel.Visible = true;

        bool isAzure = mode == ProviderMode.Azure;
        _quickKeyTitleLabel.Text = isAzure
            ? "Falta API key de Azure Translator (se guardará en config.json):"
            : "Falta API key de DeepL (se guardará en config.json):";

        _quickKeyTextBox.Text = string.Empty;
        _quickRegionTextBox.Visible = isAzure;
        _quickRegionTextBox.Text = isAzure ? _config.AzureRegion : string.Empty;

        Relayout();
        _quickKeyTextBox.Focus();
    }

    private void CancelQuickKeyPrompt()
    {
        ResetKeyVisibility();
        _quickKeyPanel.Visible = false;
        _pendingKeyMode = null;
        Relayout();
    }

    private void OnQuickKeyToggleVisibilityClick(object? sender, EventArgs e)
    {
        bool showPlain = _quickKeyTextBox.UseSystemPasswordChar;
        _quickKeyTextBox.UseSystemPasswordChar = !showPlain;
        _quickKeyToggleButton.Text = showPlain ? "Ocultar" : "Ver";
    }

    private void OnManagerToggleKeysVisibilityClick(object? sender, EventArgs e)
    {
        bool showPlain = _mgrDeepLTextBox.UseSystemPasswordChar;
        _mgrDeepLTextBox.UseSystemPasswordChar = !showPlain;
        _mgrAzureTextBox.UseSystemPasswordChar = !showPlain;
        _mgrToggleKeysButton.Text = showPlain ? "Ocultar claves" : "Mostrar claves";
    }

    private void OnQuickKeyInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            SaveQuickKeyAndTranslate();
        }
    }

    private void OnQuickKeySaveClick(object? sender, EventArgs e)
    {
        SaveQuickKeyAndTranslate();
    }

    private void OnQuickKeyCancelClick(object? sender, EventArgs e)
    {
        CancelQuickKeyPrompt();
    }

    private void SaveQuickKeyAndTranslate()
    {
        string key = _quickKeyTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            SetStatus("Pega una API key válida antes de guardar.", isError: true);
            _quickKeyTextBox.Focus();
            return;
        }

        ProviderMode targetMode = _pendingKeyMode ?? _currentMode;
        if (targetMode == ProviderMode.DeepL)
        {
            _config.DeepLApiKey = key;
        }
        else if (targetMode == ProviderMode.Azure)
        {
            _config.AzureApiKey = key;
            _config.AzureRegion = _quickRegionTextBox.Text.Trim();
        }

        _config.SelectedProvider = ProviderModeHelper.ToConfigKey(targetMode);
        _configService.Save(_config);
        _translationService.ClearCache();

        ResetKeyVisibility();
        _quickKeyPanel.Visible = false;
        _pendingKeyMode = null;
        Relayout();

        SetStatus($"Clave de {ProviderModeHelper.ToConfigKey(targetMode)} guardada", isError: false);

        if (!string.IsNullOrWhiteSpace(_sourceTextBox.Text))
        {
            StartTranslationFromSource(_isAutoDetectedDirection);
        }
        else
        {
            _sourceTextBox.Focus();
        }
    }

    private void OnKeysButtonClick(object? sender, EventArgs e)
    {
        if (_keysManagerPanel.Visible)
        {
            CloseKeysManagerPanel();
            return;
        }

        ResetKeyVisibility();
        _quickKeyPanel.Visible = false;
        _pendingKeyMode = null;

        _mgrDeepLTextBox.Text = _config.DeepLApiKey;
        _mgrAzureTextBox.Text = _config.AzureApiKey;
        _mgrAzureRegionTextBox.Text = _config.AzureRegion;
        _mgrMyMemoryEmailTextBox.Text = _config.MyMemoryEmail;

        _keysManagerPanel.Visible = true;
        Relayout();
        _mgrDeepLTextBox.Focus();
    }

    private void OnKeysManagerSaveClick(object? sender, EventArgs e)
    {
        _config.DeepLApiKey = _mgrDeepLTextBox.Text.Trim();
        _config.AzureApiKey = _mgrAzureTextBox.Text.Trim();
        _config.AzureRegion = _mgrAzureRegionTextBox.Text.Trim();
        _config.MyMemoryEmail = _mgrMyMemoryEmailTextBox.Text.Trim();
        _configService.Save(_config);
        _translationService.ClearCache();

        CloseKeysManagerPanel();
        SetStatus("Claves guardadas en config.json", isError: false);

        if (!string.IsNullOrWhiteSpace(_sourceTextBox.Text) && !RequiresMissingKey(_currentMode))
        {
            StartTranslationFromSource(_isAutoDetectedDirection);
        }
    }

    private void OnSourceKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && !e.Shift)
        {
            e.SuppressKeyPress = true;
            bool allowAutoFlip = string.Equals(_sourceLang, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase);
            StartTranslationFromSource(allowAutoFlip);
        }
    }

    private async void OnCopyClick(object? sender, EventArgs e)
    {
        string textToCopy = _outputTextBox.Text;
        if (string.IsNullOrWhiteSpace(textToCopy) ||
            textToCopy == "Traduciendo..." ||
            _outputTextBox.ForeColor == ErrorColor)
        {
            return;
        }

        try
        {
            Clipboard.SetText(textToCopy, TextDataFormat.UnicodeText);
            _copyFlashCts?.Cancel();
            _copyFlashCts?.Dispose();
            _copyFlashCts = new CancellationTokenSource();
            CancellationToken token = _copyFlashCts.Token;

            _copyButton.Text = "✓ Copiado";
            _copyButton.BackColor = Color.FromArgb(24, 134, 96);

            await Task.Delay(1200, token).ConfigureAwait(true);
            if (!token.IsCancellationRequested && !IsDisposed)
            {
                _copyButton.Text = "Copiar";
                _copyButton.BackColor = AccentColor;
            }
        }
        catch (OperationCanceledException)
        {
            // Reemplazado por otro clic en Copiar.
        }
        catch
        {
            SetStatus("No se pudo acceder al portapapeles", isError: true);
        }
    }

    private void SyncProviderComboSelection(ProviderMode mode)
    {
        _suppressComboEvents = true;
        int idx = ProviderModeHelper.IndexOf(mode);
        _providerCombo.SelectedIndex = idx >= 0 ? idx : 0;
        _suppressComboEvents = false;
    }

    private void SetStatus(string text, bool isError, string? tooltipText = null)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = isError ? ErrorColor : TextMuted;
        _toolTip.SetToolTip(_statusLabel, tooltipText ?? text);
    }

    private void Relayout()
    {
        SuspendLayout();

        int formWidth = S(FormClientWidth);
        int outerPad = S(OuterPad);
        int sectionGap = S(SectionGap);
        int gap6 = S(6);
        int barH = S(28);
        int btnH = S(26);
        int innerWidth = formWidth - (outerPad * 2);
        int y = outerPad;

        // 1. Header (Motor + Claves + Cerrar)
        _headerPanel.SetBounds(outerPad, y, innerWidth, barH);
        int iconBtnW = S(28);
        _closeButton.SetBounds(innerWidth - iconBtnW, S(1), iconBtnW, btnH);
        _keysButton.SetBounds(_closeButton.Left - iconBtnW - S(4), S(1), iconBtnW, btnH);
        _providerCombo.SetBounds(0, S(1), _keysButton.Left - gap6, btnH);
        y = _headerPanel.Bottom + sectionGap;

        // 2. Language Bar (Origen ⇄ Destino)
        _languageBarPanel.SetBounds(outerPad, y, innerWidth, barH);
        int swapW = S(34);
        int langComboW = (innerWidth - swapW - (gap6 * 2)) / 2;
        _sourceLangCombo.SetBounds(0, S(1), langComboW, btnH);
        _swapLangButton.SetBounds(_sourceLangCombo.Right + gap6, S(1), swapW, btnH);
        _targetLangCombo.SetBounds(_swapLangButton.Right + gap6, S(1), innerWidth - _swapLangButton.Right - gap6, btnH);
        y = _languageBarPanel.Bottom + sectionGap;

        // 3. Quick API Key Panel (optional)
        if (_quickKeyPanel.Visible)
        {
            int pad = S(10);
            int panelInnerW = innerWidth - (pad * 2);
            int py = pad;

            int titleH = S(18);
            _quickKeyTitleLabel.SetBounds(pad, py, panelInnerW, titleH);
            py += titleH + S(4);

            int keyRowH = Math.Max(S(24), _quickKeyTextBox.PreferredHeight);
            _quickKeyTextBox.SetBounds(pad, py, panelInnerW, keyRowH);
            py += keyRowH + gap6;

            if (_quickRegionTextBox.Visible)
            {
                int regionRowH = Math.Max(S(24), _quickRegionTextBox.PreferredHeight);
                _quickRegionTextBox.SetBounds(pad, py, panelInnerW, regionRowH);
                py += regionRowH + gap6;
            }

            int actionW = S(76);
            int toggleW = S(68);
            _quickKeyToggleButton.SetBounds(pad, py, toggleW, btnH);
            _quickKeyCancelButton.SetBounds(innerWidth - pad - actionW, py, actionW, btnH);
            _quickKeySaveButton.SetBounds(_quickKeyCancelButton.Left - actionW - gap6, py, actionW, btnH);
            py += btnH + pad;

            _quickKeyPanel.SetBounds(outerPad, y, innerWidth, py);
            y = _quickKeyPanel.Bottom + sectionGap;
        }

        // 4. Keys Manager Panel (optional)
        if (_keysManagerPanel.Visible)
        {
            int pad = S(10);
            int labelW = S(56);
            int clearW = S(58);
            int py = pad;

            int titleH = S(18);
            _mgrTitleLabel.SetBounds(pad, py, innerWidth - (pad * 2), titleH);
            py += titleH + gap6;

            int inputWWithClear = innerWidth - (pad * 2) - labelW - clearW - gap6;
            int inputWFull = innerWidth - (pad * 2) - labelW;

            py = LayoutManagerRow(py, pad, labelW, inputWWithClear, clearW, gap6, _lblDeepL, _mgrDeepLTextBox, _mgrDeepLClearButton);
            py = LayoutManagerRow(py, pad, labelW, inputWWithClear, clearW, gap6, _lblAzure, _mgrAzureTextBox, _mgrAzureClearButton);
            py = LayoutManagerRow(py, pad, labelW, inputWFull, 0, gap6, _lblRegion, _mgrAzureRegionTextBox, null);
            py = LayoutManagerRow(py, pad, labelW, inputWWithClear, clearW, gap6, _lblEmail, _mgrMyMemoryEmailTextBox, _mgrMyMemoryClearButton);
            py += S(2);

            int mgrBtnW = S(74);
            int mgrToggleW = S(112);
            _mgrToggleKeysButton.SetBounds(pad, py, mgrToggleW, btnH);
            _mgrCloseButton.SetBounds(innerWidth - pad - mgrBtnW, py, mgrBtnW, btnH);
            _mgrSaveButton.SetBounds(_mgrCloseButton.Left - mgrBtnW - gap6, py, mgrBtnW, btnH);
            py += btnH + pad;

            _keysManagerPanel.SetBounds(outerPad, y, innerWidth, py);
            y = _keysManagerPanel.Bottom + sectionGap;
        }

        // 5. Source TextBox
        _sourceTextBox.SetBounds(outerPad, y, innerWidth, S(54));
        y = _sourceTextBox.Bottom + sectionGap;

        // 6. Output TextBox
        _outputTextBox.SetBounds(outerPad, y, innerWidth, S(98));
        y = _outputTextBox.Bottom + sectionGap;

        // 7. Footer
        _footerPanel.SetBounds(outerPad, y, innerWidth, barH);
        int copyW = S(78);
        int translateW = S(74);
        _copyButton.SetBounds(innerWidth - copyW, S(1), copyW, btnH);
        _translateButton.SetBounds(_copyButton.Left - translateW - gap6, S(1), translateW, btnH);
        _statusLabel.SetBounds(0, S(2), _translateButton.Left - S(8), S(24));
        y = _footerPanel.Bottom + outerPad;

        ClientSize = new Size(formWidth, y);
        ResumeLayout(true);
        _sourceTextBox.RefreshScrollBars();
        _outputTextBox.RefreshScrollBars();
        Invalidate();
    }

    private int LayoutManagerRow(
        int py,
        int pad,
        int labelW,
        int inputW,
        int clearW,
        int gap,
        Label label,
        TextBox inputBox,
        Button? clearBtn)
    {
        int rowH = Math.Max(S(24), inputBox.PreferredHeight);
        label.SetBounds(pad, py + Math.Max(0, (rowH - S(18)) / 2), labelW, S(18));
        inputBox.SetBounds(pad + labelW, py, inputW, rowH);

        if (clearBtn is not null)
        {
            clearBtn.SetBounds(inputBox.Right + gap, py, clearW, rowH);
        }

        return py + rowH + gap;
    }

    private void PositionNearAnchor(Point? anchorPoint)
    {
        Point reference = anchorPoint ?? Cursor.Position;
        Screen screen = Screen.FromPoint(reference);
        Rectangle area = screen.WorkingArea;
        int margin = S(8);

        int x = anchorPoint.HasValue
            ? reference.X + S(14)
            : area.Left + ((area.Width - Width) / 2);
        int y = anchorPoint.HasValue
            ? reference.Y + S(18)
            : area.Top + ((area.Height - Height) / 2);

        if (x + Width > area.Right - margin)
        {
            x = area.Right - Width - margin;
        }
        if (x < area.Left + margin)
        {
            x = area.Left + margin;
        }
        if (y + Height > area.Bottom - margin)
        {
            y = anchorPoint.HasValue ? reference.Y - Height - S(14) : area.Bottom - Height - margin;
        }
        if (y < area.Top + margin)
        {
            y = area.Top + margin;
        }

        Location = new Point(x, y);
    }

    private void ClampBoundsToWorkingArea()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        Rectangle area = Screen.FromHandle(Handle).WorkingArea;
        int margin = S(8);
        int x = Math.Clamp(Left, area.Left + margin, Math.Max(area.Left + margin, area.Right - Width - margin));
        int y = Math.Clamp(Top, area.Top + margin, Math.Max(area.Top + margin, area.Bottom - Height - margin));
        Location = new Point(x, y);
    }

    private void ForceForegroundActivation()
    {
        NativeMethods.ShowWindow(Handle, NativeMethods.SW_SHOW);
        nint foregroundWnd = NativeMethods.GetForegroundWindow();
        uint currentThread = NativeMethods.GetCurrentThreadId();
        uint foregroundThread = foregroundWnd != nint.Zero
            ? NativeMethods.GetWindowThreadProcessId(foregroundWnd, out _)
            : 0;

        bool attached = false;
        if (foregroundThread != 0 && foregroundThread != currentThread)
        {
            attached = NativeMethods.AttachThreadInput(foregroundThread, currentThread, true);
        }

        try
        {
            NativeMethods.BringWindowToTop(Handle);
            NativeMethods.SetForegroundWindow(Handle);
            Activate();
        }
        finally
        {
            if (attached)
            {
                NativeMethods.AttachThreadInput(foregroundThread, currentThread, false);
            }
        }
    }

    private void OnDragMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.HTCAPTION, 0);
        }
    }

    private Button CreateFlatButton(string text, Color backColor, Color hoverColor)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = TextPrimary,
            Cursor = Cursors.Hand,
            TabStop = true,
            Font = _fontSmall
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = hoverColor;
        button.FlatAppearance.MouseDownBackColor = hoverColor;
        return button;
    }

    private TextBox CreateDarkTextBox(string placeholder)
    {
        var textBox = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = SurfaceColor,
            ForeColor = TextPrimary,
            PlaceholderText = placeholder,
            Font = _fontMedium
        };
        textBox.HandleCreated += (s, _) =>
        {
            if (s is TextBox box)
            {
                NativeMethods.SetWindowTheme(box.Handle, "DarkMode_Explorer", null);
            }
        };
        return textBox;
    }

    private Label CreateFieldLabel(string text)
    {
        return new Label
        {
            Text = text,
            ForeColor = TextMuted,
            Font = _fontSmall,
            AutoSize = false
        };
    }

    private static void DrawPanelBorder(Graphics g, Rectangle rect, Color color)
    {
        using var pen = new Pen(color, 1f);
        g.DrawRectangle(pen, 0, 0, rect.Width - 1, rect.Height - 1);
    }

    private static void PaintKeyIconButton(object? sender, PaintEventArgs e)
    {
        if (sender is not Button btn)
        {
            return;
        }

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float scale = btn.DeviceDpi / 96f;
        float cx = btn.Width / 2f;
        float cy = btn.Height / 2f;

        using var pen = new Pen(TextPrimary, 1.5f * scale)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };

        // Icono minimalista de llave en diagonal escalado por DPI
        g.DrawEllipse(pen, cx - (5.5f * scale), cy - (4.5f * scale), 6.5f * scale, 6.5f * scale);
        g.DrawLine(pen, cx + (0.5f * scale), cy + (0.5f * scale), cx + (5.5f * scale), cy + (5.5f * scale));
        g.DrawLine(pen, cx + (3.5f * scale), cy + (3.5f * scale), cx + (5.5f * scale), cy + (1.5f * scale));
    }
}
