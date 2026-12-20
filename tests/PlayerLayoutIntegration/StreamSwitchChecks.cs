using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using JokerDBDTracker;
using JokerDBDTracker.Models;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

internal static class StreamSwitchChecks
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int SlowImageMs = 1800;
    private const int LatePlayerMs = 400;
    private const string DelayedStream = "01234567890";
    private static readonly string WatchPage = $$"""
        <!doctype html><meta charset="utf-8">
        <div id="movie_player"><div class="html5-video-container">
          <video class="html5-main-video" muted autoplay playsinline></video>
        </div></div>
        <img src="/slow-image" hidden>
        <script>
          function start(video) {
            const canvas = document.createElement('canvas');
            const ctx = canvas.getContext('2d');
            video.onplaying = () => chrome.webview.postMessage("fixture-playing");
            video.srcObject = canvas.captureStream(24);
            setInterval(() => { ctx.fillStyle = 'blue'; ctx.fillRect(0,0,100,100); }, 40);
          }
          const container = document.querySelector('.html5-video-container');
          if (new URLSearchParams(location.search).get('v') === '{{DelayedStream}}') {
            const markup = container.innerHTML;
            container.replaceChildren();
            fetch('/player-ready').then(() => {
              container.innerHTML = markup;
              start(container.querySelector('video'));
            });
          } else start(container.querySelector('video'));
        </script>
        """;

    internal static async Task RunAsync(Window window, CoreWebView2Environment environment)
    {
        // Run with -p:TrackerEngine=true for the embedded player and scoped hotkeys.
        Environment.SetEnvironmentVariable("JOKERDBD_DATA_ROOT", Path.GetFullPath("artifacts/stream-switch-test"));
        typeof(PlayerWindow).GetField("environmentTask", BindingFlags.Static | BindingFlags.NonPublic)!
            .SetValue(null, Task.FromResult(environment));
        var host = new MainWindow();
        var waitedForImage = false;
        foreach (var id in new[] { "abcdefghijk", DelayedStream, "abcdefghijk" })
        {
            var video = new YouTubeVideo { VideoId = id, Title = "Local playback" };
            var player = (PlayerWindow)Activator.CreateInstance(typeof(PlayerWindow), Instance, null, [host, video, 0, null], null)!;
            var view = (WebView2)player.FindName("Player");
            var clock = Stopwatch.StartNew();
            var shown = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            var playing = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            var complete = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reveals = 0;
            view.IsVisibleChanged += (_, _) =>
            {
                if (!view.IsVisible) return;
                reveals++;
                shown.TrySetResult(clock.ElapsedMilliseconds);
            };
            view.CoreWebView2InitializationCompleted += (_, e) =>
            {
                if (!e.IsSuccess) throw e.InitializationException;
                var core = view.CoreWebView2;
                core.IsMuted = true;
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += async (_, request) =>
                {
                    using var deferral = request.GetDeferral();
                    var path = new Uri(request.Request.Uri).AbsolutePath;
                    if (path == "/slow-image") await Task.Delay(SlowImageMs);
                    if (path == "/player-ready") await Task.Delay(LatePlayerMs);
                    request.Response = path == "/watch"
                        ? environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(WatchPage)), 200, "OK", "Content-Type: text/html")
                        : environment.CreateWebResourceResponse(null, 204, "No Content", "");
                };
                core.WebMessageReceived += (_, message) =>
                {
                    if (message.WebMessageAsJson == "\"fixture-playing\"") playing.TrySetResult(clock.ElapsedMilliseconds);
                };
                core.NavigationCompleted += (_, args) =>
                {
                    if (args.IsSuccess && new Uri(core.Source).AbsolutePath == "/watch")
                        complete.TrySetResult(clock.ElapsedMilliseconds);
                };
            };
            try
            {
                window.Content = player;
                try { await Task.WhenAll(shown.Task, playing.Task, complete.Task).WaitAsync(TimeSpan.FromSeconds(12)); }
                catch (TimeoutException ex)
                {
                    throw new TimeoutException($"Stream {id} stalled: shown={shown.Task.Status}, playing={playing.Task.Status}, page={complete.Task.Status}", ex);
                }
                Console.WriteLine($"SWITCH local playback {playing.Task.Result} ms, player shown {shown.Task.Result} ms, page complete {complete.Task.Result} ms");
                waitedForImage |= Math.Max(shown.Task.Result, playing.Task.Result) >= complete.Task.Result;
                if (id == DelayedStream && shown.Task.Result < LatePlayerMs)
                    throw new Exception("The page was shown before the video element arrived");
                if (reveals != 1 || !view.IsVisible)
                    throw new Exception("Page completion restarted the player");
            }
            finally
            {
                typeof(PlayerWindow).GetMethod("Close", Instance)!.Invoke(player, null);
                window.Content = null;
            }
        }
        if (waitedForImage) throw new Exception("Player was held until the unrelated image finished loading");
        Console.WriteLine("PASS switching streams does not wait for unrelated resources");
    }
}
