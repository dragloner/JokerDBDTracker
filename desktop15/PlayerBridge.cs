using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JokerDBDTracker.Models;
using JokerDBDTracker.Services;
using System.Windows.Input;

namespace JokerDBDTracker;

public partial class MainWindow
{
    private EmbeddedSurface? surface;
    private YouTubeVideo? nextStream;
    private int? nextSeconds;
    private bool stopping;
    private bool mini;
    internal void SetSurfaceFullscreen(bool value, bool monitor)
    {
        // The shell measures both normal and fullscreen viewports, including open panels.
        DesktopEngine.Signal(value ? (monitor ? "fullscreen" : "theater") : "restore");
    }
    internal void SurfaceReady(PlayerWindow player, string id)
    {
        player.SetMini(mini);
        DesktopEngine.Signal("playing:"+id);
    }

    private async Task ListenAsync(TaskCompletionSource closed)
    {
        try
        {
            while (!stopping && !closed.Task.IsCompleted)
            {
                var line = await Task.Run(Console.ReadLine);
                if (closed.Task.IsCompleted) return;
                if (line == null || line == "stop") break;
                if (line.StartsWith("area:"))
                {
                    using var area = JsonDocument.Parse(line[5..]);
                    var args = area.RootElement;
                    surface?.Resize(args[0].Deserialize<int[]>(), args[2].GetInt32(), args[3].Deserialize<int[]>());
                    _activePlayer?.ResizeCommunity(args[1].Deserialize<int[]>());
                }
                else if (line is "mini" or "expand")
                {
                    mini = line == "mini";
                    _activePlayer?.SetMini(mini);
                }
                else if (line.StartsWith("tool:") && _activePlayer is { } player)
                {
                    try { await player.HandleToolAsync(line[5..]); }
                    catch (Exception ex)
                    {
                        Services.DiagnosticsService.LogException("Player.Tool", ex);
                        DesktopEngine.Signal("tools:{\"error\":true}");
                    }
                }
                else if (line.StartsWith("switch:"))
                {
                    var parts = line.Split(':');
                    var target = _allVideos.Find(v => v.VideoId == parts[1]);
                    if (target == null) continue;
                    nextStream = target;
                    nextSeconds = parts.Length == 3 && int.TryParse(parts[2],out int time) ? time : null;
                    _continueQueue = false;
                    _activePlayer?.Close();
                }
            }
        }
        catch (IOException) { /* Parent closed. Finish the current checkpoint. */ }
        stopping = true;
        nextStream = null;
        _continueQueue = false;
        if (_activePlayer != null) _activePlayer.Close();
        else closed.TrySetResult();
    }
}

public partial class PlayerWindow
{
    private bool miniMode;
    private EmbeddedSurface? communitySurface;
    private int[]? paneBounds;
    private string requestedCommunity = "";
    private readonly Dictionary<string,string> hotkeys = new();
    internal void ResizeCommunity(int[]? area)
    {
        paneBounds = area;
        communitySurface?.Resize(requestedCommunity == "" || miniMode ? null : area);
    }

    private void AttachCommunity()
    {
        // Detach only the two native WebView docks. The shell owns the single
        // visible header, tabs and resize handle, even in fullscreen.
        WorkspaceChatTab.Content = WorkspaceCommentsTab.Content = null;
        var root = new Grid { Background = new SolidColorBrush(Color.FromRgb(16,26,43)) };
        foreach (var dock in new[] { CommunityChatDock, CommunityCommentsDock })
        {
            dock.BorderThickness = dock.Padding = new Thickness(0);
            dock.Background = root.Background;
            if (dock.Child is Grid grid)
            {
                grid.RowDefinitions[0].Height = grid.RowDefinitions[1].Height = new GridLength(0);
                foreach (UIElement element in grid.Children)
                    if (Grid.GetRow(element)==0) element.Visibility = Visibility.Collapsed;
            }
            root.Children.Add(dock);
        }
        communitySurface = new EmbeddedSurface(root);
        ResizeCommunity(paneBounds);
        Closed += (_,_) => { communitySurface?.Dispose(); communitySurface = null; };
    }

    private async Task SetCommunityAsync(string target, bool reload = false)
    {
        if (target is not ("" or "chat" or "comments") || _isPlayerClosing) return;
        if (!reload && target == requestedCommunity) return;
        requestedCommunity = target;
        if (_isCommunityChatOpen && target != "chat") StopCommunityBrowser(PlayerCommunityDockKind.Chat);
        if (_isCommunityCommentsOpen && target != "comments") StopCommunityBrowser(PlayerCommunityDockKind.Comments);
        _isCommunityChatOpen = _isCommunityCommentsOpen = false;
        ApplyCommunityDockLayout();
        if (target != "" && communitySurface is null) AttachCommunity();
        ResizeCommunity(paneBounds);
        if (target == "") return;
        try
        {
            await OpenCommunityDockAsync(target == "chat" ? PlayerCommunityDockKind.Chat : PlayerCommunityDockKind.Comments, reload);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogException("Player.Community", ex);
            if (!_isPlayerClosing && requestedCommunity == target) DesktopEngine.Signal("tools:{\"error\":true}");
        }
    }

