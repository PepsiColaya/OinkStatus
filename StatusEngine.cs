using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace OinkStatus;

/// <summary>
/// 聚合 Oink 日志事件、主动探测与进程状态，输出 UI 直接消费的 Snapshot。
/// </summary>
public sealed class StatusEngine : IDisposable
{
    private readonly LogTailer _log;
    private readonly ProbeService _probe;
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();
    private volatile bool _oinkRunning;

    public bool ShowLatency { get; set; } = true;
    public bool ShowDisconnects { get; set; } = true;

    public StatusEngine()
    {
        var loc = OinkLocator.Resolve();
        _log = new LogTailer(loc.LogsDir);
        _probe = new ProbeService(loc.AddressesPath);
        _log.Start();
        _probe.Start();
        Task.Run(() => ProcessLoop(_cts.Token));
    }

    private async Task ProcessLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var procs = Process.GetProcessesByName("oink");
                bool running = procs.Length > 0;
                foreach (var p in procs) p.Dispose();
                _oinkRunning = running;
            }
            catch
            {
            }
            try
            {
                await Task.Delay(1500, ct).ConfigureAwait(false);
            }
            catch
            {
                break;
            }
        }
    }

    private static string ReasonText(string? reason) => reason switch
    {
        "heartbeat_timeout" => "心跳超时",
        "dial_failed" => "拨号失败",
        "dial" => "拨号中",
        "ready" => "已就绪",
        "accepted" => "对端接入",
        "stopped" => "已停止",
        _ => string.IsNullOrEmpty(reason) ? "连接中断" : reason!,
    };

    private static string FormatMs(double ms) => ms < 10 ? $"{ms:0.0} ms" : $"{ms:0} ms";

    public Snapshot BuildSnapshot()
    {
        DateTime now = DateTime.UtcNow;
        var log = _log.GetSnapshot();
        var probe = _probe.GetSnapshot();
        int today = log.DisconnectsToday;
        string? lat = probe.BestRttMs is double r ? FormatMs(r) : null;
        string countDetail = ShowDisconnects ? $"今日断线 {today} 次" : "";
        string countSuffix = ShowDisconnects ? $" · 今日断线 {today} 次" : "";
        string cursorCount = ShowDisconnects && today > 0 ? $" · 断线 {today}" : "";

        if (!_oinkRunning)
        {
            return new Snapshot
            {
                State = DisplayState.Idle,
                Label = "未运行",
                Detail = "Oink 未启动" + countSuffix,
                CursorText = "Oink 未运行",
                Samples = probe.Samples,
                DisconnectsToday = today,
                Tooltip = "Oink 未运行",
            };
        }

        if (log.Paused)
        {
            return Make(DisplayState.Paused, "已暂停", "共享已暂停" + countSuffix,
                "已暂停", null, probe, today, null, "已暂停 · 共享已暂停");
        }

        string path = log.LastPath ?? "";
        bool online = path == "direct" || path == "relay" ||
                      (path.Length > 0 && path != "establishing" && path != "offline" && path != "stopped");

        if (path == "stopped")
        {
            return Make(DisplayState.Idle, "已停止", countDetail, "已停止", null, probe, today, null, "已停止");
        }

        if (online)
        {
            // 日志说在线，但主动探测连续 2 次全失败 -> 提前预警
            if (probe.Total > 0 && probe.ConsecutiveAllFail >= 2)
            {
                double wsec = Math.Max(0, (now - probe.AllFailSinceUtc).TotalSeconds);
                return Make(DisplayState.Warning, "链路异常", "探测失败" + countSuffix,
                    $"链路异常 {(int)wsec}s", null, probe, today, null, $"链路异常 {(int)wsec}s");
            }

            string label = path == "direct" ? "直连" : "在线";
            string cursor = (ShowLatency ? (lat ?? label) : label) + cursorCount;
            string tip = lat != null ? $"{label} · {lat}{countSuffix}" : $"{label}{countSuffix}";
            return Make(DisplayState.Online, label, countDetail, cursor, probe.BestRttMs, probe, today, null, tip);
        }

        if (path == "establishing" || path == "offline")
        {
            DateTime since = log.DownSinceUtc ?? (log.LastPathUtc != default ? log.LastPathUtc : now);
            double secs = Math.Max(0, (now - since).TotalSeconds);
            string reason = ReasonText(log.LastReason);
            int si = (int)secs;

            if (path == "offline" && secs >= 20)
            {
                return Make(DisplayState.Offline, "已断开", reason + countSuffix,
                    $"已断开 {si}s", null, probe, today, secs, $"已断开 · {reason} · {si}s");
            }

            string detail = (path == "establishing" ? "拨号中" : reason) + countSuffix;
            return Make(DisplayState.Reconnecting, "重连中", detail,
                $"重连中 {si}s", null, probe, today, secs, $"重连中 · {reason} · {si}s");
        }

        // 今日日志里还没有 path_transition，退回用探测结果判断
        if (probe.AnyReachable)
        {
            string cursor = (ShowLatency ? (lat ?? "在线") : "在线") + cursorCount;
            string tip = lat != null ? $"直连 · {lat}{countSuffix}" : $"直连{countSuffix}";
            return Make(DisplayState.Online, "直连", countDetail, cursor, probe.BestRttMs, probe, today, null, tip);
        }
        if (probe.Total > 0)
        {
            return Make(DisplayState.Idle, "未连接", "等待链路" + countSuffix,
                "未连接", null, probe, today, null, "未连接");
        }
        return Make(DisplayState.Idle, "等待中", "等待 Oink 链路" + countSuffix,
            "Oink 运行中", null, probe, today, null, "等待 Oink 链路");
    }

    private static Snapshot Make(DisplayState state, string label, string detail, string cursorText,
        double? latencyMs, ProbeSnapshot probe, int today, double? offlineSecs, string tooltip)
    {
        return new Snapshot
        {
            State = state,
            Label = label,
            Detail = detail,
            CursorText = cursorText,
            LatencyMs = latencyMs,
            Samples = probe.Samples,
            DisconnectsToday = today,
            OfflineSeconds = offlineSecs ?? 0,
            Tooltip = tooltip,
        };
    }

    public void Dispose()
    {
        _cts.Cancel();
        _log.Dispose();
        _probe.Dispose();
        _cts.Dispose();
    }
}
