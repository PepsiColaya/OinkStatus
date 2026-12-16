namespace OinkStatus;

public enum DisplayState
{
    Online,
    Reconnecting,
    Warning,
    Offline,
    Paused,
    Idle,
}

public sealed class Snapshot
{
    public DisplayState State { get; init; }
    public string Label { get; init; } = "";
    public string Detail { get; init; } = "";
    public string CursorText { get; init; } = "";
    public double? LatencyMs { get; init; }
    public double[] Samples { get; init; } = System.Array.Empty<double>();
    public int DisconnectsToday { get; init; }
    public string Tooltip { get; init; } = "";
    public double OfflineSeconds { get; init; }
}
