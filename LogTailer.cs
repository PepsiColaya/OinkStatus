using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OinkStatus;

public sealed class LogSnapshot
{
    public string? LastPath;
    public string? LastReason;
    public DateTime LastPathUtc;
    public DateTime LastLinkLostUtc;
    public DateTime? DownSinceUtc;
    public DateTime LastDialUtc;
    public int DisconnectsToday;
    public string? FileName;
    public bool Paused;
    public DateTime PausedSinceUtc;
}

/// <summary>
/// 只读增量跟踪 Oink 日志（%LOCALAPPDATA%\Oink\Logs\oink.YYYY-MM-DD.log，文件名为 UTC 日期）。
/// 提取 path_transition / link_lost / candidate_dial 三类事件，150ms 轮询一次。
/// </summary>
public sealed class LogTailer : IDisposable
{
    private static readonly Regex PathRe = new Regex(
        @"network_path=""([^""]*)""\s+via_id=""[^""]*""\s+initiator=""[^""]*""\s+reason=""([^""]*)""",
        RegexOptions.Compiled);

    private readonly string _dir;
    private readonly object _gate = new object();
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();

    private string? _lastPath;
    private string? _lastReason;
    private DateTime _lastPathUtc;
    private DateTime _lastLinkLostUtc;
    private DateTime _lastDialUtc;
    private DateTime? _downSince;
    private int _disconnectsToday;
    private DateTime _countDay = DateTime.Today;
    private bool _paused;
    private DateTime _pausedSince;

    private string? _file;
    private long _offset;

    public LogTailer(string? logDir = null)
    {
        _dir = logDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Oink", "Logs");
    }

    public void Start()
    {
        Task.Run(() => LoopAsync(_cts.Token));
    }

