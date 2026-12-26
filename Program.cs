namespace CustomDock;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, _) => WinApi.RestoreTaskbar();
        Application.ThreadException += (_, _) => WinApi.RestoreTaskbar();
        Application.ApplicationExit += (_, _) => WinApi.RestoreTaskbar();

        ApplicationConfiguration.Initialize();

        try
        {
            Application.Run(new DockForm());
        }
        finally
        {
            WinApi.RestoreTaskbar();
        }
    }
}