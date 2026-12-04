using System.Collections.Specialized;
using System.Runtime.InteropServices;

namespace TraductorRapido.Interop;

/// <summary>
/// Captura el texto seleccionado en la ventana activa simulando Ctrl+C de forma segura
/// y restaurando el contenido previo del portapapeles.
/// </summary>
public sealed class SelectionCaptureService
{
    private bool _isCapturing;

    public async Task<string?> CaptureSelectedTextAsync()
    {
        if (_isCapturing)
        {
            return null;
        }

        _isCapturing = true;
        try
        {
            await WaitForHotkeyReleaseAsync().ConfigureAwait(true);

            ClipboardSnapshot? snapshot = CaptureClipboardSnapshot();
            uint sequenceBefore = NativeMethods.GetClipboardSequenceNumber();

            SendCtrlC();

            bool changed = await WaitForClipboardChangeAsync(sequenceBefore).ConfigureAwait(true);
            if (!changed)
            {
                return null;
            }

            string? captured = ReadClipboardTextWithRetry();
            RestoreClipboardSnapshot(snapshot);

            return string.IsNullOrWhiteSpace(captured) ? null : captured.Trim();
        }
        finally
        {
            _isCapturing = false;
        }
    }

    private static async Task WaitForHotkeyReleaseAsync()
    {
        const int maxWaitMs = 350;
        const int stepMs = 15;
        int elapsed = 0;

        while (elapsed < maxWaitMs)
        {
            if (!IsAnyHotkeyModifierOrTriggerDown())
            {
                return;
            }

            await Task.Delay(stepMs).ConfigureAwait(true);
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
        await Task.Delay(25).ConfigureAwait(true);
    }

    private static bool IsAnyHotkeyModifierOrTriggerDown()
    {
        return IsKeyDown(NativeMethods.VK_SHIFT) ||
               IsKeyDown(NativeMethods.VK_LSHIFT) ||
               IsKeyDown(NativeMethods.VK_RSHIFT) ||
               IsKeyDown(NativeMethods.VK_T);
    }

    private static bool IsKeyDown(int vk) => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;

    private static void SendCtrlC()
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

        NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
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

    private static async Task<bool> WaitForClipboardChangeAsync(uint sequenceBefore)
    {
        const int maxWaitMs = 300;
        const int stepMs = 15;
        int elapsed = 0;

        while (elapsed < maxWaitMs)
        {
            if (NativeMethods.GetClipboardSequenceNumber() != sequenceBefore)
            {
                return true;
            }

            await Task.Delay(stepMs).ConfigureAwait(true);
            elapsed += stepMs;
        }

        return NativeMethods.GetClipboardSequenceNumber() != sequenceBefore;
    }

    private static string? ReadClipboardTextWithRetry()
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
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
                Thread.Sleep(20);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static ClipboardSnapshot? CaptureClipboardSnapshot()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    return new ClipboardSnapshot(Text: Clipboard.GetText(TextDataFormat.UnicodeText));
                }

                if (Clipboard.ContainsFileDropList())
                {
                    StringCollection files = Clipboard.GetFileDropList();
                    var copy = new StringCollection();
                    foreach (string? item in files)
                    {
                        if (item is not null)
                        {
                            copy.Add(item);
                        }
                    }
                    return new ClipboardSnapshot(FileDropList: copy);
                }

                if (Clipboard.ContainsImage())
                {
                    Image? image = Clipboard.GetImage();
                    if (image is not null)
                    {
                        return new ClipboardSnapshot(Image: (Image)image.Clone());
                    }
                }

                return null;
            }
            catch (ExternalException)
            {
                Thread.Sleep(15);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static void RestoreClipboardSnapshot(ClipboardSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return;
        }

        try
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (snapshot.Text is not null)
                    {
                        Clipboard.SetText(snapshot.Text, TextDataFormat.UnicodeText);
                    }
                    else if (snapshot.FileDropList is { Count: > 0 })
                    {
                        Clipboard.SetFileDropList(snapshot.FileDropList);
                    }
                    else if (snapshot.Image is not null)
                    {
                        Clipboard.SetImage(snapshot.Image);
                    }
                    return;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(20);
                }
            }
        }
        finally
        {
            snapshot.Image?.Dispose();
        }
    }

    private sealed record ClipboardSnapshot(
        string? Text = null,
        StringCollection? FileDropList = null,
        Image? Image = null);
}
