using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace OinkStatus;

public partial class MainWindow : Window
{
    private static readonly SolidColorBrush GreenBrush = Freeze(Color.FromRgb(0x63, 0x99, 0x22));
    private static readonly SolidColorBrush AmberBrush = Freeze(Color.FromRgb(0xBA, 0x75, 0x17));
    private static readonly SolidColorBrush RedBrush = Freeze(Color.FromRgb(0xE2, 0x4B, 0x4A));
    private static readonly SolidColorBrush GrayBrush = Freeze(Color.FromRgb(0x88, 0x87, 0x80));
    private static readonly SolidColorBrush DarkText = Freeze(Color.FromRgb(0x2C, 0x2C, 0x2A));
    private static readonly SolidColorBrush RedText = Freeze(Color.FromRgb(0xA3, 0x2D, 0x2D));
    private static readonly SolidColorBrush GrayText = Freeze(Color.FromRgb(0x5F, 0x5E, 0x5A));

    private readonly ConfigStore _store = new ConfigStore();
    private readonly AppConfig _cfg;
    private readonly StatusEngine _engine;
    private readonly DispatcherTimer _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _cursorTimer = new DispatcherTimer(DispatcherPriority.Render)
    {
        Interval = TimeSpan.FromMilliseconds(16),
    };

    private TrayController? _tray;
    private IntPtr _hwnd;
    private bool _breathing;
    private DisplayState _lastState = (DisplayState)(-1);
    private string _lastTip = "";

    private string _cLabel = "", _cLat = "", _cDetail = "", _cCursor = "";
    private bool _cLatVisible, _cSparkVisible, _cBroken, _cPaused, _cDetailVisible = true;
    private DisplayState _cColorState = (DisplayState)(-1);

    public AppConfig Cfg => _cfg;

    public MainWindow()
    {
        InitializeComponent();
        _cfg = _store.Load();
        _engine = new StatusEngine { ShowLatency = _cfg.ShowLatency, ShowDisconnects = _cfg.ShowDisconnects };

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += (s, e) => _store.Save(_cfg);

        Pill.MouseLeftButtonDown += OnPillMouseDown;
        Pill.ContextMenuOpening += OnPillContextMenuOpening;
    }

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        Topmost = _cfg.Topmost;
        ApplyWindowStyles();
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _tray = new TrayController(this);
        ApplyAutostart();
        ApplyScale();
        ApplyOpacity();
        ApplyMode();

