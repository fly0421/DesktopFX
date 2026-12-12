using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using DesktopFX.Models;
using DesktopFX.Services;

namespace DesktopFX;

public partial class App : Application
{
    private EffectHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Write(args.ExceptionObject as Exception);

        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.SignalExisting();
            Shutdown();
            return;
        }

        bool firstRun = !SettingsStore.Exists;

        _host = new EffectHost();
        SingleInstance.Listen(() => Dispatcher.BeginInvoke(new Action(() => _host?.ShowSettings())));
        _host.Start();

        bool openSettings = firstRun || e.Args.Any(a => string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase));
        if (openSettings)
        {
            Dispatcher.BeginInvoke(new Action(() => _host.ShowSettings()), DispatcherPriority.ApplicationIdle);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write(e.Exception);
        e.Handled = true;
    }
}
