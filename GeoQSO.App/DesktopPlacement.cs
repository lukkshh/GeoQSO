using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using GeoQSO.Core;

namespace GeoQSO.App;

internal static class DesktopPlacement
{
    public static Size DialogCapacity(Window? owner)
    {
        var handle = owner is null ? 0 : new WindowInteropHelper(owner).Handle;
        var fallback = SystemParameters.WorkArea;
        if (!TryWorkArea(handle, out var work)) return new Size(fallback.Width - 24, fallback.Height - 24);
        var dpi = GetDpiForWindow(handle) / 96d;
        return new Size(work.Width / dpi - 24, work.Height / dpi - 24);
    }

    public static void CenterDialog(Window dialog, Window? owner)
    {
        if (owner is null) return;
        var ownerHandle = new WindowInteropHelper(owner).Handle;
        var handle = new WindowInteropHelper(dialog).Handle;
        if (!TryWorkArea(ownerHandle, out var work) || !GetWindowRect(ownerHandle, out var parent) ||
            !GetWindowRect(handle, out var modal)) return;
        var size = modal.Bounds;
        var target = size with
        {
            Left = parent.Left + (parent.Bounds.Width - size.Width) / 2,
            Top = parent.Top + (parent.Bounds.Height - size.Height) / 2
        };
        var fitted = target.FitInto(work, 1, 1);
        _ = SetWindowPos(handle, 0, fitted.Left, fitted.Top, 0, 0, 0x15); // Keep size, Z order and activation.
    }

    private static bool TryWorkArea(nint handle, out DesktopBounds work)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (handle != 0 && GetMonitorInfo(MonitorFromWindow(handle, 2), ref info))
        {
            work = info.Work.Bounds;
            return true;
        }
        work = default;
        return false;
    }

    public static Thickness MaximizedInset(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (!TryWorkArea(handle, out var work) || !GetWindowRect(handle, out var frame))
            return default;

        var scale = GetDpiForWindow(handle) / 96d;
        return new Thickness(
            Math.Max(0, work.Left - frame.Left) / scale,
            Math.Max(0, work.Top - frame.Top) / scale,
            Math.Max(0, frame.Right - work.Left - work.Width) / scale,
            Math.Max(0, frame.Bottom - work.Top - work.Height) / scale);
    }

    public static DesktopBounds? Read(System.Windows.Window window)
    {
        var placement = NewPlacement();
        return GetWindowPlacement(new WindowInteropHelper(window).Handle, ref placement)
            ? placement.Normal.Bounds : null;
    }

    public static void Restore(System.Windows.Window window, DesktopLayout layout)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (layout.Window is { Width: > 0 and <= 16000, Height: > 0 and <= 16000 } saved &&
            Math.Abs((long)saved.Left) < 100000 && Math.Abs((long)saved.Top) < 100000)
        {
            var rect = Rect.From(saved);
            var monitor = MonitorFromRect(ref rect, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var work = info.Work.Bounds with { Left = info.Monitor.Left, Top = info.Monitor.Top };
                var dpi = GetDpiForWindow(handle) / 96d;
                saved = saved.FitInto(work, (int)(window.MinWidth * dpi), (int)(window.MinHeight * dpi));
            }
            var placement = NewPlacement();
            placement.Show = 1;
            placement.Normal = Rect.From(saved);
            _ = SetWindowPlacement(handle, ref placement);
        }
        if (layout.Maximized) window.WindowState = System.Windows.WindowState.Maximized;
    }

    private static Placement NewPlacement() => new() { Size = Marshal.SizeOf<Placement>() };

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly DesktopBounds Bounds => new(Left, Top, Right - Left, Bottom - Top);
        public static Rect From(DesktopBounds rect) => new()
        { Left = rect.Left, Top = rect.Top, Right = rect.Left + rect.Width, Bottom = rect.Top + rect.Height };
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public int Size, Flags, Show;
        public Point Min, Max;
        public Rect Normal;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public int Flags; }

    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(nint window, ref Placement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(nint window, ref Placement placement);
    [DllImport("user32.dll")] private static extern nint MonitorFromRect(ref Rect rect, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
