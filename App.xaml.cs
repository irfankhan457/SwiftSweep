using System.Windows;
using SwiftSweep.Services;

namespace SwiftSweep
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (e.Args != null && e.Args.Length > 0 && e.Args[0] == "--elevated-clean")
            {
                Shutdown(SafeCleaner.RunElevatedCleanup(e.Args));
                return;
            }
            if (e.Args != null && System.Array.Exists(e.Args, a => a == "--scheduled-cleanup"))
            {
                try { ScheduledCleanupRunner.Run(); }
                finally { Shutdown(); }
                return;
            }

            new MainWindow().Show();
        }
    }
}
