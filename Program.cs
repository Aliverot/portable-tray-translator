using System.Diagnostics;
using TraductorRapido.UI;

namespace TraductorRapido;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\TraductorRapido_SingleInstance_Mutex";
    internal const string ActivateEventName = @"Local\TraductorRapido_ActivateEvent";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            SignalExistingInstance();
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += OnThreadException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

        ApplicationConfiguration.Initialize();

        using var activateEvent = new EventWaitHandle(
            initialState: false,
            EventResetMode.AutoReset,
            ActivateEventName);

        using var context = new TrayApplicationContext();

        RegisteredWaitHandle? registeredWait = null;
        try
        {
            registeredWait = ThreadPool.RegisterWaitForSingleObject(
                activateEvent,
                (_, timedOut) =>
                {
                    if (!timedOut)
                    {
                        context.RequestActivateFromExternalInstance();
                    }
                },
                state: null,
                millisecondsTimeOutInterval: Timeout.Infinite,
                executeOnlyOnce: false);

            Application.Run(context);
        }
        finally
        {
            registeredWait?.Unregister(null);
            Application.ThreadException -= OnThreadException;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        }
    }

    private static void SignalExistingInstance()
    {
        try
        {
            using EventWaitHandle existingEvent = EventWaitHandle.OpenExisting(ActivateEventName);
            existingEvent.Set();
        }
        catch
        {
            // La instancia previa pudo estar iniciando o cerrándose; salir limpiamente.
        }
    }

    private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
    {
        Debug.WriteLine($"[TraductorRapido] Excepción en hilo UI: {e.Exception}");
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Debug.WriteLine($"[TraductorRapido] Excepción no controlada: {e.ExceptionObject}");
    }
}
