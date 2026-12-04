namespace TraductorRapido.Interop;

/// <summary>
/// Ventana oculta de mensajes Win32 para registrar el atajo global Ctrl + Shift + T.
/// </summary>
public sealed class GlobalHotkeyWindow : NativeWindow, IDisposable
{
    private const int HotkeyId = 0x5452; // 'TR'
    private bool _disposed;

    public bool IsRegistered { get; private set; }

    public event EventHandler? HotkeyPressed;

    public GlobalHotkeyWindow()
    {
        CreateHandle(new CreateParams
        {
            Caption = "TraductorRapidoHotkeySink"
        });

        IsRegistered = NativeMethods.RegisterHotKey(
            Handle,
            HotkeyId,
            NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
            (uint)Keys.T);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (Handle != nint.Zero)
        {
            if (IsRegistered)
            {
                NativeMethods.UnregisterHotKey(Handle, HotkeyId);
                IsRegistered = false;
            }
            DestroyHandle();
        }
    }
}
