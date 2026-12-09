using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace DesktopCpuRamMonitor;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MonitorForm());
    }
}

internal sealed class MonitorForm : Form
{
    private const int UpdateIntervalMs = 1000;
    private static readonly Color TransparencyColor = Color.Fuchsia;
    private readonly Label _cpuName = MakeLabel("CPU", 10, Color.Gainsboro, ContentAlignment.MiddleLeft);
    private readonly Label _cpuValue = MakeLabel("--%", 11, Color.White, ContentAlignment.MiddleRight, true);
    private readonly Label _ramName = MakeLabel("RAM", 10, Color.Gainsboro, ContentAlignment.MiddleLeft);
    private readonly Label _ramValue = MakeLabel("--%", 11, Color.White, ContentAlignment.MiddleRight, true);
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = UpdateIntervalMs };
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopCpuRamMonitor", "settings.json");

    private ulong _previousIdle;
    private ulong _previousTotal;
    private bool _hasCpuSample;
    private bool _dragging;
    private Point _dragOffset;
    private bool _desktopAttached;

    public MonitorForm()
    {
        Text = "Desktop CPU RAM Monitor";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = false;
        BackColor = TransparencyColor;
        TransparencyKey = TransparencyColor;
        ClientSize = new Size(116, 48);
        DoubleBuffered = true;

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

        table.Controls.Add(_cpuName, 0, 0);
        table.Controls.Add(_cpuValue, 1, 0);
        table.Controls.Add(_ramName, 0, 1);
        table.Controls.Add(_ramValue, 1, 1);
        Controls.Add(table);

        LoadPosition();
        RegisterStartup();
        AttachDragHandlers(this);
        AttachDragHandlers(table);
        foreach (Control control in table.Controls)
            AttachDragHandlers(control);

        _timer.Tick += (_, _) => RefreshReadings();
        Shown += (_, _) =>
        {
            AttachToDesktop();
            RefreshReadings();
            _timer.Start();
        };
        FormClosing += (_, _) =>
        {
            _timer.Stop();
            SavePosition();
        };
    }

    private static Label MakeLabel(string text, float size, Color color,
        ContentAlignment alignment, bool rightAligned = false)
    {
        return new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = color,
            BackColor = Color.Transparent,
            TextAlign = alignment,
            AutoSize = false,
            Margin = rightAligned ? new Padding(2, 0, 2, 0) : new Padding(2, 0, 0, 0),
            UseMnemonic = false,
        };
    }

    private void RefreshReadings()
    {
        _cpuValue.Text = $"{ReadCpuPercent()}%";
        _ramValue.Text = $"{ReadRamPercent()}%";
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
        control.MouseMove += (_, e) =>
        {
            if (!_dragging || (Control.MouseButtons & MouseButtons.Left) == 0) return;
            Location = new Point(Cursor.Position.X - _dragOffset.X, Cursor.Position.Y - _dragOffset.Y);
        };
        control.MouseUp += (_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            SavePosition();
        };
    }

    private void LoadPosition()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                Location = new Point(24, 24);
                return;
            }

            var data = JsonSerializer.Deserialize<WidgetPosition>(File.ReadAllText(_settingsPath));
            if (data is null) { Location = new Point(24, 24); return; }

            var bounds = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
            int x = Math.Clamp(data.X, bounds.Left, Math.Max(bounds.Left, bounds.Right - Width));
            int y = Math.Clamp(data.Y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - Height));
            Location = new Point(x, y);
        }
        catch
        {
            Location = new Point(24, 24);
        }
    }

    private void SavePosition()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(new WidgetPosition(Left, Top)));
        }
        catch { }
    }

    private static void RegisterStartup()
    {
        try
        {
            string? executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable)) return;
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            key?.SetValue("DesktopCpuRamMonitor", $"\\\"{executable}\\\"");
        }
        catch { }
    }

    private void AttachToDesktop()
    {
        try
        {
            IntPtr worker = NativeMethods.FindDesktopWorkerW();
            if (worker == IntPtr.Zero) return;

            const int GwlStyle = -16;
            const long WsChild = 0x40000000L;
            const long WsPopup = unchecked((int)0x80000000);
            long style = NativeMethods.GetWindowLong(Handle, GwlStyle);
            style = (style & ~WsPopup) | WsChild;
            NativeMethods.SetWindowLong(Handle, GwlStyle, style);
            NativeMethods.SetParent(Handle, worker);

            const uint SwpNoSize = 0x0001;
            const uint SwpNoZOrder = 0x0004;
            const uint SwpNoActivate = 0x0010;
            const uint SwpFrameChanged = 0x0020;
            NativeMethods.SetWindowPos(Handle, IntPtr.Zero, Left, Top, 0, 0,
                SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
            _desktopAttached = true;
        }
        catch
        {
            _desktopAttached = false;
        }
    }

    private sealed record WidgetPosition(int X, int Y);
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

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y,
        int cx, int cy, uint flags);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    internal static long GetWindowLong(IntPtr hwnd, int index) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, index).ToInt64() : GetWindowLong32(hwnd, index);

    internal static void SetWindowLong(IntPtr hwnd, int index, long value)
    {
        if (IntPtr.Size == 8) SetWindowLongPtr64(hwnd, index, new IntPtr(value));
        else SetWindowLong32(hwnd, index, unchecked((int)value));
    }

    internal static IntPtr FindDesktopWorkerW()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _);

        IntPtr worker = IntPtr.Zero;
        EnumWindows((top, _) =>
        {
            IntPtr shellView = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero) return true;
            worker = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
            return worker == IntPtr.Zero;
        }, IntPtr.Zero);

        return worker;
    }
}