        _uiTimer.Tick += (_, _) => RefreshUi();
        _uiTimer.Start();
        _cursorTimer.Tick += (_, _) => FollowCursor();
        RefreshUi();
    }

    // ---------------- 模式与窗口样式 ----------------

    public void ApplyMode(string? mode = null)
    {
        if (mode != null) _cfg.Mode = mode;
        bool cursor = _cfg.Mode == "cursor";

        Pill.Visibility = cursor ? Visibility.Collapsed : Visibility.Visible;
        CursorPill.Visibility = cursor ? Visibility.Visible : Visibility.Collapsed;
        if (cursor) _cursorTimer.Start();
        else _cursorTimer.Stop();

        ApplyWindowStyles();
        _store.Save(_cfg);

        if (!cursor)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_cfg.Mode == "fixed")
                {
                    UpdateLayout();
                    RestoreFixedPosition();
                }
            }), DispatcherPriority.ContextIdle);
        }
    }

    private void ApplyWindowStyles()
    {
        if (_hwnd == IntPtr.Zero) return;
        long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        ex |= Native.WS_EX_TOOLWINDOW;

        if (_cfg.Mode == "cursor")
        {
            ex |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT;
        }
        else
        {
            ex &= ~(long)Native.WS_EX_NOACTIVATE;
            if (_cfg.ClickThrough) ex |= Native.WS_EX_TRANSPARENT;
            else ex &= ~(long)Native.WS_EX_TRANSPARENT;
        }

        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
    }

    // ---------------- 跟随鼠标 ----------------

    private void FollowCursor()
    {
        if (_cfg.Mode != "cursor" || !IsVisible) return;
        if (!Native.GetCursorPos(out var p)) return;

        var src = PresentationSource.FromVisual(this);
        Matrix m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var dip = m.Transform(new Point(p.X, p.Y));

        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double x = dip.X + 16, y = dip.Y + 18;

        var wa = Forms.Screen.FromPoint(new Drawing.Point(p.X, p.Y)).WorkingArea;
        var tl = m.Transform(new Point(wa.Left, wa.Top));
        var br = m.Transform(new Point(wa.Right, wa.Bottom));

        if (x + w > br.X - 4) x = dip.X - 10 - w;
        if (y + h > br.Y - 4) y = dip.Y - 10 - h;
        if (x < tl.X + 4) x = tl.X + 4;
        if (y < tl.Y + 4) y = tl.Y + 4;

        if (Math.Abs(Left - x) > 0.25 || Math.Abs(Top - y) > 0.25)
        {
            Left = x;
            Top = y;
        }
    }

    // ---------------- 固定悬浮 ----------------

    private void OnPillMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_cfg.Mode != "fixed" || _cfg.Locked || _cfg.ClickThrough) return;
        try
        {
            DragMove();
        }
        catch
        {
        }
        SaveFixedPosition();
    }

    private void SaveFixedPosition()
    {
        _cfg.Left = Left;
        _cfg.Top = Top;
        _store.Save(_cfg);
    }

    private void RestoreFixedPosition()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double left = _cfg.Left is double l ? l : SystemParameters.WorkArea.Right - w - 24;
        double top = _cfg.Top is double t ? t : SystemParameters.WorkArea.Top + 24;

        // 只有保存的位置已经完整跑到虚拟屏幕之外（换过显示器/改过分辨率）才拉回可见范围；
        // 正常恢复时原样保留，避免非 100% 缩放下被“贴边留白”钳制导致每次重启上移一点。
        double vx = SystemParameters.VirtualScreenLeft;
        double vy = SystemParameters.VirtualScreenTop;
        double vw = SystemParameters.VirtualScreenWidth;
        double vh = SystemParameters.VirtualScreenHeight;

        bool completelyOffScreen =
            left + w <= vx + 8 || left >= vx + vw - 8 ||
            top + h <= vy + 8 || top >= vy + vh - 8;

        if (completelyOffScreen)
        {
            left = Math.Max(vx + 8, Math.Min(left, vx + vw - w - 8));
            top = Math.Max(vy + 8, Math.Min(top, vy + vh - h - 8));
        }

        Left = left;
        Top = top;
    }

    // ---------------- 外观 ----------------

    private void ApplyScale()
    {
        Root.LayoutTransform = new ScaleTransform(_cfg.Scale, _cfg.Scale);
    }

    private void ApplyOpacity()
    {
        Opacity = Math.Clamp(_cfg.Opacity, 0.2, 1.0);
    }

    // ---------------- 状态刷新 ----------------

    private void RefreshUi()
    {
        var snap = _engine.BuildSnapshot();

        SolidColorBrush brush = snap.State switch
        {
            DisplayState.Online => GreenBrush,
            DisplayState.Reconnecting or DisplayState.Warning => AmberBrush,
            DisplayState.Offline => RedBrush,
            _ => GrayBrush,
        };

        if (_cLabel != snap.Label)
        {
            _cLabel = snap.Label;
            PillState.Text = snap.Label;
        }

        string latText = "";
        if (snap.State == DisplayState.Online && snap.LatencyMs is double ms)
            latText = ms < 10 ? $"{ms:0.0} ms" : $"{ms:0} ms";
        bool latVisible = latText.Length > 0;
        if (_cLat != latText)
        {
            _cLat = latText;
            PillLatency.Text = latText;
        }
        if (_cLatVisible != latVisible)
        {
            _cLatVisible = latVisible;
            PillLatency.Visibility = latVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_cDetail != snap.Detail)
        {
            _cDetail = snap.Detail;
            PillDetail.Text = snap.Detail;
        }
        bool detailVisible = snap.Detail.Length > 0;
        if (_cDetailVisible != detailVisible)
        {
            _cDetailVisible = detailVisible;
            PillDetail.Visibility = detailVisible ? Visibility.Visible : Visibility.Collapsed;
            PillSep.Visibility = detailVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_cColorState != snap.State)
        {
            _cColorState = snap.State;
            PillDot.Fill = brush;
            CursorDot.Fill = brush;
            PillSpark.Stroke = brush;
            CursorBroken.Stroke = brush;
            CursorPause.Fill = brush;
        }

        bool broken = snap.State == DisplayState.Offline;
        bool paused = snap.State == DisplayState.Paused;
        if (_cBroken != broken || _cPaused != paused)
        {
            _cBroken = broken;
            _cPaused = paused;
            CursorDot.Visibility = broken || paused ? Visibility.Collapsed : Visibility.Visible;
            CursorBroken.Visibility = broken ? Visibility.Visible : Visibility.Collapsed;
            CursorPause.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
            CursorText.Foreground = broken ? RedText : paused ? GrayText : DarkText;
        }

        if (_cCursor != snap.CursorText)
        {
            _cCursor = snap.CursorText;
            CursorText.Text = snap.CursorText;
        }

        PillSpark.Values = snap.Samples;
        bool sparkVisible = snap.Samples.Length >= 2;
        if (_cSparkVisible != sparkVisible)
        {
            _cSparkVisible = sparkVisible;
            PillSpark.Visibility = sparkVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        bool breath = snap.State is DisplayState.Reconnecting or DisplayState.Warning;
        if (breath != _breathing)
        {
            _breathing = breath;
            if (breath)
            {
                var anim = new DoubleAnimation(1.0, 0.3, TimeSpan.FromMilliseconds(700))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                };
                PillDot.BeginAnimation(OpacityProperty, anim);
                CursorDot.BeginAnimation(OpacityProperty, anim);
            }
            else
            {
                PillDot.BeginAnimation(OpacityProperty, null);
                PillDot.Opacity = 1;
                CursorDot.BeginAnimation(OpacityProperty, null);
                CursorDot.Opacity = 1;
            }
        }

        if (snap.State != _lastState)
        {
            _lastState = snap.State;
            _tray?.SetStateColor(Drawing.Color.FromArgb(brush.Color.R, brush.Color.G, brush.Color.B));
        }
        if (snap.Tooltip != _lastTip)
        {
            _lastTip = snap.Tooltip;
            _tray?.UpdateTooltip(snap.Tooltip);
        }
    }

    // ---------------- 菜单动作 ----------------

    public void SetMode(string mode)
    {
        if (_cfg.Mode == mode) return;
        ApplyMode(mode);
    }

    public void SetTopmost(bool v)
    {
        _cfg.Topmost = v;
        Topmost = v;
        _store.Save(_cfg);
    }

    public void SetShowLatency(bool v)
    {
        _cfg.ShowLatency = v;
        _engine.ShowLatency = v;
        _store.Save(_cfg);
        RefreshUi();
    }

    public void SetShowDisconnects(bool v)
    {
        _cfg.ShowDisconnects = v;
        _engine.ShowDisconnects = v;
        _store.Save(_cfg);
        RefreshUi();
    }

    public void SetLocked(bool v)
    {
        _cfg.Locked = v;
        _store.Save(_cfg);
    }

    public void SetClickThrough(bool v)
    {
        _cfg.ClickThrough = v;
        ApplyWindowStyles();
        _store.Save(_cfg);
    }

    public void SetOpacity(double v)
    {
        _cfg.Opacity = Math.Clamp(v, 0.2, 1.0);
        ApplyOpacity();
        _store.Save(_cfg);
    }

    public void SetScale(double v)
    {
        _cfg.Scale = Math.Clamp(v, 0.5, 3.0);
        ApplyScale();
        _store.Save(_cfg);
        if (_cfg.Mode == "fixed")
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_cfg.Mode == "fixed")
                {
                    UpdateLayout();
                    RestoreFixedPosition();
                }
            }), DispatcherPriority.ContextIdle);
        }
    }

    public void SetAutostart(bool v)
    {
        _cfg.Autostart = v;
        _store.Save(_cfg);
        ApplyAutostart();
    }

    public void ResetPosition()
    {
        _cfg.Left = null;
        _cfg.Top = null;
        _store.Save(_cfg);
        if (_cfg.Mode == "fixed") RestoreFixedPosition();
    }

    public void ToggleVisible()
    {
        if (IsVisible) Hide();
        else Show();
    }

    public void ExitApp()
    {
        _uiTimer.Stop();
        _cursorTimer.Stop();
        _store.Save(_cfg);
        _tray?.Dispose();
        _engine.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void ApplyAutostart()
    {
        if (Environment.GetEnvironmentVariable("OINKSTATUS_NO_AUTOSTART") == "1") return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key == null) return;
            if (_cfg.Autostart)
            {
                string? exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe)) key.SetValue("OinkStatus", $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue("OinkStatus", throwOnMissingValue: false);
            }
        }
        catch
        {
        }
    }

    // ---------------- 窗口右键菜单 ----------------

    private void OnPillContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_cfg.Mode != "fixed")
        {
            e.Handled = true;
            return;
        }
        var cm = BuildWindowMenu();
        cm.PlacementTarget = Pill;
        cm.IsOpen = true;
        e.Handled = true;
    }

    private ContextMenu BuildWindowMenu()
    {
        var cm = new ContextMenu();

        var mode = new MenuItem { Header = "显示模式" };
        mode.Items.Add(CheckItem("跟随鼠标", _cfg.Mode == "cursor", () => SetMode("cursor")));
        mode.Items.Add(CheckItem("固定悬浮", _cfg.Mode == "fixed", () => SetMode("fixed")));
        cm.Items.Add(mode);

        cm.Items.Add(CheckItem("始终置顶", _cfg.Topmost, () => SetTopmost(!_cfg.Topmost)));
        cm.Items.Add(CheckItem("显示延迟毫秒", _cfg.ShowLatency, () => SetShowLatency(!_cfg.ShowLatency)));
        cm.Items.Add(CheckItem("显示断线次数", _cfg.ShowDisconnects, () => SetShowDisconnects(!_cfg.ShowDisconnects)));
        cm.Items.Add(CheckItem("锁定位置", _cfg.Locked, () => SetLocked(!_cfg.Locked)));
        cm.Items.Add(CheckItem("鼠标穿透", _cfg.ClickThrough, () => SetClickThrough(!_cfg.ClickThrough)));

        var op = new MenuItem { Header = "透明度" };
        foreach (var v in new[] { 0.4, 0.55, 0.7, 0.85, 1.0 })
        {
            double val = v;
            op.Items.Add(CheckItem($"{val * 100:0}%", Math.Abs(_cfg.Opacity - val) < 0.01, () => SetOpacity(val)));
        }
        cm.Items.Add(op);

        var sz = new MenuItem { Header = "大小" };
        foreach (var (name, val) in new[] { ("小 0.8x", 0.8), ("中 1.0x", 1.0), ("大 1.25x", 1.25) })
        {
            double v2 = val;
            sz.Items.Add(CheckItem(name, Math.Abs(_cfg.Scale - v2) < 0.01, () => SetScale(v2)));
        }
        cm.Items.Add(sz);

        cm.Items.Add(CheckItem("开机自启", _cfg.Autostart, () => SetAutostart(!_cfg.Autostart)));
        cm.Items.Add(Item("重置位置", ResetPosition));
        cm.Items.Add(new Separator());
        cm.Items.Add(Item("退出", ExitApp));
        return cm;
    }

    private static MenuItem CheckItem(string header, bool isChecked, Action onClick)
    {
        var mi = new MenuItem { Header = header, IsCheckable = true, IsChecked = isChecked };
        mi.Click += (_, _) => onClick();
        return mi;
    }

    private static MenuItem Item(string header, Action onClick)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => onClick();
        return mi;
    }
}