    public LogSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new LogSnapshot
            {
                LastPath = _lastPath,
                LastReason = _lastReason,
                LastPathUtc = _lastPathUtc,
                LastLinkLostUtc = _lastLinkLostUtc,
                DownSinceUtc = _downSince,
                LastDialUtc = _lastDialUtc,
                DisconnectsToday = _disconnectsToday,
                FileName = _file,
                Paused = _paused,
                PausedSinceUtc = _pausedSince,
            };
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        try
        {
            await Task.Run(InitialScan, ct).ConfigureAwait(false);
        }
        catch
        {
        }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                PollOnce();
            }
            catch
            {
            }
            try
            {
                await Task.Delay(150, ct).ConfigureAwait(false);
            }
            catch
            {
                break;
            }
        }
    }

    private string FileFor(DateTime utcDate) => Path.Combine(_dir, $"oink.{utcDate:yyyy-MM-dd}.log");

    private void InitialScan()
    {
        var todayUtc = DateTime.UtcNow.Date;
        // 本地 00:00-08:00 的断线记录会落在前一个 UTC 日期的文件里，只用于计数
        var prev = FileFor(todayUtc.AddDays(-1));
        if (File.Exists(prev)) ScanFile(prev, countOnly: true);
        var cur = FileFor(todayUtc);
        _file = cur;
        if (File.Exists(cur)) ScanFile(cur, countOnly: false);
    }

    private void ScanFile(string path, bool countOnly)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buf = new byte[1 << 20];
        var pending = new List<byte>(4096);
        long consumed = 0;
        int n;
        while ((n = fs.Read(buf, 0, buf.Length)) > 0)
        {
            int start = 0;
            for (int i = 0; i < n; i++)
            {
                if (buf[i] != (byte)'\n') continue;
                if (i > start) pending.AddRange(new ArraySegment<byte>(buf, start, i - start));
                ProcessLine(Encoding.UTF8.GetString(pending.ToArray()), countOnly);
                pending.Clear();
                start = i + 1;
            }
            if (start < n) pending.AddRange(new ArraySegment<byte>(buf, start, n - start));
            consumed += n;
            if (pending.Count > (4 << 20)) pending.Clear();
        }
        if (!countOnly) _offset = consumed - pending.Count;
    }

    private void PollOnce()
    {
        if (DateTime.Today != _countDay)
        {
            lock (_gate)
            {
                _countDay = DateTime.Today;
                _disconnectsToday = 0;
            }
        }

        string cur = FileFor(DateTime.UtcNow.Date);
        if (!string.Equals(cur, _file, StringComparison.OrdinalIgnoreCase))
        {
            _file = cur;
            _offset = 0;
        }
        if (!File.Exists(cur)) return;

        using var fs = new FileStream(cur, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length < _offset) _offset = 0;
        if (fs.Length <= _offset) return;

        fs.Seek(_offset, SeekOrigin.Begin);
        var buf = new byte[Math.Min(1 << 20, fs.Length - _offset)];
        int n = fs.Read(buf, 0, buf.Length);
        if (n <= 0) return;

        int lastNl = Array.LastIndexOf(buf, (byte)'\n', n - 1);
        if (lastNl < 0)
        {
            ProcessLine(Encoding.UTF8.GetString(buf, 0, n), countOnly: false);
            _offset += n;
            return;
        }

        string text = Encoding.UTF8.GetString(buf, 0, lastNl + 1);
        _offset += lastNl + 1;
        int p = 0;
        while (p < text.Length)
        {
            int nl = text.IndexOf('\n', p);
            if (nl < 0) break;
            ProcessLine(text.Substring(p, nl - p).TrimEnd('\r'), countOnly: false);
            p = nl + 1;
        }
    }

    private void ProcessLine(string line, bool countOnly)
    {
        if (line.Length < 40) return;

        // 暂停/恢复共享：
        //   暂停 -> "hotkey: toggle sharing enabled=false"（随后 HookRemove）
        //   恢复 -> "NativeInputLifecycle ... kind: HookInstall"（或 toggle sharing enabled=true）
        bool isToggle = line.Contains("toggle sharing", StringComparison.Ordinal);
        bool isHookInstall = !isToggle &&
                             line.Contains("NativeInputLifecycle", StringComparison.Ordinal) &&
                             line.Contains("kind: HookInstall", StringComparison.Ordinal);
        if (isToggle || isHookInstall)
        {
            if (countOnly) return;
            DateTime pts = ParseTs(line);
            if (pts == default) return;
            lock (_gate)
            {
                if (isToggle)
                {
                    if (line.Contains("enabled=false", StringComparison.Ordinal))
                    {
                        if (!_paused)
                        {
                            _paused = true;
                            _pausedSince = pts;
                        }
                    }
                    else if (line.Contains("enabled=true", StringComparison.Ordinal))
                    {
                        _paused = false;
                    }
                }
                else
                {
                    _paused = false;
                }
            }
            return;
        }

        bool isPath = line.Contains("kind=\"path_transition\"", StringComparison.Ordinal);
        bool isLost = !isPath && line.Contains("kind=\"link_lost\"", StringComparison.Ordinal);

        if (!isPath && !isLost)
        {
            if (!countOnly && line.Contains("kind=\"candidate_dial\"", StringComparison.Ordinal))
            {
                var dts = ParseTs(line);
                if (dts != default)
                {
                    lock (_gate) _lastDialUtc = dts;
                }
            }
            return;
        }

        DateTime ts = ParseTs(line);
        if (ts == default) return;

        if (isLost)
        {
            var localDate = ts.ToLocalTime().Date;
            lock (_gate)
            {
                if (localDate == _countDay) _disconnectsToday++;
                if (!countOnly)
                {
                    _lastLinkLostUtc = ts;
                    if (_downSince == null) _downSince = ts;
                }
            }
            return;
        }

        if (countOnly) return;
        var m = PathRe.Match(line);
        if (!m.Success) return;

        string path = m.Groups[1].Value;
        string reason = m.Groups[2].Value;
        lock (_gate)
        {
            _lastPath = path;
            _lastReason = reason;
            _lastPathUtc = ts;
            if (path == "direct" || path == "relay") _downSince = null;
            else if (path == "offline")
            {
                if (_downSince == null) _downSince = ts;
            }
            else if (path == "stopped") _downSince = null;
        }
    }

    private static DateTime ParseTs(string line)
    {
        int sp = line.IndexOf(' ');
        string tok = sp > 0 ? line.Substring(0, sp) : line;
        return DateTimeOffset.TryParse(
            tok,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var dto)
            ? dto.UtcDateTime
            : default;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
