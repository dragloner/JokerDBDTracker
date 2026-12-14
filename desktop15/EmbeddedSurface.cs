using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using JokerDBDTracker.Models;

namespace JokerDBDTracker;

// WPF draws only into this WS_CHILD. The sole top-level HWND belongs to Tauri.
internal sealed class EmbeddedSurface : IDisposable
{
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint GetParent(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out RectPx rect);
    [StructLayout(LayoutKind.Sequential)] private struct RectPx { public int Left, Top, Right, Bottom; }
    private readonly HwndSource source;
    private readonly nint parent;
    private bool fullscreen;
    private int[] bounds = [0,0,1,1];
    internal EmbeddedSurface(FrameworkElement root)
    {
        parent = nint.Parse(Environment.GetEnvironmentVariable("TRACKER_PARENT")!);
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
    internal void Fullscreen(bool value)
    {
        fullscreen = value;
        Resize(bounds);
    }
    internal void Resize(int[] area)
    {
        bounds = area;
        if (!GetClientRect(parent, out var rect) || source.IsDisposed) return;
        var x = fullscreen ? 0 : area[0];
        var y = fullscreen ? 0 : area[1];
        var width = fullscreen ? rect.Right : Math.Min(area[2],rect.Right-x);
        var height = fullscreen ? rect.Bottom : Math.Min(area[3],rect.Bottom-y);
        if (width > 0 && height > 0)
            SetWindowPos(source.Handle, 0, x, y, width, height, 0x0050); // SHOWWINDOW | NOACTIVATE
    }
    public void Dispose() => source.Dispose();
}

public partial class MainWindow
{
    private EmbeddedSurface? surface;
    private YouTubeVideo? nextStream;
    private int? nextSeconds;
    private bool stopping;
    private bool mini;
    internal void SetSurfaceFullscreen(bool value, bool monitor)
    {
        surface?.Fullscreen(value);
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
                    var area = JsonSerializer.Deserialize<int[]>(line[5..]);
                    if (area is {Length:4}) surface?.Resize(area);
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
    private bool hadEffects;
    private bool embeddedConfigured;
    internal void SetMini(bool value)
    {
        if (miniMode == value) return;
        miniMode = value;
        if (_isPlayerElementFullScreen) return;
        TopBarPanel.Visibility = Visibility.Collapsed;
        if (value) hadEffects = _effectsPanelExpanded;
        _effectsPanelExpanded = !value && hadEffects;
        ApplyEffectsPanelLayout();
        ApplyCommunityFullscreenState(value);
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
    private string? lastTools;
    private void SendTools()
    {
        if (_isPlayerClosing) return;
        var state = JsonSerializer.Serialize(new {
            id = _video.VideoId,
            flags = ToolFlags().Select(f => f.IsChecked == true),
            sliders = ToolSliders().Select(s => new { name = s.Name, min = s.Minimum, max = s.Maximum, value = s.Value }),
            presets = BuiltInPlayerPresets.Select(p => new { name = p.DisplayNameRu, description = p.DescriptionRu }),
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
        else if (name == "bookmark")
        {
            var seconds = await GetBestCurrentPlaybackSecondsAsync();
            if (_isPlayerClosing) return;
            _pendingTimecodeSeconds = seconds;
            _editingTimecodeId = null;
            TimecodePopupLabelBox.Text = label;
            await SaveTimecodeFromPopupAsync();
        }
        else if (name == "deleteMoment" && _videoTimecodes.Any(m => m.Id == label))
            await DeleteTimecodeAsync(label);
        else if (name == "hideCommunity")
        {
            if (_isCommunityChatOpen) await ToggleCommunityDockAsync(PlayerCommunityDockKind.Chat);
            if (_isCommunityCommentsOpen) await ToggleCommunityDockAsync(PlayerCommunityDockKind.Comments);
            if (_effectsPanelExpanded) ToggleEffectsPanelStateCore();
        }
        else if (name == "sync") lastTools = null;
        else
        {
            Button[] buttons = [AuraFarmSoundButton,LaughSoundButton,PsiSoundButton,RespectSoundButton,
                SadSoundButton,DaUzhTochnoSoundButton,DissSoundButton,ResetEffectsButton,ResetAudioFxButton,
                ToggleChatDockButton, ToggleCommentsDockButton, StopQueueButton];
            if (buttons.FirstOrDefault(b => b.Name == name) is { IsEnabled:true } button)
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        SendTools();
    }
}
