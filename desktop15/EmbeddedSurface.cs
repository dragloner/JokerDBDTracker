using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using JokerDBDTracker.Services;

namespace JokerDBDTracker;

// WPF draws only into this WS_CHILD. The sole top-level HWND belongs to Tauri.
internal sealed class EmbeddedSurface : IDisposable
{
    private const uint ShowWithoutActivation = 0x0040 | 0x0010;
    private const int RegionDifference = 4;
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint GetParent(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out RectPx rect);
    [StructLayout(LayoutKind.Sequential)] private struct RectPx { public int Left, Top, Right, Bottom; }
    private readonly HwndSource source;
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(nint result, nint first, nint second, int mode);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    private bool clipped;
    internal EmbeddedSurface(FrameworkElement root)
    {
        var parent = nint.Parse(Environment.GetEnvironmentVariable("TRACKER_PARENT")!);
        if (parent == 0 || !GetClientRect(parent, out _)) throw new InvalidDataException("Parent required");
        var options = new HwndSourceParameters("JokerDBDTracker.Surface",1,1)
        {
            ParentWindow = parent,
            WindowStyle = 0x50000000 | 0x04000000 | 0x02000000, // VISIBLE | CHILD | CLIPSIBLINGS | CLIPCHILDREN
            PositionX = 0, PositionY = 0
        };
        source = new HwndSource(options);
        if (GetParent(source.Handle) != parent) throw new InvalidOperationException("Unexpected player parent");
        source.CompositionTarget.BackgroundColor = Color.FromRgb(11,15,22);
        source.RootVisual = root;
    }
    internal void Resize(int[]? area, int crop = 0, int[]? edge = null)
    {
        if (source.IsDisposed) return;
        if (area is not [var x, var y, var width, var height] || width <= 0 || height <= 0)
        {
            ShowWindow(source.Handle, 0);
            return;
        }

        // WS_CHILD is already clipped by its parent. Clamping to the parent's old client
        // size here would persist that smaller size after a fullscreen transition.
        if (!SetWindowPos(source.Handle, 0, x, y, width, height, ShowWithoutActivation))
        {
            DiagnosticsService.LogException("Player.Resize", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            return;
        }
        if (crop <= 0 && edge is null)
        {
            ClearClip();
            return;
        }

        // Native video sits above React. Exclude only the actual overlay or the
        // small edge control from both painting and hit testing, without scaling video.
        var region = CreateRectRgn(0, 0, Math.Max(1, width - crop), height);
        nint button = 0;
        try
        {
            if (region == 0) throw new InvalidOperationException("Cannot create video region.");
            if (edge is [var left, var top, var w, var h])
            {
                button = CreateRectRgn(left - x, top - y, left - x + w, top - y + h);
                if (button == 0 || CombineRgn(region, region, button, RegionDifference) == 0)
                    throw new InvalidOperationException("Cannot exclude panel button from video region.");
            }
            if (SetWindowRgn(source.Handle, region, true) == 0)
                throw new InvalidOperationException("Cannot apply video region.");
            region = 0; // Windows owns the region after a successful SetWindowRgn.
            clipped = true;
        }
        catch (InvalidOperationException ex)
        {
            DiagnosticsService.LogException("Player.Clip", ex);
            ClearClip();
        }
        finally
        {
            if (button != 0) DeleteObject(button);
            if (region != 0) DeleteObject(region);
        }
    }

    private void ClearClip()
    {
        if (!clipped) return;
        if (SetWindowRgn(source.Handle, 0, true) != 0) clipped = false;
        else DiagnosticsService.LogException("Player.Clip", new InvalidOperationException("Cannot clear video region."));
    }

    public void Dispose() => source.Dispose();
}
