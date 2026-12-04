using TraductorRapido.UI;

namespace TraductorRapido;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\TraductorRapido_SingleInstance_Mutex";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        using var context = new TrayApplicationContext();
        Application.Run(context);
    }
}
