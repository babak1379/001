using System.Runtime.InteropServices;
using System.Text.Json;

namespace DesktopCpuRamMonitor;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\DesktopCpuRamMonitor_SingleInstance", out bool createdNew);
        if (!createdNew) return;

        ApplicationConfiguration.Initialize();
        Application.Run(new MonitorForm());
    }
}

internal sealed class MonitorForm : Form
{
    private const int UpdateIntervalMs = 1000;
    private static readonly Color TransparencyColor = Color.Fuchsia;

    private readonly WidgetSurface _surface = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = UpdateIntervalMs };
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopCpuRamMonitor", "settings.json");

    private ulong _previousIdle;
    private ulong _previousTotal;
    private bool _hasCpuSample;
    private bool _dragging;
    private Point _dragOffset;

    public MonitorForm()
    {
        Text = "Desktop CPU RAM Monitor";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = false;
        BackColor = TransparencyColor;
        TransparencyKey = TransparencyColor;
        ClientSize = new Size(_surface.PreferredWidth, 48);
        DoubleBuffered = true;

        _surface.Dock = DockStyle.Fill;
        Controls.Add(_surface);

        LoadSettings();
        BuildColorMenu();
        AttachDragHandlers(this);
        AttachDragHandlers(_surface);

        _timer.Tick += (_, _) => RefreshReadings();
        Shown += (_, _) =>
        {
            // Enforce the measured compact width after WinForms finishes initial layout.
            ClientSize = new Size(_surface.PreferredWidth, 48);
            RefreshReadings();
            _timer.Start();
        };
        FormClosing += (_, _) =>
        {
            _timer.Stop();
            SaveSettings();
        };
    }

    private void BuildColorMenu()
    {
        var menu = new ContextMenuStrip();

        menu.Items.Add("رنگ نوشته", null, (_, _) => ChooseColor(
            _surface.TextColor, color => _surface.TextColor = color));

        menu.Items.Add("رنگ زمینه جدول", null, (_, _) => ChooseColor(
            _surface.BackgroundColor, color => _surface.BackgroundColor = color));

        menu.Items.Add("رنگ خطوط جدول", null, (_, _) => ChooseColor(
            _surface.LineColor, color => _surface.LineColor = color));

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("بازنشانی رنگ‌ها", null, (_, _) =>
        {
            _surface.TextColor = Color.White;
            _surface.BackgroundColor = Color.Transparent;
            _surface.LineColor = Color.Gainsboro;
            SaveSettings();
        });

        menu.Closed += (_, _) => SaveSettings();
        _surface.ContextMenuStrip = menu;
        ContextMenuStrip = menu;
    }

    private void ChooseColor(Color current, Action<Color> apply)
    {
        using var dialog = new ColorDialog
        {
            Color = current.A == 0 ? Color.White : current,
            FullOpen = true,
            AnyColor = true,
            SolidColorOnly = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        apply(dialog.Color);
        _surface.Invalidate();
        SaveSettings();
    }

    private void RefreshReadings()
    {
        _surface.CpuText = $"{ReadCpuPercent()}%";
        _surface.RamText = $"{ReadRamPercent()}%";
        _surface.Invalidate();
    }

    private int ReadCpuPercent()
    {
        if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
            return 0;

        ulong idleNow = idle.ToUInt64();
        ulong totalNow = kernel.ToUInt64() + user.ToUInt64();

        if (!_hasCpuSample)
        {
            _previousIdle = idleNow;
            _previousTotal = totalNow;
            _hasCpuSample = true;
            return 0;
        }

        ulong idleDelta = idleNow - _previousIdle;
        ulong totalDelta = totalNow - _previousTotal;
        _previousIdle = idleNow;
        _previousTotal = totalNow;

        if (totalDelta == 0) return 0;
        double percent = (totalDelta - Math.Min(idleDelta, totalDelta)) * 100.0 / totalDelta;
        return Math.Clamp((int)Math.Round(percent), 0, 100);
    }

    private static int ReadRamPercent()
    {
        var memory = new NativeMethods.MemoryStatusEx
        {
            Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>()
        };

        return NativeMethods.GlobalMemoryStatusEx(ref memory)
            ? (int)Math.Clamp(memory.MemoryLoad, 0, 100)
            : 0;
    }

    private void AttachDragHandlers(Control control)
    {
        control.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _dragOffset = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
        };

        control.MouseMove += (_, _) =>
        {
            if (!_dragging || (Control.MouseButtons & MouseButtons.Left) == 0) return;
            Location = new Point(Cursor.Position.X - _dragOffset.X, Cursor.Position.Y - _dragOffset.Y);
        };

        control.MouseUp += (_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            SaveSettings();
        };
    }

    private Point GetDefaultLocation()
    {
        var bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        double dpi = DeviceDpi > 0 ? DeviceDpi : 96.0;
        int rightMargin = (int)Math.Round(dpi * 2.0 / 2.54);
        int topMargin = (int)Math.Round(dpi * 1.0 / 2.54);

        return new Point(bounds.Right - rightMargin - Width, bounds.Top + topMargin);
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                Location = GetDefaultLocation();
                return;
            }

            var data = JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(_settingsPath));
            if (data is null)
            {
                Location = GetDefaultLocation();
                return;
            }

            var bounds = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
            int x = Math.Clamp(data.X, bounds.Left, Math.Max(bounds.Left, bounds.Right - Width));
            int y = Math.Clamp(data.Y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - Height));
            Location = new Point(x, y);

            if (data.TextColorArgb.HasValue)
                _surface.TextColor = Color.FromArgb(data.TextColorArgb.Value);
            if (data.BackgroundColorArgb.HasValue)
                _surface.BackgroundColor = Color.FromArgb(data.BackgroundColorArgb.Value);
            if (data.LineColorArgb.HasValue)
                _surface.LineColor = Color.FromArgb(data.LineColorArgb.Value);
        }
        catch
        {
            Location = GetDefaultLocation();
        }
    }

    private void SaveSettings()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var data = new WidgetSettings(
                Left,
                Top,
                _surface.TextColor.ToArgb(),
                _surface.BackgroundColor.ToArgb(),
                _surface.LineColor.ToArgb());

            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(data));
        }
        catch
        {
            // Settings are optional; the monitor remains usable if writing is blocked.
        }
    }

    private sealed record WidgetSettings(
        int X,
        int Y,
        int? TextColorArgb = null,
        int? BackgroundColorArgb = null,
        int? LineColorArgb = null);
}

