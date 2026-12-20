using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using JokerDBDTracker;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

internal static class SurfaceChecks
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RectPx { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out RectPx rect);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint hwnd, nint region);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);

    internal static async Task RunAsync(Window parent, CoreWebView2Environment environment)
    {
        var oldParent = Environment.GetEnvironmentVariable("TRACKER_PARENT");
        Environment.SetEnvironmentVariable("TRACKER_PARENT", new WindowInteropHelper(parent).Handle.ToString());
        try
        {
            var root = new Grid();
            using var surface = new EmbeddedSurface(root);
            var handle = ((HwndSource)PresentationSource.FromVisual(root)).Handle;
            using var browser = new WebView2();
            root.Children.Add(browser);
            await browser.EnsureCoreWebView2Async(environment);
            browser.CoreWebView2.IsMuted = true;
            var loaded = new TaskCompletionSource();
            browser.NavigationCompleted += (_, _) => loaded.TrySetResult();
            browser.NavigateToString("<!doctype html><style>body{margin:0}video{display:block;width:100vw;height:100vh}</style><video></video>");
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
            // Model a fullscreen request arriving before the parent finishes its resize.
            int[] fullscreen = [0, 0, 2560, 1440];
            surface.Resize([0, 0, 2171, 1377]);
            await CheckVideoSize(browser, 2171, 1377);
            surface.Resize(fullscreen);
            if (!GetClientRect(handle, out var rect) || rect.Right != 2560 || rect.Bottom != 1440)
                throw new Exception($"Native surface stuck at {rect.Right}x{rect.Bottom} during fullscreen resize");
            Console.WriteLine("PASS child size independent of the order of native parent and video resizes");
            var region = CreateRectRgn(0, 0, 0, 0);
            if (region == 0) throw new Exception("Test region unavailable");
            try
            {
                surface.Resize(fullscreen, crop: 389);
                if (GetWindowRgn(handle, region) == 0 || PtInRegion(region, 2171, 720) || !PtInRegion(region, 2170, 720))
                    throw new Exception("The overlay should exclude exactly the right 389 pixels");
                surface.Resize(fullscreen, edge: [2542, 676, 18, 88]);
                if (GetWindowRgn(handle, region) == 0 || PtInRegion(region, 2559, 720) ||
                    !PtInRegion(region, 2559, 675) || !PtInRegion(region, 2559, 764) ||
                    !PtInRegion(region, 2541, 720) || !PtInRegion(region, 2559, 1439))
                    throw new Exception("The hidden panel left a strip or the video covered the edge button");
                await CheckVideoSize(browser, 2560, 1440);
                surface.Resize([5, 80, 800, 450]);
                await CheckVideoSize(browser, 800, 450);
                if (GetWindowRgn(handle, region) != 0) throw new Exception("Stale fullscreen clip after restore");
                Console.WriteLine("PASS actual HWND region for overlay, fullscreen button and windowed restore");
            }
            finally { DeleteObject(region); }
        }
        finally { Environment.SetEnvironmentVariable("TRACKER_PARENT", oldParent); }
    }

    private static async Task CheckVideoSize(WebView2 browser, int width, int height)
    {
        const string probe = """
            (() => {
                const r = document.querySelector('video').getBoundingClientRect();
                return [Math.round(r.width * devicePixelRatio), Math.round(r.height * devicePixelRatio)];
            })()
            """;
        var expected = $"[{width},{height}]";
        var deadline = DateTime.UtcNow.AddSeconds(5);
        string actual;
        do
        {
            actual = await browser.ExecuteScriptAsync(probe);
            if (actual == expected)
            {
                Console.WriteLine($"PASS WebView2 video inside actual player surface: {actual}");
                return;
            }
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);
        throw new Exception($"Expected WebView2 video {expected}, got {actual}");
    }
}
