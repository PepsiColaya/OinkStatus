using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OinkStatus;

public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon _ni;
    private readonly MainWindow _win;
    private Icon? _icon;
    private Color _color;
    private bool _hasColor;

    public TrayController(MainWindow win)
    {
        _win = win;
        var menu = new ContextMenuStrip();
        menu.Opening += (_, _) => Rebuild(menu);
        _ni = new NotifyIcon
        {
            Visible = true,
            Text = "Oink 状态",
            ContextMenuStrip = menu,
        };
        _ni.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) _win.ToggleVisible();
        };
        SetStateColor(Color.FromArgb(0x63, 0x99, 0x22));
    }

    public void SetStateColor(Color c)
    {
        if (_hasColor && _color == c) return;
        _color = c;
        _hasColor = true;

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var b = new SolidBrush(c);
            g.FillEllipse(b, 3, 3, 26, 26);
            using var w = new SolidBrush(Color.White);
            g.FillEllipse(w, 11, 11, 10, 10);
        }

        IntPtr h = bmp.GetHicon();
        Icon? newIcon;
        using (var tmp = Icon.FromHandle(h))
        {
            newIcon = (Icon)tmp.Clone();
        }
        Native.DestroyIcon(h);

        var old = _icon;
        _icon = newIcon;
        _ni.Icon = newIcon;
        old?.Dispose();
    }

    public void UpdateTooltip(string text)
    {
        if (text.Length > 63) text = text.Substring(0, 63);
        _ni.Text = text;
    }

    private void Rebuild(ContextMenuStrip m)
    {
        m.Items.Clear();

        var mode = new ToolStripMenuItem("显示模式");
        var c1 = new ToolStripMenuItem("跟随鼠标") { Checked = _win.Cfg.Mode == "cursor" };
        c1.Click += (_, _) => _win.SetMode("cursor");
        var c2 = new ToolStripMenuItem("固定悬浮") { Checked = _win.Cfg.Mode == "fixed" };
        c2.Click += (_, _) => _win.SetMode("fixed");
        mode.DropDownItems.Add(c1);
        mode.DropDownItems.Add(c2);
        m.Items.Add(mode);

        AddCheck(m, "始终置顶", _win.Cfg.Topmost, v => _win.SetTopmost(v));
        AddCheck(m, "显示延迟毫秒", _win.Cfg.ShowLatency, v => _win.SetShowLatency(v));
        AddCheck(m, "显示断线次数", _win.Cfg.ShowDisconnects, v => _win.SetShowDisconnects(v));

        if (_win.Cfg.Mode == "fixed")
        {
            AddCheck(m, "锁定位置", _win.Cfg.Locked, v => _win.SetLocked(v));
            AddCheck(m, "鼠标穿透", _win.Cfg.ClickThrough, v => _win.SetClickThrough(v));
        }

        var op = new ToolStripMenuItem("透明度");
        foreach (var v in new[] { 0.4, 0.55, 0.7, 0.85, 1.0 })
        {
            double val = v;
            var it = new ToolStripMenuItem($"{val * 100:0}%") { Checked = Math.Abs(_win.Cfg.Opacity - val) < 0.01 };
            it.Click += (_, _) => _win.SetOpacity(val);
            op.DropDownItems.Add(it);
        }
        m.Items.Add(op);

        var sz = new ToolStripMenuItem("大小");
        foreach (var (name, val) in new[] { ("小 0.8x", 0.8), ("中 1.0x", 1.0), ("大 1.25x", 1.25) })
        {
            double v2 = val;
            var it = new ToolStripMenuItem(name) { Checked = Math.Abs(_win.Cfg.Scale - v2) < 0.01 };
            it.Click += (_, _) => _win.SetScale(v2);
            sz.DropDownItems.Add(it);
        }
        m.Items.Add(sz);

        AddCheck(m, "开机自启", _win.Cfg.Autostart, v => _win.SetAutostart(v));
        if (_win.Cfg.Mode == "fixed")
            m.Items.Add(new ToolStripMenuItem("重置位置", null, (_, _) => _win.ResetPosition()));

        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(new ToolStripMenuItem("退出", null, (_, _) => _win.ExitApp()));
    }

    private static void AddCheck(ContextMenuStrip m, string text, bool current, Action<bool> set)
    {
        var it = new ToolStripMenuItem(text) { Checked = current };
        it.Click += (_, _) => set(!current);
        m.Items.Add(it);
    }

    public void Dispose()
    {
        _ni.Visible = false;
        _ni.Dispose();
        _icon?.Dispose();
        _icon = null;
    }
}
