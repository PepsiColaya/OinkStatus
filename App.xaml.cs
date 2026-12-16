using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;

namespace OinkStatus;

public partial class App : Application
{
    private Mutex? _mutex;
    private Timer? _dumpTimer;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = Environment.GetCommandLineArgs();
        if (args.Length >= 2 && args[1] == "--dump")
        {
            RunDump(args.Length >= 3 ? args[2] : Path.Combine(Path.GetTempPath(), "oinkstatus-dump.txt"));
            return;
        }

        _mutex = new Mutex(true, "OinkStatus_SingleInstance", out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }
        var win = new MainWindow();
        win.Show();
    }

    private void RunDump(string outPath)
    {
        Log("dump enter " + outPath);
        var cfg = new ConfigStore().Load();
        var engine = new StatusEngine { ShowLatency = cfg.ShowLatency, ShowDisconnects = cfg.ShowDisconnects };
        Log("engine created");
        _dumpTimer = new Timer(_ =>
        {
            Log("timer fired");
            try
            {
                var s = engine.BuildSnapshot();
                Log("snapshot built");
                var lines = new List<string>
                {
                    $"State={s.State}",
                    $"Label={s.Label}",
                    $"Detail={s.Detail}",
                    $"CursorText={s.CursorText}",
                    $"LatencyMs={s.LatencyMs}",
                    $"Samples={s.Samples.Length}",
                    $"DisconnectsToday={s.DisconnectsToday}",
                    $"Tooltip={s.Tooltip}",
                };
                File.WriteAllLines(outPath, lines);
                Log("dump written");
            }
            catch (Exception ex)
            {
                Log("dump error " + ex);
                File.WriteAllText(outPath, "ERROR " + ex);
            }
            engine.Dispose();
            Log("engine disposed");
            Dispatcher.Invoke(() => Shutdown());
        }, null, 3500, Timeout.Infinite);
    }

    private static void Log(string msg)
    {
        try
        {
            File.AppendAllText(Path.Combine(ConfigStore.Dir, "startup.log"),
                $"{DateTime.Now:HH:mm:ss.fff} | {msg}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
