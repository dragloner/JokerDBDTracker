using System.IO;
using System.Text.Json;
using System.Windows;
using JokerDBDTracker.Services;

namespace JokerDBDTracker;

// Only compiled into the 1.5 companion. Never start the normal updater or write to 1.4.
internal static class DesktopEngine
{
    internal record Request(string Action, string? Id = null, int? Seconds = null, string[]? Queue = null, Dictionary<string,string>? Options = null, string? Claim = null);

    internal static void Signal(string signal)
    {
        Console.WriteLine(signal);
        Console.Out.Flush();
    }

    [STAThread]
    public static int Main()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("JOKERDBD_DATA_ROOT"))) return 2;
        Console.InputEncoding = Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Environment.GetEnvironmentVariable("JOKERDBD_DATA_ROOT")!)).ToUpperInvariant();
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(root)));
        using var mutex = new Mutex(true, @"Local\JokerDBDTracker-15-engine-" + key, out var owns);
        if (!owns) return 3;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try
            {
                var request = JsonSerializer.Deserialize<Request>(Console.ReadLine() ?? "")
                    ?? throw new InvalidDataException();
                var result = await Execute(request);
                await using (var output = Console.OpenStandardOutput())
                    await JsonSerializer.SerializeAsync(output, result);
                app.Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                app.Shutdown(1);
            }
        };
        return app.Run();
    }

    private static async Task<object> SettingsAsync(Dictionary<string,string>? changes)
    {
        var service = new AppSettingsService();
        var settings = await service.LoadAsync();
        var fields = typeof(AppSettingsData).GetProperties().Where(p => p.Name.EndsWith("Bind", StringComparison.Ordinal)
            || p.Name is "Language" or "UiScale" or "LoggingEnabled" or "FullscreenBehavior" or "SoundSpamMode"
                or "ApplyEqToSoundEffects" or "AnimationsEnabled" or "IntroSoundEnabled").ToDictionary(p => p.Name);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if (changes != null)
        {
            foreach (var (name, value) in changes)
            {
                if (!fields.TryGetValue(name, out var field)) throw new InvalidDataException();
                object parsed = name switch
                {
                    "Language" when value is "ru" or "en" => value,
                    "UiScale" when double.TryParse(value, System.Globalization.NumberStyles.Float, culture, out var scale)
                        && scale is >= 0.85 and <= 1.35 => scale,
                    "FullscreenBehavior" when value is "auto" or "windowed" => value,
                    _ when field.PropertyType == typeof(bool) => bool.Parse(value),
                    _ when name.EndsWith("Bind") && Enum.TryParse<System.Windows.Input.Key>(value, out var key)
                        && KeyBindingRules.IsAllowed(key) => KeyBindingRules.Canonical(key).ToString(),
                    _ => throw new InvalidDataException()
                };
                field.SetValue(settings, parsed);
            }
            var keys = new HashSet<System.Windows.Input.Key>();
            foreach (var field in fields.Values.Where(p => p.Name.EndsWith("Bind")))
                if (!keys.Add(KeyBindingRules.Canonical(Enum.Parse<System.Windows.Input.Key>((string)field.GetValue(settings)!))))
                    throw new InvalidDataException("Duplicate binding");
            await service.SaveAsync(settings);
        }
        return new { options = fields.ToDictionary(k => k.Key, k => Convert.ToString(k.Value.GetValue(settings), culture)) };
    }

    private static async Task<object> Execute(Request request)
    {
        var streams = new YouTubeStreamsService();
        var historyService = new WatchHistoryService();
        var moments = new TimecodeService();
        var catalog = await streams.ReadCachedCatalogAsync();
        var history = await historyService.LoadAsync();
        var queue = request.Queue;
        var incomplete = false;
        object? details = null;
        switch (request.Action)
        {
            case "snapshot": break;
            case "refresh":
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(35)))
                {
                    var updated = await streams.GetAllStreamsAsync("https://www.youtube.com/@JokerDBD/streams", cts.Token);
                    if (!updated.IsComplete)
                    {
                        incomplete = true;
                        if (catalog is null)
                            await AtomicFile.WriteAsync(Path.Combine(AppStoragePaths.GetCurrentLocalAppDataDirectory(), "catalog.json"),
                                JsonSerializer.SerializeToUtf8Bytes(updated.Videos), cts.Token);
                    }
                    catalog = await streams.ReadCachedCatalogAsync() ?? throw new IOException("Catalog not cached");
                }
                break;
            case "favorite":
                if (request.Id is null || catalog?.Videos.All(v => v.VideoId != request.Id) != false)
                    throw new InvalidDataException();
                if (!history.FavoriteVideoIds.Add(request.Id)) history.FavoriteVideoIds.Remove(request.Id);
                await historyService.SaveAsync(history);
                break;
            case "settings":
                details = await SettingsAsync(request.Options);
                break;
            case "quests": case "profile":
                details = await new MainWindow().ReadProgressAsync(request.Claim,history);
                history = await historyService.LoadAsync();
                break;
            case "play": case "queue":
                var shell = new MainWindow();
                queue = await shell.RunCompanionAsync(request);
                history = await historyService.LoadAsync();
                catalog = await streams.ReadCachedCatalogAsync();
                break;
            default: throw new InvalidDataException();
        }
        bool introSound = false;
        try { introSound = (await new AppSettingsService().LoadAsync()).IntroSoundEnabled; }
        catch (Exception ex) { DiagnosticsService.LogException("Intro.Settings",ex); }
        var videos = catalog?.Videos.Select(v => new {
            id = v.VideoId, title = v.Title, date = v.PublishedAtText,
            favorite = history.FavoriteVideoIds.Contains(v.VideoId),
            seconds = history.LastPlaybackSecondsByVideoId.GetValueOrDefault(v.VideoId),
            viewed = history.LastWatchedByVideoId.TryGetValue(v.VideoId, out var date) ? date.ToUniversalTime().Ticks / 10000 : 0L
        }).ToArray();
        return new {
            videos = videos ?? [], incomplete, queue, introSound, details,
            xp = history.TotalXp, prestige = history.Prestige,
            days = history.WatchedDays.Count, achievements = history.Achievements.Count,
            watched = history.WatchedSecondsByDay.Values.Sum(x => (long)x),
            moments = (await moments.LoadAsync()).OrderByDescending(t => t.SavedAtUtc)
                .Select(t => new { id = t.VideoId, label = t.Label, seconds = t.Seconds, title = t.VideoTitle })
        };
    }
}

