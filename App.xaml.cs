using System;
using System.Windows;
using ImgViewer.Services;

namespace ImgViewer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, ex) =>
        {
            Debug.Log("UIEX: " + ex.Exception);
            // Out of memory (most often a WPF bitmap or the render channel while the system's commit limit is exhausted):
            // free the caches and keep going instead of ending the app; a state that keeps failing still ends.
            if (MemoryGuard.IsOom(ex.Exception) && MemoryGuard.MaySurviveOom())
            {
                try
                {
                    if (MainWindow is ImgViewer.MainWindow w) w.ReleaseMemory();
                    else MemoryGuard.CollectNow();
                    ex.Handled = true;
                    return;
                }
                catch (Exception e2)
                {
                    Debug.Log("UIEX: memory release failed: " + e2.Message);
                }
            }
            ex.Handled = false;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Debug.Log("DOMEX: " + ex.ExceptionObject);
        base.OnStartup(e);

        // The privacy policy must be accepted before the app opens (first start, or a new policy version).
        if (!PrivacyPolicy.IsAccepted(SettingsStore.Load()))
        {
            var mode = ShutdownMode;
            ShutdownMode = ShutdownMode.OnExplicitShutdown; // closing the policy window must not end the app by itself
            bool accepted = new PrivacyWindow(mustAccept: true).ShowDialog() == true;
            Debug.Log("PRIVACY: " + (accepted ? "accepted " : "declined ") + PrivacyPolicy.Version);
            if (!accepted)
            {
                Shutdown();
                return;
            }
            SettingsStore.Save(PrivacyPolicy.Accept(SettingsStore.Load(), DateTime.Now));
            ShutdownMode = mode;
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Show();

        if (Environment.GetEnvironmentVariable("PE_OPEN_PLUGINS") == "1")
        {
            Debug.Log("PLUGINS-WINDOW: opening (test hook)");
            new PluginsWindow { Owner = main, Topmost = true }.Show();
        }
    }
}
