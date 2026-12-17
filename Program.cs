using PhoenixToolkit;
using PhoenixToolkit.Services;

namespace PhoenixToolkit;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        var launchArgs = RuntimeModeService.Initialize(args);
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        ProtocolActivationService.EnsureRegistered();
        InstallActivationService.Initialize();

        if (ProtocolActivationService.TryHandleLaunchArgs(launchArgs))
            return;

        // CLI mode: --fetch or --cleanup (called by scheduled tasks, no GUI)
        if (launchArgs.Length > 0)
        {
            var config = ConfigService.Load();

            switch (launchArgs[0].ToLowerInvariant())
            {
                case "--fetch":
                    FetchService.Execute(config);
                    return;

                case "--cleanup":
                    CleanupService.RunConfigured(config, "计划任务 / --cleanup");
                    return;
            }
        }

        if (InstallActivationService.HandleStartupActivationIfNeeded())
            return;

        // GUI mode
        Application.Run(new MainForm());
    }
}
