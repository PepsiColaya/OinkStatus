using System;
using System.Collections.Generic;
using System.IO;

namespace OinkStatus;

/// <summary>
/// 自动定位 Oink 的用户数据目录（日志与 addresses.json 所在位置）。
/// Oink 默认把数据放在 %LOCALAPPDATA%\Oink，与安装盘符无关；
/// 也兼容 %APPDATA%\Oink、%ProgramData%\Oink，并支持环境变量 OINKSTATUS_OINK_DIR 手动覆盖。
/// </summary>
public static class OinkLocator
{
    public sealed class Location
    {
        public string DataDir { get; init; } = "";
        public string LogsDir { get; init; } = "";
        public string AddressesPath { get; init; } = "";
        public bool Found { get; init; }
    }

    public static Location Resolve()
    {
        var candidates = new List<string>();
        string? env = Environment.GetEnvironmentVariable("OINKSTATUS_OINK_DIR");
        if (!string.IsNullOrWhiteSpace(env)) candidates.Add(env!);

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        if (!string.IsNullOrWhiteSpace(local)) candidates.Add(Path.Combine(local, "Oink"));
        if (!string.IsNullOrWhiteSpace(roaming)) candidates.Add(Path.Combine(roaming, "Oink"));
        if (!string.IsNullOrWhiteSpace(programData)) candidates.Add(Path.Combine(programData, "Oink"));

        foreach (var dir in candidates)
        {
            string logs = Path.Combine(dir, "Logs");
            string addr = Path.Combine(dir, "addresses.json");
            if (Directory.Exists(logs) || File.Exists(addr))
            {
                return new Location { DataDir = dir, LogsDir = logs, AddressesPath = addr, Found = true };
            }
        }

        string fallback = candidates.Count > 0 ? candidates[0] : Path.Combine(local, "Oink");
        return new Location
        {
            DataDir = fallback,
            LogsDir = Path.Combine(fallback, "Logs"),
            AddressesPath = Path.Combine(fallback, "addresses.json"),
            Found = false,
        };
    }
}
