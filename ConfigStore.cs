using System;
using System.IO;
using System.Text.Json;

namespace OinkStatus;

public sealed class AppConfig
{
    public string Mode { get; set; } = "cursor";
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Opacity { get; set; } = 0.85;
    public double Scale { get; set; } = 1.0;
    public bool Locked { get; set; }
    public bool ClickThrough { get; set; }
    public bool Topmost { get; set; } = true;
    public bool ShowLatency { get; set; } = true;
    public bool ShowDisconnects { get; set; } = true;
    public bool Autostart { get; set; } = true;
}

public sealed class ConfigStore
{
    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OinkStatus");
    public static readonly string FilePath = Path.Combine(Dir, "config.json");

    public AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(
                    File.ReadAllText(FilePath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (cfg != null)
                {
                    Normalize(cfg);
                    return cfg;
                }
            }
        }
        catch
        {
        }
        return new AppConfig();
    }

    private static void Normalize(AppConfig c)
    {
        if (c.Mode != "cursor" && c.Mode != "fixed") c.Mode = "cursor";
        if (double.IsNaN(c.Opacity) || c.Opacity < 0.2 || c.Opacity > 1.0) c.Opacity = 0.85;
        if (double.IsNaN(c.Scale) || c.Scale < 0.5 || c.Scale > 3.0) c.Scale = 1.0;
        if (c.Left is double l && (double.IsNaN(l) || double.IsInfinity(l))) c.Left = null;
        if (c.Top is double t && (double.IsNaN(t) || double.IsInfinity(t))) c.Top = null;
    }

    public void Save(AppConfig c)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(c, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
        }
    }
}