internal sealed class WidgetSurface : Control
{
    public string CpuText { get; set; } = "--%";
    public string RamText { get; set; } = "--%";

    public Color TextColor { get; set; } = Color.White;
    public Color BackgroundColor { get; set; } = Color.Transparent;
    public Color LineColor { get; set; } = Color.Gainsboro;
    public int DividerX { get; }
    public int PreferredWidth { get; }

    public WidgetSurface()
    {
        using var nameFont = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        using var valueFont = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        var measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        int labelWidth = Math.Max(
            TextRenderer.MeasureText("CPU", nameFont, Size.Empty, measureFlags).Width,
            TextRenderer.MeasureText("RAM", nameFont, Size.Empty, measureFlags).Width);
        int maxValueWidth = TextRenderer.MeasureText("100%", valueFont, Size.Empty, measureFlags).Width;
        int extraWidth = TextRenderer.MeasureText("00", valueFont, Size.Empty, measureFlags).Width;

        DividerX = 4 + labelWidth + 2;
        int valueX = DividerX + 3;
        PreferredWidth = valueX + maxValueWidth + extraWidth + 1;

        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor,
            true);

        BackColor = Color.Transparent;
        Font = new Font("Segoe UI", 10, FontStyle.Bold, GraphicsUnit.Point);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var graphics = e.Graphics;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;

        var area = ClientRectangle;
        if (area.Width <= 1 || area.Height <= 1) return;

        if (BackgroundColor.A > 0)
        {
            using var backgroundBrush = new SolidBrush(BackgroundColor);
            graphics.FillRectangle(backgroundBrush, area);
        }

        int dividerX = DividerX;
        int dividerY = area.Height / 2;

        using (var linePen = new Pen(LineColor, 1))
        {
            graphics.DrawRectangle(linePen, 0, 0, area.Width - 1, area.Height - 1);
            graphics.DrawLine(linePen, dividerX, 0, dividerX, area.Height - 1);
            graphics.DrawLine(linePen, 0, dividerY, area.Width - 1, dividerY);
        }

        using var nameFont = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        using var valueFont = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);

        var nameFlags = TextFormatFlags.Left |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding |
                        TextFormatFlags.SingleLine;

        var valueFlags = TextFormatFlags.HorizontalCenter |
                         TextFormatFlags.VerticalCenter |
                         TextFormatFlags.NoPadding |
                         TextFormatFlags.SingleLine;

        int valueX = dividerX + 3;
        int valueWidth = area.Width - valueX - 1;

        TextRenderer.DrawText(graphics, "CPU", nameFont, new Rectangle(4, 0, dividerX - 6, dividerY), TextColor, nameFlags);
        TextRenderer.DrawText(graphics, CpuText, valueFont, new Rectangle(valueX, 0, valueWidth, dividerY), TextColor, valueFlags);

        TextRenderer.DrawText(graphics, "RAM", nameFont, new Rectangle(4, dividerY, dividerX - 6, area.Height - dividerY), TextColor, nameFlags);
        TextRenderer.DrawText(graphics, RamText, valueFont, new Rectangle(valueX, dividerY, valueWidth, area.Height - dividerY), TextColor, valueFlags);
    }
}

internal static class NativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileTime
    {
        public uint Low;
        public uint High;
        public readonly ulong ToUInt64() => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    internal struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