    private void HandleEmbeddedKey(string label)
    {
        if (!Enum.TryParse<Key>(label, out var key) || !BuildPlayerHotkeySet().Contains(key)) return;
        if (!ShouldSuppressDuplicateAppKeybind(key)) TryHandleAppKeybind(KeyBindingRules.Canonical(key));
    }
    private bool embeddedConfigured;
    internal void SetMini(bool value)
    {
        if (miniMode == value) return;
        miniMode = value;
        if (_isPlayerElementFullScreen) return;
        TopBarPanel.Visibility = Visibility.Collapsed;
        ResizeCommunity(paneBounds);
    }
    private void ConfigureEmbeddedToolbar()
    {
        if (embeddedConfigured) return;
        embeddedConfigured = true;
        PlayerCaptionControls.Visibility = BackToListButton.Visibility = VideoTitleText.Visibility = Visibility.Collapsed;
        MainRootGrid.Margin = new Thickness(0);
        PlayerHostBorder.Margin = new Thickness(0);
        TopBarPanel.Visibility = Visibility.Collapsed;
        IsKeyboardFocusWithinChanged += (_,_) => UpdateGlobalHotkeysForTypingFocusState();
        PlayerLoadingOverlay.SizeChanged += (_,e) =>
        {
            var small = e.NewSize.Height < 315 || e.NewSize.Width < 440;
            LoadingAvatar.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            PlayerLoadingHeaderText.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            LoadingCard.Padding = new Thickness(small ? 8 : 20);
            PlayerLoadingText.FontSize = small ? 13 : 16;
        };
        _effectsPanelExpanded = false;
        ApplyEffectsPanelLayout();
        foreach (var field in typeof(AppSettingsData).GetProperties().Where(p => p.Name.EndsWith("Bind",StringComparison.Ordinal)))
            if (field.GetValue(_appSettings) is string binding) hotkeys[field.Name] = binding;
        _host.SurfaceReady(this,_video.VideoId);
        EnsureCustomPresetSlotsInitialized();
        SendTools();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_,_) => { if (_isPlayerClosing) timer.Stop(); else SendTools(); };
        Unloaded += (_,_) => timer.Stop();
        timer.Start();
    }

    private Slider[] ToolSliders() => [
        ContrastStrengthSlider, DarknessStrengthSlider, SaturationStrengthSlider, HueShiftStrengthSlider,
        BlurStrengthSlider, FisheyeStrengthSlider, VhsStrengthSlider, ShakeStrengthSlider, JpegDamageStrengthSlider, ColdToneStrengthSlider,
        AudioVolumeBoostSlider, AudioEqLowDbSlider, AudioEqMidDbSlider, AudioEqHighDbSlider,
        AudioPitchSemitonesSlider, AudioReverbStrengthSlider, AudioEchoStrengthSlider, AudioDistortionStrengthSlider, AudioWobbleStrengthSlider
    ];
    private CheckBox[] ToolFlags() => [Fx1,Fx2,Fx3,Fx4,Fx5,Fx6,Fx7,Fx8,Fx9,Fx10,Fx11,Fx12,Fx13,Fx14,Fx15];
    private bool interactivePage;
    private string? lastTools;
    private void SendTools()
    {
        if (_isPlayerClosing) return;
        var state = JsonSerializer.Serialize(new {
            id = _video.VideoId,
            loading = PlayerLoadingOverlay.Visibility == Visibility.Visible && RetryPlayerButton.Visibility != Visibility.Visible,
            interaction = interactivePage,
            binds = hotkeys,
            spam = _appSettings.SoundSpamMode,
            flags = ToolFlags().Select(f => f.IsChecked == true),
            sliders = ToolSliders().Select(s => new { name = s.Name, min = s.Minimum, max = s.Maximum, value = s.Value }),
            presets = BuiltInPlayerPresets.Select(p => new { name = IsEnglishPlayerLanguage ? p.DisplayNameEn : p.DisplayNameRu, description = IsEnglishPlayerLanguage ? p.DescriptionEn : p.DescriptionRu }),
            slots = _customPresetSlots.Select(s => new { name = s.Name, filled = s.HasPayload }),
            status = PresetStatusText.Text,
            moments = _videoTimecodes.Select(m => new { id = m.Id, label = m.Label, seconds = m.Seconds }),
            community = _isCommunityChatOpen ? "chat" : _isCommunityCommentsOpen ? "comments" : "",
            queued = StopQueueButton.Visibility == Visibility.Visible
        });
        if (state == lastTools) return;
        lastTools = state;
        DesktopEngine.Signal("tools:" + state);
    }

    internal async Task HandleToolAsync(string message)
    {
        if (_isPlayerClosing) return;
        using var doc = JsonDocument.Parse(message);
        var args = doc.RootElement;
        var name = args[0].GetString();
        var value = args[1].ValueKind == JsonValueKind.Number ? args[1].GetDouble() : 0;
        var index = (int)value;
        var label = args[2].GetString()?.Trim() ?? "";
        MarkUserInteraction();
        if (ToolFlags().FirstOrDefault(f => f.Name == name) is { } flag)
            flag.IsChecked = value == 1;
        else if (ToolSliders().FirstOrDefault(s => s.Name == name) is { } slider)
            slider.Value = Math.Clamp(value,slider.Minimum,slider.Maximum);
        else if (name == "preset" && index >= 0 && index < BuiltInPlayerPresets.Length)
            ApplyBuiltInPresetButton_Click(new Button { Tag = BuiltInPlayerPresets[index].Key }, new RoutedEventArgs());
        else if (name is "saveSlot" or "loadSlot" or "clearSlot" && index >= 0 && index < _customPresetSlots.Count)
        {
            _selectedCustomPresetSlotIndex = index;
            CustomPresetSlotComboBox.SelectedIndex = index;
            if (name == "saveSlot")
            {
                CustomPresetNameTextBox.Text = label;
                await SaveCurrentPresetToSelectedSlotAsync();
            }
            else if (name == "loadSlot") LoadCustomPresetButton_Click(this,new RoutedEventArgs());
            else DeleteCustomPresetButton_Click(this,new RoutedEventArgs());
        }
        else if (name == "seek" && _videoTimecodes.Any(m => m.Seconds == index))
            await SeekToTimecodeAsync(index);
        else if (name == "signin" && Player.CoreWebView2 is { } browser)
        {
            var next = new Uri(BuildLockedWatchUrl(Math.Max(0,LastPlaybackSeconds))).PathAndQuery;
            browser.Navigate("https://www.youtube.com/signin?next=" + Uri.EscapeDataString(next));
        }
        else if (name == "returnVideo") await RecoverLockedVideoAsync();
        else if (name == "editMoment")
        {
            using var edit = JsonDocument.Parse(label);
            var id = edit.RootElement.GetProperty("id").GetString();
            var title = edit.RootElement.GetProperty("label").GetString()?.Trim();
            if (index < 0 || title is not {Length: > 0 and <= 100} || !_videoTimecodes.Any(m => m.Id == id))
                throw new InvalidDataException();
            await _playerTimecodeService.UpdateAsync(all => {
                var match = all.Single(m => m.Id == id && m.VideoId == _video.VideoId);
                match.Label = title;
                match.Seconds = index;
            });
            ApplyLoadedTimecodes(await _playerTimecodeService.LoadAsync());
        }
        else if (name is "bookmark" or "captured")
        {
            var seconds = name == "captured" ? Math.Max(0,index) : await GetBestCurrentPlaybackSecondsAsync();
            if (_isPlayerClosing) return;
            _pendingTimecodeSeconds = seconds;
            _editingTimecodeId = null;
            TimecodePopupLabelBox.Text = label;
            await SaveTimecodeFromPopupAsync();
        }
        else if (name == "deleteMoment" && _videoTimecodes.Any(m => m.Id == label))
            await DeleteTimecodeAsync(label);
        else if (name == "bind") HandleEmbeddedKey(label);
        else if (name == "spam") PlayerSfxSpamToggle.IsChecked = value == 1;
        else if (name == "exitFull") await ExitEmbeddedPlayerFullscreenAsync();
        else if (name == "community") _ = SetCommunityAsync(label);
        else if (name == "reloadCommunity") _ = SetCommunityAsync(requestedCommunity, true);
        else if (name == "sync") lastTools = null;
        else
        {
            Button[] buttons = [AuraFarmSoundButton,LaughSoundButton,PsiSoundButton,RespectSoundButton,
                SadSoundButton,DaUzhTochnoSoundButton,DissSoundButton,ResetEffectsButton,ResetAudioFxButton,
                StopQueueButton];
            if (buttons.FirstOrDefault(b => b.Name == name) is { IsEnabled:true } button)
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        SendTools();
    }
}
