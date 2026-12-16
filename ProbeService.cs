using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OinkStatus;

public sealed class ProbeSnapshot
{
    public int Total;
    public int Reachable;
    public double? BestRttMs;
    public string? BestCandidate;
    public double[] Samples = Array.Empty<double>();
    public int ConsecutiveAllFail;
    public DateTime AllFailSinceUtc;
    public double LossPercent;

    public bool AnyReachable => Reachable > 0;
}

/// <summary>
/// 每 1 秒对 Oink addresses.json 里的候选地址做并发 TCP 探测（800ms 超时），
/// 得到毫秒级 RTT、60 秒延迟样本与丢包率。
/// </summary>
public sealed class ProbeService : IDisposable
{
    private const int Window = 60;
    private const int TimeoutMs = 800;

    private readonly string _addressesPath;
    private readonly object _gate = new object();
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();
    private readonly Queue<double> _samples = new Queue<double>();

    private List<(string Host, int Port)> _candidates = new List<(string, int)>();
    private DateTime _candidatesLoadedUtc = DateTime.MinValue;

    private double? _bestRtt;
    private string? _bestCand;
    private int _reachable;
    private int _total;
    private int _allFail;
    private DateTime _allFailSince;

    public ProbeService(string? addressesPath = null)
    {
        _addressesPath = addressesPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Oink", "addresses.json");
    }

    public void Start()
    {
        Task.Run(() => LoopAsync(_cts.Token));
    }

    public ProbeSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            var arr = _samples.ToArray();
            int fails = arr.Count(v => v <= 0);
            return new ProbeSnapshot
            {
                Total = _total,
                Reachable = _reachable,
                BestRttMs = _bestRtt,
                BestCandidate = _bestCand,
                Samples = arr,
                ConsecutiveAllFail = _allFail,
                AllFailSinceUtc = _allFailSince,
                LossPercent = arr.Length == 0 ? 0 : fails * 100.0 / arr.Length,
            };
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                if (_candidates.Count == 0 || (DateTime.UtcNow - _candidatesLoadedUtc).TotalSeconds >= 30)
                    LoadCandidates();

                if (_candidates.Count > 0)
                {
                    var snapshot = _candidates;
                    var results = await Task.WhenAll(
                        snapshot.Select(c => ProbeOneAsync(c.Host, c.Port, TimeoutMs, ct))).ConfigureAwait(false);

                    double? best = null;
                    string? bestCand = null;
                    for (int i = 0; i < results.Length; i++)
                    {
                        if (results[i] is double r && (best == null || r < best.Value))
                        {
                            best = r;
                            bestCand = $"{snapshot[i].Host}:{snapshot[i].Port}";
                        }
                    }

                    lock (_gate)
                    {
                        _total = snapshot.Count;
                        _reachable = results.Count(r => r.HasValue);
                        _bestRtt = best;
                        _bestCand = bestCand;
                        _samples.Enqueue(best ?? 0);
                        while (_samples.Count > Window) _samples.Dequeue();
                        if (best.HasValue)
                        {
                            _allFail = 0;
                        }
                        else
                        {
                            if (_allFail == 0) _allFailSince = DateTime.UtcNow;
                            _allFail++;
                        }
                    }
                }
            }
            catch
            {
            }

            int wait = (int)(1000 - sw.ElapsedMilliseconds);
            if (wait < 50) wait = 50;
            try
            {
                await Task.Delay(wait, ct).ConfigureAwait(false);
            }
            catch
            {
                break;
            }
        }
    }

    private void LoadCandidates()
    {
        _candidatesLoadedUtc = DateTime.UtcNow;
        try
        {
            if (!File.Exists(_addressesPath))
            {
                _candidates = new List<(string, int)>();
                return;
            }
            using var doc = JsonDocument.Parse(File.ReadAllText(_addressesPath));
            var list = new List<(string, int)>();
            var seen = new HashSet<string>();
            if (doc.RootElement.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in entries.EnumerateArray())
                {
                    if (!e.TryGetProperty("ipv4", out var ip) || !e.TryGetProperty("port", out var port)) continue;
                    string? host = ip.GetString();
                    int p = port.GetInt32();
                    if (string.IsNullOrWhiteSpace(host) || p <= 0 || p > 65535) continue;
                    if (seen.Add($"{host}:{p}")) list.Add((host!, p));
                }
            }
            _candidates = list;
        }
        catch
        {
        }
    }

    private static async Task<double?> ProbeOneAsync(string host, int port, int timeoutMs, CancellationToken ct)
    {
        using var client = new TcpClient();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        var sw = Stopwatch.StartNew();
        try
        {
            await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
