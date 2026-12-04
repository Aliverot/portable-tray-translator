using System.Runtime.InteropServices;

namespace TraductorRapido.Interop;

public enum CaptureOutcome
{
    Captured,
    NoSelection,
    SkippedConsole,
    BlockedByElevatedWindow
}

public sealed record SelectionCaptureResult(string? Text, CaptureOutcome Outcome);

/// <summary>
/// Captura el texto seleccionado priorizando Windows UI Automation (hilo MTA)
/// y usando SendInput(Ctrl+C) como respaldo seguro con protección de consolas,
/// detección UIPI y preservación multi-formato del portapapeles sin contaminar Win+V.
/// </summary>
public sealed class SelectionCaptureService
{
    private static readonly HashSet<string> ConsoleWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ConsoleWindowClass",
        "CASCADIA_HOSTING_WINDOW_CLASS",
        "VirtualConsoleClass",
        "mintty",
        "PuTTY",
        "org.wezfurlong.wezterm",
        "Window Class",
        "Alacritty"
    };

    private static readonly string[] PreservedClipboardFormats =
    [
        DataFormats.UnicodeText,
        DataFormats.Text,
        DataFormats.Html,
        DataFormats.Rtf,
        DataFormats.CommaSeparatedValue,
        DataFormats.FileDrop
    ];

    private static readonly string[] ClipboardHistoryExclusionFormats =
    [
        "ExcludeClipboardContentFromMonitorProcessing",
        "CanIncludeInClipboardHistory",
        "CanUploadToCloudClipboard"
    ];

    private bool _isCapturing;

    public async Task<SelectionCaptureResult> CaptureSelectedTextAsync(CancellationToken ct = default)
    {
        if (_isCapturing)
        {
            return new SelectionCaptureResult(null, CaptureOutcome.NoSelection);
        }

        _isCapturing = true;
        try
        {
            ct.ThrowIfCancellationRequested();

            // 1. Intento principal: Windows UI Automation en hilo MTA (no toca el portapapeles ni envía teclas).
            string? uiaText = await UiAutomationCapture.TryCaptureSelectedTextAsync(ct).ConfigureAwait(true);
            if (!string.IsNullOrWhiteSpace(uiaText))
            {
                return new SelectionCaptureResult(uiaText, CaptureOutcome.Captured);
            }

            // 2. Verificar ventana en primer plano antes de enviar Ctrl+C.
            nint foregroundHwnd = NativeMethods.GetForegroundWindow();
            if (IsConsoleWindow(foregroundHwnd))
            {
                return new SelectionCaptureResult(null, CaptureOutcome.SkippedConsole);
            }

            if (IsBlockedByElevation(foregroundHwnd))
            {
                return new SelectionCaptureResult(null, CaptureOutcome.BlockedByElevatedWindow);
            }

            // 3. Respaldo seguro por portapapeles en el hilo STA (siempre ConfigureAwait(true)).
            await WaitForHotkeyReleaseAsync(ct).ConfigureAwait(true);

            using ClipboardSnapshot? snapshot = await CaptureClipboardSnapshotAsync(ct).ConfigureAwait(true);
            uint sequenceBefore = NativeMethods.GetClipboardSequenceNumber();

            uint sent = SendCtrlC();
            if (sent == 0)
            {
                return new SelectionCaptureResult(null, CaptureOutcome.BlockedByElevatedWindow);
            }

            bool changed = await WaitForClipboardChangeAsync(sequenceBefore, ct).ConfigureAwait(true);
            if (!changed)
            {
                // No restaurar nada si el portapapeles no cambió para no alterar formatos personalizados previos.
                return new SelectionCaptureResult(null, CaptureOutcome.NoSelection);
            }

            string? captured = await ReadClipboardTextWithRetryAsync(ct).ConfigureAwait(true);
            await RestoreClipboardSnapshotAsync(snapshot, ct).ConfigureAwait(true);

            return string.IsNullOrWhiteSpace(captured)
                ? new SelectionCaptureResult(null, CaptureOutcome.NoSelection)
                : new SelectionCaptureResult(captured.Trim(), CaptureOutcome.Captured);
        }
        finally
        {
            _isCapturing = false;
        }
    }

    internal static bool IsConsoleWindowClassName(string? className)
    {
        return !string.IsNullOrWhiteSpace(className) && ConsoleWindowClasses.Contains(className.Trim());
    }

    private static bool IsConsoleWindow(nint hwnd)
    {
        if (hwnd == nint.Zero)
        {
            return false;
        }

        char[] buffer = new char[256];
        int length = NativeMethods.GetClassName(hwnd, buffer, buffer.Length);
        if (length <= 0)
        {
            return false;
        }

        string className = new(buffer, 0, length);
        return IsConsoleWindowClassName(className);
    }

    private static bool IsBlockedByElevation(nint hwnd)
    {
        if (Environment.IsPrivilegedProcess || hwnd == nint.Zero)
        {
            return false;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        if (processId == 0 || processId == (uint)Environment.ProcessId)
        {
            return false;
        }

        nint processHandle = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
            bInheritHandle: false,
            processId);

        if (processHandle == nint.Zero)
        {
            return Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED;
        }

        try
        {
            if (!NativeMethods.OpenProcessToken(processHandle, NativeMethods.TOKEN_QUERY, out nint tokenHandle))
            {
                return Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED;
            }

            try
            {
                if (NativeMethods.GetTokenInformation(
                        tokenHandle,
                        NativeMethods.TokenElevation,
                        out NativeMethods.TOKEN_ELEVATION elevation,
                        Marshal.SizeOf<NativeMethods.TOKEN_ELEVATION>(),
                        out _))
                {
                    return elevation.TokenIsElevated != 0;
                }
            }
            finally
            {
                NativeMethods.CloseHandle(tokenHandle);
            }
        }
        finally
        {
            NativeMethods.CloseHandle(processHandle);
        }

        return false;
    }

    private static async Task WaitForHotkeyReleaseAsync(CancellationToken ct)
    {
        const int maxWaitMs = 350;
        const int stepMs = 15;
        int elapsed = 0;

        while (elapsed < maxWaitMs)
        {
            ct.ThrowIfCancellationRequested();

            if (!IsAnyHotkeyModifierOrTriggerDown())
            {
                return;
            }

            await Task.Delay(stepMs, ct).ConfigureAwait(true);
            elapsed += stepMs;
        }

        // Si el usuario mantiene Shift/Ctrl/T presionados, libera virtualmente para evitar Ctrl+Shift+C.
        var releaseInputs = new[]
        {
            CreateKeyInput(NativeMethods.VK_LSHIFT, keyUp: true),
            CreateKeyInput(NativeMethods.VK_RSHIFT, keyUp: true),
            CreateKeyInput(NativeMethods.VK_LCONTROL, keyUp: true),
            CreateKeyInput(NativeMethods.VK_RCONTROL, keyUp: true),
            CreateKeyInput(NativeMethods.VK_T, keyUp: true)
        };
        NativeMethods.SendInput((uint)releaseInputs.Length, releaseInputs, Marshal.SizeOf<NativeMethods.INPUT>());
        await Task.Delay(25, ct).ConfigureAwait(true);
    }

    private static bool IsAnyHotkeyModifierOrTriggerDown()
    {
        return IsKeyDown(NativeMethods.VK_SHIFT) ||
               IsKeyDown(NativeMethods.VK_LSHIFT) ||
               IsKeyDown(NativeMethods.VK_RSHIFT) ||
               IsKeyDown(NativeMethods.VK_T);
    }

    private static bool IsKeyDown(int vk) => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;

    private static uint SendCtrlC()
    {
        var inputs = new[]
        {
            CreateKeyInput(NativeMethods.VK_LSHIFT, keyUp: true),
            CreateKeyInput(NativeMethods.VK_RSHIFT, keyUp: true),
            CreateKeyInput(NativeMethods.VK_CONTROL, keyUp: false),
            CreateKeyInput(NativeMethods.VK_C, keyUp: false),
            CreateKeyInput(NativeMethods.VK_C, keyUp: true),
            CreateKeyInput(NativeMethods.VK_CONTROL, keyUp: true)
        };

        return NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static NativeMethods.INPUT CreateKeyInput(ushort vk, bool keyUp)
    {
        return new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            U = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = vk,
                    wScan = 0,
                    dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0,
                    time = 0,
                    dwExtraInfo = nint.Zero
                }
            }
        };
    }

    private static async Task<bool> WaitForClipboardChangeAsync(uint sequenceBefore, CancellationToken ct)
    {
        const int maxWaitMs = 300;
        const int stepMs = 15;
        int elapsed = 0;

        while (elapsed < maxWaitMs)
        {
            ct.ThrowIfCancellationRequested();

            if (NativeMethods.GetClipboardSequenceNumber() != sequenceBefore)
            {
                return true;
            }

            await Task.Delay(stepMs, ct).ConfigureAwait(true);
            elapsed += stepMs;
        }

        return NativeMethods.GetClipboardSequenceNumber() != sequenceBefore;
    }

    private static async Task<string?> ReadClipboardTextWithRetryAsync(CancellationToken ct)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    return Clipboard.GetText(TextDataFormat.UnicodeText);
                }
                if (Clipboard.ContainsText())
                {
                    return Clipboard.GetText();
                }
                return null;
            }
            catch (ExternalException)
            {
                await Task.Delay(20, ct).ConfigureAwait(true);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static async Task<ClipboardSnapshot?> CaptureClipboardSnapshotAsync(CancellationToken ct)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                IDataObject? dataObject = Clipboard.GetDataObject();
                if (dataObject is null)
                {
                    return null;
                }

                var snapshot = new ClipboardSnapshot();

                foreach (string format in PreservedClipboardFormats)
                {
                    try
                    {
                        if (!dataObject.GetDataPresent(format, autoConvert: false))
                        {
                            continue;
                        }

                        object? value = dataObject.GetData(format, autoConvert: false);
                        if (value is null)
                        {
                            continue;
                        }

                        if (value is Stream stream)
                        {
                            var copy = new MemoryStream();
                            if (stream.CanSeek)
                            {
                                stream.Position = 0;
                            }
                            stream.CopyTo(copy);
                            copy.Position = 0;
                            snapshot.AddStream(format, copy);
                        }
                        else if (value is string[] files)
                        {
                            snapshot.AddFormat(format, (string[])files.Clone());
                        }
                        else
                        {
                            snapshot.AddFormat(format, value);
                        }
                    }
                    catch
                    {
                        // Ignora formatos individuales que no puedan leerse.
                    }
                }

                try
                {
                    if (Clipboard.ContainsImage())
                    {
                        using Image? image = Clipboard.GetImage();
                        if (image is not null)
                        {
                            snapshot.SetImage((Image)image.Clone());
                        }
                    }
                }
                catch
                {
                    // Ignora fallos al respaldar imagen.
                }

                if (!snapshot.HasContent)
                {
                    snapshot.Dispose();
                    return null;
                }

                return snapshot;
            }
            catch (ExternalException)
            {
                await Task.Delay(15, ct).ConfigureAwait(true);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static async Task RestoreClipboardSnapshotAsync(ClipboardSnapshot? snapshot, CancellationToken ct)
    {
        if (snapshot is null || !snapshot.HasContent)
        {
            return;
        }

        for (int attempt = 0; attempt < 3; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            var markerStreams = new List<MemoryStream>(ClipboardHistoryExclusionFormats.Length);
            try
            {
                var dataObj = new DataObject();

                foreach (KeyValuePair<string, object> kvp in snapshot.Formats)
                {
                    if (kvp.Value is MemoryStream ms)
                    {
                        ms.Position = 0;
                    }
                    dataObj.SetData(kvp.Key, autoConvert: false, kvp.Value);
                }

                if (snapshot.Image is not null)
                {
                    dataObj.SetData(DataFormats.Bitmap, autoConvert: true, snapshot.Image);
                }

                // Evitar duplicar entradas en historial Win+V y sincronización en la nube.
                foreach (string marker in ClipboardHistoryExclusionFormats)
                {
                    var zeroStream = new MemoryStream(BitConverter.GetBytes(0));
                    markerStreams.Add(zeroStream);
                    dataObj.SetData(marker, autoConvert: false, zeroStream);
                }

                Clipboard.SetDataObject(dataObj, copy: true, retryTimes: 3, retryDelay: 15);
                return;
            }
            catch (ExternalException)
            {
                await Task.Delay(20, ct).ConfigureAwait(true);
            }
            catch
            {
                return;
            }
            finally
            {
                foreach (MemoryStream stream in markerStreams)
                {
                    stream.Dispose();
                }
            }
        }
    }

    private sealed class ClipboardSnapshot : IDisposable
    {
        private readonly Dictionary<string, object> _formats = new(StringComparer.Ordinal);
        private readonly List<IDisposable> _ownedResources = [];

        public IReadOnlyDictionary<string, object> Formats => _formats;
        public Image? Image { get; private set; }
        public bool HasContent => _formats.Count > 0 || Image is not null;

        public void AddFormat(string format, object value)
        {
            _formats[format] = value;
        }

        public void AddStream(string format, MemoryStream stream)
        {
            _formats[format] = stream;
            _ownedResources.Add(stream);
        }

        public void SetImage(Image image)
        {
            Image?.Dispose();
            Image = image;
        }

        public void Dispose()
        {
            Image?.Dispose();
            Image = null;

            foreach (IDisposable resource in _ownedResources)
            {
                resource.Dispose();
            }
            _ownedResources.Clear();
            _formats.Clear();
        }
    }
}