public partial class MainWindow
{
    internal async Task<object> ReadProgressAsync(string? claim, WatchHistoryData previous)
    {
        Loaded -= MainWindow_Loaded;
        _introDismissed = true;
        await LoadAndApplySettingsAsync();
        await LoadVideosCoreAsync(cacheOnly: true);
        if (!_isHistoryLoadedSuccessfully) throw new InvalidDataException("Profile unavailable");
        var claimed = claim != null && TryClaimQuestReward(claim);
        var streak = CalculateWatchStreakDays();
        var badges = BuildAchievements(streak);
        static object Quest(ProfileQuest q) => new { q.ClaimKey, q.Title, q.Description, q.ProgressText,
            q.RewardText, q.StatusText, q.IsClaimEnabled, q.IsClaimVisible, q.ClaimButtonText };
        var daily = BuildDailyTasks().Select(Quest).ToArray();
        var weekly = BuildWeeklyTasks().Select(Quest).ToArray();
        // Keep the rotation stable across the separate read and claim requests.
        if (claimed || previous.ActiveDailyQuestDate != _activeDailyQuestDate?.ToString("yyyy-MM-dd")
            || previous.ActiveWeeklyQuestWeekKey != _activeWeeklyQuestWeekKey
            || !previous.ActiveDailyQuestIds.SequenceEqual(_activeDailyQuestIds)
            || !previous.ActiveWeeklyQuestIds.SequenceEqual(_activeWeeklyQuestIds))
            await SaveHistoryAsync();
        Close();
        var level = CalculateLevelFromXp(_prestigeXp);
        return new { streak, badges, daily, weekly, claimed, level,
            remaining = level >= MaxLevel ? 0 : TotalXpForLevel(level + 1) - _prestigeXp };
    }

    internal async Task<string[]?> RunCompanionAsync(DesktopEngine.Request request)
    {
        Loaded -= MainWindow_Loaded;
        _introDismissed = true;
        PsiIntro.Visibility = Visibility.Collapsed;
        LoadingOverlay.Visibility = Visibility.Collapsed;
        await LoadAndApplySettingsAsync();
        await LoadVideosCoreAsync(cacheOnly: true);
        if (!_isHistoryLoadedSuccessfully) throw new InvalidDataException("Profile unavailable");
        UpdateProgramButton.IsEnabled = false;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Closed += (_, _) => closed.TrySetResult();
        LibraryWorkspace.Visibility = LibraryNavigation.Visibility = Visibility.Collapsed;
        Content = null;
        MainRootBorder.Resources.MergedDictionaries.Add(Resources);
        using var embedded = new EmbeddedSurface(MainRootBorder);
        surface = embedded;
        MainMinimizeButton.Visibility = MainWindowSizeButton.Visibility = MainCloseButton.Visibility = Visibility.Collapsed;
        _ = InitializeNetworkClockAsync();
        StartQuestRolloverMonitoring();
        _questUiRefreshTimer.Start();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        _ = ListenAsync(closed);
        if (request.Action == "queue")
        {
            foreach (var id in request.Queue ?? [])
                if (_allVideos.FirstOrDefault(v => v.VideoId == id) is { } item) _watchQueue.Add(item);
            await PlayNextInQueueAsync();
        }
        else
        {
            nextStream = _allVideos.First(v => v.VideoId == request.Id);
            nextSeconds = request.Seconds;
        }
        while (!stopping && nextStream is { } video)
        {
            nextStream = null;
            _continueQueue = true;
            var start = nextSeconds;
            nextSeconds = null;
            await OpenVideoAsync(video,start);
        }
        closed.TrySetResult();
        Close();
        return request.Action == "queue" ? _watchQueue.Select(v => v.VideoId).ToArray() : null;
    }
}
