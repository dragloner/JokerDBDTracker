using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Web;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using JokerDBDTracker.Models;
using JokerDBDTracker.Services;

namespace JokerDBDTracker
{
    public partial class PlayerWindow : System.Windows.Controls.UserControl
    {
        private void UpdateEffectSessionStats()
        {
            var activeEffects = GetActiveEffectsCount();
            if (activeEffects > 0)
            {
                WatchedWithAnyEffects = true;
                MaxEnabledEffectsCount = Math.Max(MaxEnabledEffectsCount, activeEffects);
            }

            if (Fx8.IsChecked == true && BlurStrengthSlider.Value >= 0.75)
            {
                UsedStrongBlur = true;
            }

            if (Fx9.IsChecked == true && Math.Abs(FisheyeStrengthSlider.Value) >= 0.75)
            {
                UsedStrongRedGlow = true;
            }

            if (Fx13.IsChecked == true && JpegDamageStrengthSlider.Value >= 0.75)
            {
                UsedStrongVioletGlow = true;
            }

            if (Fx11.IsChecked == true && ShakeStrengthSlider.Value >= 0.75)
            {
                UsedStrongShake = true;
            }
        }

        private void EffectToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressEffectUiEvents)
            {
                return;
            }

            UpdateStrengthSlidersEnabledState();
            UpdateEffectDetailsVisibility(animate: true);
            RequestApplyEffects(immediate: false);
        }

        private void StrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressEffectUiEvents)
            {
                return;
            }

            RequestApplyEffects(immediate: false);
        }

        private void FisheyeCenterPad_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateFisheyeCenterPadVisual();
        }

        private void FisheyeCenterPad_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateFisheyeCenterPadVisual();
        }

        private void FisheyeCenterPad_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement pad || !pad.IsEnabled)
            {
                return;
            }

            MarkUserInteraction();
            _isDraggingFisheyeCenter = true;
            pad.CaptureMouse();
            SetFisheyeCenterFromPadPoint(pad, e.GetPosition(pad), requestApply: true);
            e.Handled = true;
        }

        private void FisheyeCenterPad_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingFisheyeCenter)
            {
                return;
            }

            // Re-acquire capture if a parent (e.g. ScrollViewer) stole it while the button is still held.
            if (!FisheyeCenterPad.IsMouseCaptured)
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed)
                {
                    FisheyeCenterPad.CaptureMouse();
                }
                else
                {
                    _isDraggingFisheyeCenter = false;
                    return;
                }
            }

            // Use Mouse.GetPosition to get the actual device position relative to the pad,
            // which stays correct even when the cursor is outside the canvas bounds.
            SetFisheyeCenterFromPadPoint(FisheyeCenterPad, Mouse.GetPosition(FisheyeCenterPad), requestApply: true);
            e.Handled = true;
        }

        private void FisheyeCenterPad_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement pad)
            {
                return;
            }

            if (pad.IsMouseCaptured)
            {
                pad.ReleaseMouseCapture();
            }

            _isDraggingFisheyeCenter = false;
            e.Handled = true;
        }

        private void FisheyeCenterPad_LostMouseCapture(object sender, MouseEventArgs e)
        {
            // If the mouse button is still pressed, immediately re-capture so that a parent
            // ScrollViewer cannot steal capture during an active drag operation.
            if (_isDraggingFisheyeCenter && Mouse.LeftButton == MouseButtonState.Pressed)
            {
                FisheyeCenterPad.CaptureMouse();
                return;
            }

            _isDraggingFisheyeCenter = false;
        }

        private void SetFisheyeCenterFromPadPoint(FrameworkElement pad, Point point, bool requestApply)
        {
            var width = pad.ActualWidth > 1 ? pad.ActualWidth : (double.IsNaN(pad.Width) ? 0 : pad.Width);
            var height = pad.ActualHeight > 1 ? pad.ActualHeight : (double.IsNaN(pad.Height) ? 0 : pad.Height);
            if (width <= 1 || height <= 1)
            {
                return;
            }

            var nextX = Math.Clamp(point.X / width, 0, 1);
            var nextY = Math.Clamp(point.Y / height, 0, 1);
            if (Math.Abs(nextX - _fisheyeCenterX) < 0.0005 &&
                Math.Abs(nextY - _fisheyeCenterY) < 0.0005)
            {
                return;
            }

            _fisheyeCenterX = nextX;
            _fisheyeCenterY = nextY;
            UpdateFisheyeCenterPadVisual();

            if (requestApply && IsLoaded)
            {
                RequestApplyEffects(immediate: false);
            }
        }

        private void UpdateFisheyeCenterPadVisual()
        {
            if (FisheyeCenterCoordsText is not null)
            {
                FisheyeCenterCoordsText.Text = $"X: {_fisheyeCenterX:0.00}  Y: {_fisheyeCenterY:0.00}";
            }

            if (FisheyeCenterPad is null)
            {
                return;
            }

            var width = FisheyeCenterPad.ActualWidth > 1 ? FisheyeCenterPad.ActualWidth : (double.IsNaN(FisheyeCenterPad.Width) ? 0 : FisheyeCenterPad.Width);
            var height = FisheyeCenterPad.ActualHeight > 1 ? FisheyeCenterPad.ActualHeight : (double.IsNaN(FisheyeCenterPad.Height) ? 0 : FisheyeCenterPad.Height);
            if (width <= 1 || height <= 1)
            {
                return;
            }

            PositionFisheyeCenterPadMarker(FisheyeCenterHandleOuter, width, height);
            PositionFisheyeCenterPadMarker(FisheyeCenterHandleInner, width, height);
        }

        private void PositionFisheyeCenterPadMarker(FrameworkElement marker, double padWidth, double padHeight)
        {
            if (marker is null)
            {
                return;
            }

            var markerWidth = marker.ActualWidth > 0 ? marker.ActualWidth : (double.IsNaN(marker.Width) ? 0 : marker.Width);
            var markerHeight = marker.ActualHeight > 0 ? marker.ActualHeight : (double.IsNaN(marker.Height) ? 0 : marker.Height);
            // Clamp so the marker stays fully inside the canvas at all times.
            var left = Math.Clamp(_fisheyeCenterX * padWidth - markerWidth * 0.5, 0, Math.Max(0, padWidth - markerWidth));
            var top = Math.Clamp(_fisheyeCenterY * padHeight - markerHeight * 0.5, 0, Math.Max(0, padHeight - markerHeight));
            Canvas.SetLeft(marker, left);
            Canvas.SetTop(marker, top);
        }

        private async void EffectsApplyTimer_Tick(object? sender, EventArgs e)
        {
            _effectsApplyTimer.Stop();
            await ApplyEffectsSafelyAsync();
        }

        private void RequestApplyEffects(bool immediate, bool force = false)
        {
            _effectRefreshCounter = 0;
            if (!CanProcessPlayerCommands())
            {
                _pendingEffectsApply = true;
                _pendingEffectsApplyForce |= force;
                _effectsApplyTimer.Stop();
                return;
            }

            if (immediate)
            {
                _effectsApplyTimer.Stop();
                _ = ApplyEffectsSafelyAsync(force);
                return;
            }

            _pendingEffectsApplyForce |= force;
            if (!_effectsApplyTimer.IsEnabled) _effectsApplyTimer.Start();
        }

        private async Task ApplyEffectsSafelyAsync(bool force = false)
        {
            if (!CanProcessPlayerCommands())
            {
                _pendingEffectsApply = true;
                _pendingEffectsApplyForce |= force;
                return;
            }

            if (_isApplyingEffects)
            {
                _pendingEffectsApply = true;
                _pendingEffectsApplyForce |= force;
                return;
            }

            var nextForce = force || _pendingEffectsApplyForce;
            _isApplyingEffects = true;
            try
            {
                do
                {
                    _pendingEffectsApply = false;
                    _pendingEffectsApplyForce = false;
                    await ApplyEffectsAsync(nextForce);
                    nextForce = _pendingEffectsApplyForce;
                }
                while (_pendingEffectsApply);
            }
            finally
            {
                _isApplyingEffects = false;
            }
        }

        private int GetActiveEffectsCount()
        {
            return GetEffectsState().Count(v => v);
        }

        private bool[] GetEffectsState()
        {
            return
            [
                Fx1.IsChecked == true,
                Fx2.IsChecked == true,
                Fx3.IsChecked == true,
                Fx4.IsChecked == true,
                Fx5.IsChecked == true,
                Fx6.IsChecked == true,
                Fx7.IsChecked == true,
                Fx8.IsChecked == true,
                Fx9.IsChecked == true,
                Fx10.IsChecked == true,
                Fx11.IsChecked == true,
                Fx12.IsChecked == true,
                Fx13.IsChecked == true,
                Fx14.IsChecked == true,
                Fx15.IsChecked == true
            ];
        }

        private EffectSettings GetEffectSettings()
        {
            static double NormalizeSigned(Slider slider) => Math.Clamp(slider.Value, -1, 1);
            static double NormalizePositive(Slider slider) => Math.Clamp(slider.Value, 0, 1);
            static double ClampRange(Slider slider, double min, double max) => Math.Clamp(slider.Value, min, max);

            return new EffectSettings
            {
                Flags = GetEffectsState(),
                Contrast = NormalizeSigned(ContrastStrengthSlider),
                Darkness = NormalizeSigned(DarknessStrengthSlider),
                Saturation = NormalizeSigned(SaturationStrengthSlider),
                HueShift = NormalizeSigned(HueShiftStrengthSlider),
                Blur = NormalizePositive(BlurStrengthSlider),
                Fisheye = NormalizeSigned(FisheyeStrengthSlider),
                FisheyeCenterX = Math.Clamp(_fisheyeCenterX, 0, 1),
                FisheyeCenterY = Math.Clamp(_fisheyeCenterY, 0, 1),
                Vhs = NormalizePositive(VhsStrengthSlider),
                Shake = NormalizePositive(ShakeStrengthSlider),
                JpegDamage = NormalizePositive(JpegDamageStrengthSlider),
                ColdTone = NormalizeSigned(ColdToneStrengthSlider),
                AudioVolumeBoost = ClampRange(AudioVolumeBoostSlider, 0, 3),
                AudioPitchSemitones = ClampRange(AudioPitchSemitonesSlider, -24, 24),
                AudioReverb = ClampRange(AudioReverbStrengthSlider, 0, 2),
                AudioEcho = ClampRange(AudioEchoStrengthSlider, 0, 2),
                AudioDistortion = ClampRange(AudioDistortionStrengthSlider, 0, 2),
                AudioWobble = ClampRange(AudioWobbleStrengthSlider, 0, 2),
                AudioEqLowDb = ClampRange(AudioEqLowDbSlider, -30, 30),
                AudioEqMidDb = ClampRange(AudioEqMidDbSlider, -30, 30),
                AudioEqHighDb = ClampRange(AudioEqHighDbSlider, -30, 30)
            };
        }

        private async Task ApplyEffectsAsync(bool forceApply)
        {
            if (!CanProcessPlayerCommands())
            {
                return;
            }

            var navigationVersion = _playerNavigationVersion;
            await SyncSoundEffectsAudioParamsAsync(_appSettings.ApplyEqToSoundEffects
                ? BuildCurrentSoundEffectAudioParams() : new SoundEffectAudioParams());
            if (_isPlayerClosing || navigationVersion != _playerNavigationVersion) return;

            var settingsJson = JsonSerializer.Serialize(GetEffectSettings());
            if (!forceApply && string.Equals(_lastAppliedEffectsSignature, settingsJson, StringComparison.Ordinal))
            {
                var current = await ExecuteWebScriptWithTimeoutAsync(
                    "window.__stwfxRuntime?.video === document.querySelector('#movie_player video.html5-main-video, video.html5-main-video, video') && !!window.__stwfxRuntime?.video?.isConnected",
                    500, "Effects.VideoIdentity");
                if (current == "true") return;
            }

            var script = BuildEffectsScript(settingsJson);

            var applyResult = await ExecuteWebScriptWithTimeoutAsync(
                script,
                timeoutMs: 1800,
                operation: "ApplyEffectsAsync");
            if (!string.Equals(applyResult, "true", StringComparison.Ordinal))
            {
                return;
            }

            if (!_isPlayerClosing && navigationVersion == _playerNavigationVersion)
                _lastAppliedEffectsSignature = settingsJson;
        }

        private static string BuildEffectsScript(string settingsJson)
        {
            return $$"""
                (() => {
                    const settings = {{settingsJson}};
                    const flags = Array.isArray(settings.Flags) ? settings.Flags : [];
                    settings.Flags = flags;
                    const pickMainVideo = () => {
                        const nodes = Array.from(document.querySelectorAll('video'))
                            .filter((node) => node instanceof HTMLVideoElement);
                        if (nodes.length === 0) {
                            return null;
                        }

                        const scoreVideo = (node) => {
                            const rect = node.getBoundingClientRect();
                            const style = window.getComputedStyle(node);
                            const area = Math.max(0, rect.width) * Math.max(0, rect.height);
                            if (style.display === 'none' || style.visibility === 'hidden' || area <= 0) {
                                return Number.NEGATIVE_INFINITY;
                            }

                            let score = area;
                            const opacity = Number.parseFloat(style.opacity || '1');
                            if (!Number.isFinite(opacity) || opacity < 0.01) {
                                return Number.NEGATIVE_INFINITY;
                            }

                            if (rect.width < 120 || rect.height < 68) {
                                score -= 1_000_000_000;
                            }

                            if (node.classList.contains('html5-main-video')) {
                                score += 1_000_000_000_000;
                            }
                            if (node.classList.contains('video-stream')) {
                                score += 100_000_000_000;
                            }
                            if (node.closest('.html5-video-player')) {
                                score += 10_000_000_000;
                            }

                            const badAncestor = node.closest(
                                '[id*="cinematic" i], [class*="cinematic" i], [id*="ambient" i], [class*="ambient" i], [id*="blur" i], [class*="blur" i]');
                            if (badAncestor) {
                                score -= 2_000_000_000_000;
                            }

                            const filterText = (style.filter || '').toLowerCase();
                            if (filterText.includes('blur(')) {
                                score -= 500_000_000_000;
                            }

                            if (opacity < 0.95) {
                                score -= 100_000_000_000;
                            }

                            if (node.readyState >= 2) {
                                score += 50_000_000;
                            }

                            return score;
                        };

                        let best = null;
                        let bestScore = Number.NEGATIVE_INFINITY;
                        for (const node of nodes) {
                            const score = scoreVideo(node);
                            if (score > bestScore) {
                                best = node;
                                bestScore = score;
                            }
                        }

                        return best || nodes[0] || null;
                    };

                    const video = pickMainVideo();
                    if (!video) {
                        return false;
                    }

                    const clamp01 = (value) => Math.max(0, Math.min(1, Number(value) || 0));
                    const clamp11 = (value) => Math.max(-1, Math.min(1, Number(value) || 0));
                    const removeNode = (id) => {
                        const node = document.getElementById(id);
                        if (node) {
                            node.remove();
                        }
                    };

                    const ensureOverlay = (id, setup) => {
                        let node = document.getElementById(id);
                        if (!node) {
                            node = document.createElement('div');
                            node.id = id;
                            setup(node);
                            (document.body || document.documentElement).appendChild(node);
                        }
                        return node;
                    };

                    const getRuntime = () => {
                        if (window.__stwfxRuntime && window.__stwfxRuntime.video === video) {
                            return window.__stwfxRuntime;
                        }

                        if (window.__stwfxRuntime && typeof window.__stwfxRuntime.destroy === 'function') {
                            try {
                                window.__stwfxRuntime.destroy();
                            } catch {
                                // no-op
                            }
                        }

                        const runtime = {
                            video,
                            settings: null,
                            rafId: 0,
                            running: false,
                            shakeX: 0,
                            shakeY: 0,
                            postFxRafId: 0,
                            postFxRunning: false,
                            fisheyeEnabled: false,
                            jpegDamageEnabled: false,
                            jpegStrength: 0,
                            jpegCanvas: null,
                            jpegCtx: null,
                            jpegBufferCanvas: null,
                            jpegBufferCtx: null,
                            jpegScratchCanvas: null,
                            jpegScratchCtx: null,
                            fisheyeDistortCanvas: null,
                            fisheyeDistortCtx: null,
                            fisheyeMap: null,
                            fisheyeMapWidth: 0,
                            fisheyeMapHeight: 0,
                            fisheyeMapStrength: 999,
                            fisheyeImageData: null,
                            fisheyeStrength: 0,
                            fisheyeCenterX: 0.5,
                            fisheyeCenterY: 0.5,
                            fisheyeSvgRoot: null,
                            fisheyeSvgFilter: null,
                            fisheyeDisplacementNode: null,
                            fisheyeMapNode: null,
                            fisheyeFilterCss: 'none',
                            fisheyeMapCacheKey: '',
                            fisheyeOverlayCanvas: null,
                            fisheyeGl: null,
                            fisheyeGlProgram: null,
                            fisheyeGlTexture: null,
                            fisheyeGlPosBuffer: null,
                            fisheyeGlUvBuffer: null,
                            fisheyeGlUniformTex: null,
                            fisheyeGlUniformStrength: null,
                            fisheyeGlUniformCenter: null,
                            fisheyeGlAttribPos: -1,
                            fisheyeGlAttribUv: -1,
                            fisheyeGlSupported: null,
                            postFxBaseFilter: 'none',
                            audioUnsupported: false,
                            audioCtx: null,
                            audioSource: null,
                            audioInputGain: null,
                            audioEqLow: null,
                            audioEqMid: null,
                            audioEqHigh: null,
                            audioDistortionNode: null,
                            audioDryGain: null,
                            audioDelayNode: null,
                            audioDelayFeedbackGain: null,
                            audioEchoWetGain: null,
                            audioReverbConvolver: null,
                            audioReverbWetGain: null,
                            audioOutputGain: null,
                            audioLastPitchFactor: 1,
                            audioBasePlaybackRate: Number.isFinite(video.playbackRate) ? video.playbackRate : 1,
                            audioExpectedPlaybackRate: Number.isFinite(video.playbackRate) ? video.playbackRate : 1,
                            audioRateChangeHandler: null,
                            audioLastReverbKey: '',
                            audioLastDistortionKey: '',
                            stopShake() {
                                if (this.rafId) {
                                    cancelAnimationFrame(this.rafId);
                                    this.rafId = 0;
                                }

                                this.running = false;
                                this.shakeX = 0;
                                this.shakeY = 0;
                            },
                            applyTransform() {
                                if (!this.settings) {
                                    return;
                                }

                                const fxFlags = this.settings.Flags;
                                const shakeEnabled = fxFlags[10] === true;
                                const horizontalMirrorEnabled = fxFlags[11] === true;
                                const verticalMirrorEnabled = fxFlags[14] === true;
                                this.video.style.setProperty('transform-origin', 'center center', 'important');
                                this.video.style.setProperty('image-rendering', 'auto', 'important');
                                this.video.style.setProperty('animation', 'none', 'important');
                                this.video.style.setProperty('will-change', 'transform, filter', 'important');

                                const tx = shakeEnabled ? this.shakeX : 0;
                                const ty = shakeEnabled ? this.shakeY : 0;
                                const scaleX = horizontalMirrorEnabled ? -1 : 1;
                                const scaleY = verticalMirrorEnabled ? -1 : 1;
                                const transform = `translate3d(${tx.toFixed(2)}px, ${ty.toFixed(2)}px, 0) scale(${scaleX}, ${scaleY})`;
                                this.video.style.setProperty('transform', transform, 'important');
                            },
                            setPostFxBaseFilter(value) {
                                this.postFxBaseFilter = typeof value === 'string' && value.length > 0
                                    ? value
                                    : 'none';
                            },
                            ensureFisheyeSvgFilter() {
                                if (this.fisheyeSvgFilter && this.fisheyeDisplacementNode && this.fisheyeMapNode && this.fisheyeSvgRoot?.isConnected) {
                                    return true;
                                }

                                const svgNs = 'http://www.w3.org/2000/svg';
                                const xlinkNs = 'http://www.w3.org/1999/xlink';
                                let root = document.getElementById('stwfx-fisheye-svg');
                                if (root && !(root instanceof SVGSVGElement)) {
                                    root.remove();
                                    root = null;
                                }

                                if (!root) {
                                    root = document.createElementNS(svgNs, 'svg');
                                    root.setAttribute('id', 'stwfx-fisheye-svg');
                                    root.setAttribute('width', '0');
                                    root.setAttribute('height', '0');
                                    root.setAttribute('aria-hidden', 'true');
                                    root.style.position = 'fixed';
                                    root.style.left = '-99999px';
                                    root.style.top = '-99999px';
                                    root.style.width = '0';
                                    root.style.height = '0';
                                    root.style.pointerEvents = 'none';
                                    (document.body || document.documentElement).appendChild(root);
                                }

                                let defs = root.querySelector('defs');
                                if (!(defs instanceof SVGDefsElement)) {
                                    defs = document.createElementNS(svgNs, 'defs');
                                    root.appendChild(defs);
                                }

                                let filter = root.querySelector('#stwfx-fisheye-filter');
                                if (!(filter instanceof SVGFilterElement)) {
                                    filter = document.createElementNS(svgNs, 'filter');
                                    filter.setAttribute('id', 'stwfx-fisheye-filter');
                                    filter.setAttribute('filterUnits', 'objectBoundingBox');
                                    filter.setAttribute('primitiveUnits', 'userSpaceOnUse');
                                    filter.setAttribute('x', '-10%');
                                    filter.setAttribute('y', '-10%');
                                    filter.setAttribute('width', '120%');
                                    filter.setAttribute('height', '120%');
                                    filter.setAttribute('color-interpolation-filters', 'sRGB');
                                    defs.appendChild(filter);
                                }

                                let mapNode = filter.querySelector('feImage');
                                if (!(mapNode instanceof SVGFEImageElement)) {
                                    mapNode = document.createElementNS(svgNs, 'feImage');
                                    mapNode.setAttribute('result', 'stwfxMap');
                                    mapNode.setAttribute('x', '0');
                                    mapNode.setAttribute('y', '0');
                                    mapNode.setAttribute('width', '100%');
                                    mapNode.setAttribute('height', '100%');
                                    mapNode.setAttribute('preserveAspectRatio', 'none');
                                    filter.appendChild(mapNode);
                                }

                                let displacement = filter.querySelector('feDisplacementMap');
                                if (!(displacement instanceof SVGFEDisplacementMapElement)) {
                                    displacement = document.createElementNS(svgNs, 'feDisplacementMap');
                                    displacement.setAttribute('in', 'SourceGraphic');
                                    displacement.setAttribute('in2', 'stwfxMap');
                                    displacement.setAttribute('xChannelSelector', 'R');
                                    displacement.setAttribute('yChannelSelector', 'G');
                                    displacement.setAttribute('edgeMode', 'duplicate');
                                    displacement.setAttribute('scale', '0');
                                    filter.appendChild(displacement);
                                }

                                this.fisheyeSvgRoot = root;
                                this.fisheyeSvgFilter = filter;
                                this.fisheyeMapNode = mapNode;
                                this.fisheyeDisplacementNode = displacement;
                                this.fisheyeFilterCss = 'url(#stwfx-fisheye-filter)';
                                this.fisheyeMapCacheKey = '';
                                this._fisheyeXlinkNs = xlinkNs;
                                return true;
                            },
                            buildFisheyeDisplacementDataUri(signedStrength, frameWidth, frameHeight, scalePx) {
                                const signed = clamp11(signedStrength);
                                const absStrength = Math.abs(signed);
                                if (absStrength <= 0.01) {
                                    return null;
                                }

                                const size = 512;
                                const canvas = document.createElement('canvas');
                                canvas.width = size;
                                canvas.height = size;
                                const ctx = canvas.getContext('2d', { alpha: false, desynchronized: true });
                                if (!ctx) {
                                    return null;
                                }

                                const image = ctx.createImageData(size, size);
                                const data = image.data;
                                const frameW = Math.max(2, Number(frameWidth) || 2);
                                const frameH = Math.max(2, Number(frameHeight) || 2);
                                const cxPx = frameW * 0.5;
                                const cyPx = frameH * 0.5;
                                const maxRadius = Math.SQRT2;
                                const effectiveScale = Math.max(8, Number(scalePx) || 8);
                                const dxField = new Float32Array(size * size);
                                const dyField = new Float32Array(size * size);
                                let dxSum = 0;
                                let dySum = 0;
                                let index = 0;
                                for (let y = 0; y < size; y++) {
                                    const ny = ((y + 0.5) / size) * 2 - 1;
                                    for (let x = 0; x < size; x++) {
                                        const nx = ((x + 0.5) / size) * 2 - 1;
                                        const r = Math.hypot(nx, ny);
                                        let dx = 0;
                                        let dy = 0;
                                        if (r > 1e-5) {
                                            const rn = Math.min(1, r / maxRadius);
                                            const p = 1 + absStrength * 1.9;
                                            let srcRn;
                                            if (signed >= 0) {
                                                // Barrel / fisheye lens (bulge): sample inward near center.
                                                srcRn = Math.pow(rn, p);
                                            } else {
                                                // Reverse lens (pinch).
                                                srcRn = 1 - Math.pow(1 - rn, p);
                                            }

                                            const srcRadius = srcRn * maxRadius;
                                            const dirX = nx / r;
                                            const dirY = ny / r;
                                            const srcNx = dirX * srcRadius;
                                            const srcNy = dirY * srcRadius;

                                            // Desired displacement in *pixels* for the actual element aspect ratio.
                                            const dxPx = (srcNx - nx) * cxPx;
                                            const dyPx = (srcNy - ny) * cyPx;

                                            // feDisplacementMap offset = scale * (channel - 0.5).
                                            // Encode pixel offsets into channel space using the chosen scale.
                                            dx = Math.max(-0.5, Math.min(0.5, dxPx / effectiveScale));
                                            dy = Math.max(-0.5, Math.min(0.5, dyPx / effectiveScale));
                                        }
                                        dxField[index] = dx;
                                        dyField[index] = dy;
                                        dxSum += dx;
                                        dySum += dy;
                                        index++;
                                    }
                                }

                                // Remove any tiny DC bias to prevent "whole frame shifts".
                                const count = Math.max(1, size * size);
                                const dxBias = dxSum / count;
                                const dyBias = dySum / count;

                                let p = 0;
                                for (let i = 0; i < count; i++) {
                                    const dx = Math.max(-0.5, Math.min(0.5, dxField[i] - dxBias));
                                    const dy = Math.max(-0.5, Math.min(0.5, dyField[i] - dyBias));
                                    data[p++] = Math.max(0, Math.min(255, Math.round((dx + 0.5) * 255)));
                                    data[p++] = Math.max(0, Math.min(255, Math.round((dy + 0.5) * 255)));
                                    data[p++] = 128;
                                    data[p++] = 255;
                                }

                                ctx.putImageData(image, 0, 0);
                                return canvas.toDataURL('image/png');
                            },
                            updateFisheyeFilter(strength, centerX, centerY) {
                                const signed = clamp11(strength);
                                const absStrength = Math.abs(signed);
                                this.fisheyeStrength = signed;
                                this.fisheyeCenterX = clamp01(centerX ?? 0.5);
                                this.fisheyeCenterY = clamp01(centerY ?? 0.5);
                                this.fisheyeEnabled = absStrength > 0.01;
                                // SVG-based fisheye is unstable in WebView2/Chromium on HTML video/canvas and
                                // often degenerates into frame shifts. Keep runtime state only; actual fisheye is
                                // rendered by the WebGL overlay in the post-FX loop.
                                this.fisheyeFilterCss = 'none';
                                if (this.jpegCanvas) {
                                    this.jpegCanvas.style.filter = 'none';
                                }
                                if (this.fisheyeOverlayCanvas) {
                                    this.fisheyeOverlayCanvas.style.filter = 'none';
                                }
                            },
                            getFisheyeCssFilter() {
                                return this.fisheyeEnabled && Math.abs(clamp11(this.fisheyeStrength)) > 0.01
                                    ? (this.fisheyeFilterCss || 'url(#stwfx-fisheye-filter)')
                                    : 'none';
                            },
                            composeVideoFilter(baseFilter) {
                                const base = typeof baseFilter === 'string' && baseFilter.length > 0 ? baseFilter : 'none';
                                const postFxOwnsVisual =
                                    (this.jpegDamageEnabled && clamp01(this.jpegStrength) > 0.0001) ||
                                    (this.fisheyeEnabled && Math.abs(clamp11(this.fisheyeStrength)) > 0.01);
                                const overlayVisible = this.jpegCanvas?.style.display === 'block' || this.fisheyeOverlayCanvas?.style.display === 'block';
                                return postFxOwnsVisual && overlayVisible ? 'none' : base;
                            },
                            applyJpegOverlayFisheyeFilter() {
                                if (!this.jpegCanvas) {
                                    return;
                                }
                                this.jpegCanvas.style.filter = 'none';
                                this.jpegCanvas.style.willChange = 'transform';
                            },
                            clampPlaybackRate(rate) {
                                const value = Number(rate);
                                if (!Number.isFinite(value)) {
                                    return 1;
                                }

                                return Math.max(0.1, Math.min(8.0, value));
                            },
                            getConfiguredPitchSemitones() {
                                return Math.max(-24, Math.min(24, Number(this.settings?.AudioPitchSemitones) || 0));
                            },
                            ensurePitchRateObserver() {
                                if (this.audioRateChangeHandler) {
                                    return;
                                }

                                this.audioRateChangeHandler = () => {
                                    if (!this.video) {
                                        return;
                                    }

                                    const currentRate = this.clampPlaybackRate(this.video.playbackRate);
                                    if (Math.abs(currentRate - this.audioExpectedPlaybackRate) <= 0.001)
                                    {
                                        return;
                                    }

                                    const pitchSemitones = this.getConfiguredPitchSemitones();
                                    const targetFactor = Math.pow(2, pitchSemitones / 12);
                                    this.audioBasePlaybackRate = currentRate;

                                    if (Math.abs(targetFactor - 1) > 0.001) {
                                        this.applyPitchPlaybackRate(pitchSemitones);
                                        return;
                                    }

                                    this.audioLastPitchFactor = 1;
                                    try {
                                        if ('preservesPitch' in this.video) {
                                            this.video.preservesPitch = true;
                                        }
                                        if ('webkitPreservesPitch' in this.video) {
                                            this.video.webkitPreservesPitch = true;
                                        }
                                        if ('mozPreservesPitch' in this.video) {
                                            this.video.mozPreservesPitch = true;
                                        }
                                    } catch {
                                        // Ignore unsupported pitch-preservation properties.
                                    }
                                };

                                this.video.addEventListener('ratechange', this.audioRateChangeHandler, true);
                            },
                            applyPitchPlaybackRate(semitones) {
                                const clampedSemitones = Math.max(-24, Math.min(24, Number(semitones) || 0));
                                const targetFactor = Math.pow(2, clampedSemitones / 12);
                                const currentRate = this.clampPlaybackRate(this.video.playbackRate);
                                const previousFactor = Number.isFinite(this.audioLastPitchFactor) && this.audioLastPitchFactor > 0.001
                                    ? this.audioLastPitchFactor
                                    : 1;
                                if (!Number.isFinite(this.audioBasePlaybackRate) || this.audioBasePlaybackRate < 0.1) {
                                    this.audioBasePlaybackRate = this.clampPlaybackRate(currentRate / previousFactor);
                                }

                                const baseRate = this.clampPlaybackRate(this.audioBasePlaybackRate);
                                const targetRate = this.clampPlaybackRate(baseRate * targetFactor);
                                if (Math.abs(currentRate - targetRate) > 0.001) {
                                    try {
                                        this.audioExpectedPlaybackRate = targetRate;
                                        this.video.playbackRate = targetRate;
                                    } catch {
                                        // Some players may temporarily reject playbackRate updates.
                                    }
                                }

                                const preservePitch = Math.abs(clampedSemitones) < 0.05;
                                try {
                                    if ('preservesPitch' in this.video) {
                                        this.video.preservesPitch = preservePitch;
                                    }
                                    if ('webkitPreservesPitch' in this.video) {
                                        this.video.webkitPreservesPitch = preservePitch;
                                    }
                                    if ('mozPreservesPitch' in this.video) {
                                        this.video.mozPreservesPitch = preservePitch;
                                    }
                                } catch {
                                    // Ignore unsupported pitch-preservation properties.
                                }

                                this.audioLastPitchFactor = targetFactor;
                            },
                            buildDistortionCurve(strength) {
                                const normalized = Math.max(0, Math.min(2, strength));
                                if (normalized <= 0.001) {
                                    return null;
                                }

                                const samples = 2048;
                                const curve = new Float32Array(samples);
                                const amount = 12 + normalized * 700;
                                const deg = Math.PI / 180;
                                for (let i = 0; i < samples; i++) {
                                    const x = (i * 2) / (samples - 1) - 1;
                                    curve[i] = ((3 + amount) * x * 20 * deg) / (Math.PI + amount * Math.abs(x));
                                }

                                return curve;
                            },
                            buildReverbImpulse(strength) {
                                if (!this.audioCtx) {
                                    return null;
                                }

                                const normalized = Math.max(0, Math.min(2, strength));
                                if (normalized <= 0.001) {
                                    return null;
                                }

                                const roundedKey = String(Math.round(normalized * 56));
                                if (this.audioLastReverbKey === roundedKey && this.audioReverbConvolver?.buffer) {
                                    return this.audioReverbConvolver.buffer;
                                }

                                const sampleRate = this.audioCtx.sampleRate || 48000;
                                const seconds = 0.45 + normalized * 4.0;
                                const decay = 1.8 + normalized * 5.0;
                                const length = Math.max(1, Math.floor(sampleRate * seconds));
                                const impulse = this.audioCtx.createBuffer(2, length, sampleRate);

                                for (let channel = 0; channel < impulse.numberOfChannels; channel++) {
                                    const data = impulse.getChannelData(channel);
                                    for (let i = 0; i < length; i++) {
                                        const t = i / (length - 1 || 1);
                                        const noise = Math.random() * 2 - 1;
                                        const damping = Math.pow(1 - t, decay);
                                        const stereoShape = channel === 0
                                            ? 0.92 + (1 - t) * 0.08
                                            : 0.85 + t * 0.15;
                                        data[i] = noise * damping * stereoShape;
                                    }
                                }

                                this.audioLastReverbKey = roundedKey;
                                return impulse;
                            },
                            ensureAudioGraph() {
                                if (this.audioUnsupported) {
                                    return false;
                                }

                                if (this.audioCtx &&
                                    this.audioSource &&
                                    this.audioInputGain &&
                                    this.audioEqLow &&
                                    this.audioEqMid &&
                                    this.audioEqHigh &&
                                    this.audioDistortionNode &&
                                    this.audioDryGain &&
                                    this.audioDelayNode &&
                                    this.audioDelayFeedbackGain &&
                                    this.audioEchoWetGain &&
                                    this.audioReverbConvolver &&
                                    this.audioReverbWetGain &&
                                    this.audioWobbleDelayNode &&
                                    this.audioWobbleLfoOsc &&
                                    this.audioWobbleLfoGain &&
                                    this.audioWobbleWetGain &&
                                    this.audioOutputGain)
                                {
                                    return true;
                                }

                                const resetAudioFields = () => {
                                    this.audioCtx = null;
                                    this.audioSource = null;
                                    this.audioInputGain = null;
                                    this.audioEqLow = null;
                                    this.audioEqMid = null;
                                    this.audioEqHigh = null;
                                    this.audioDistortionNode = null;
                                    this.audioDryGain = null;
                                    this.audioDelayNode = null;
                                    this.audioDelayFeedbackGain = null;
                                    this.audioEchoWetGain = null;
                                    this.audioReverbConvolver = null;
                                    this.audioReverbWetGain = null;
                                    this.audioWobbleDelayNode = null;
                                    this.audioWobbleLfoOsc = null;
                                    this.audioWobbleLfoGain = null;
                                    this.audioWobbleWetGain = null;
                                    this.audioOutputGain = null;
                                };

                                try {
                                    const AudioContextCtor = window.AudioContext || window.webkitAudioContext;
                                    if (!AudioContextCtor) {
                                        this.audioUnsupported = true;
                                        return false;
                                    }

                                    const ctx = new AudioContextCtor();
                                    const source = ctx.createMediaElementSource(this.video);
                                    const inputGain = ctx.createGain();
                                    const eqLow = ctx.createBiquadFilter();
                                    const eqMid = ctx.createBiquadFilter();
                                    const eqHigh = ctx.createBiquadFilter();
                                    const distortion = ctx.createWaveShaper();
                                    const dryGain = ctx.createGain();
                                    const delayNode = ctx.createDelay(1.5);
                                    const delayFeedback = ctx.createGain();
                                    const echoWetGain = ctx.createGain();
                                    const convolver = ctx.createConvolver();
                                    const reverbWetGain = ctx.createGain();
                                    const wobbleDelay = ctx.createDelay(0.12);
                                    const wobbleLfoOsc = ctx.createOscillator();
                                    const wobbleLfoGain = ctx.createGain();
                                    const wobbleWetGain = ctx.createGain();
                                    const outputGain = ctx.createGain();

                                    eqLow.type = 'lowshelf';
                                    eqLow.frequency.value = 180;
                                    eqMid.type = 'peaking';
                                    eqMid.frequency.value = 950;
                                    eqMid.Q.value = 0.9;
                                    eqHigh.type = 'highshelf';
                                    eqHigh.frequency.value = 3600;

                                    distortion.curve = null;
                                    distortion.oversample = 'none';
                                    delayNode.delayTime.value = 0.22;
                                    delayFeedback.gain.value = 0;
                                    echoWetGain.gain.value = 0;
                                    reverbWetGain.gain.value = 0;
                                    dryGain.gain.value = 1;
                                    outputGain.gain.value = 1;
                                    inputGain.gain.value = 1;

                                    wobbleDelay.delayTime.value = 0.025;
                                    wobbleWetGain.gain.value = 0;
                                    wobbleLfoOsc.type = 'sine';
                                    wobbleLfoOsc.frequency.value = 2.5;
                                    wobbleLfoGain.gain.value = 0;

                                    source.connect(inputGain);
                                    inputGain.connect(eqLow);
                                    eqLow.connect(eqMid);
                                    eqMid.connect(eqHigh);
                                    eqHigh.connect(distortion);

                                    distortion.connect(dryGain);
                                    dryGain.connect(outputGain);

                                    distortion.connect(delayNode);
                                    delayNode.connect(echoWetGain);
                                    echoWetGain.connect(outputGain);
                                    delayNode.connect(delayFeedback);
                                    delayFeedback.connect(delayNode);

                                    distortion.connect(convolver);
                                    convolver.connect(reverbWetGain);
                                    reverbWetGain.connect(outputGain);

                                    distortion.connect(wobbleDelay);
                                    wobbleDelay.connect(wobbleWetGain);
                                    wobbleWetGain.connect(outputGain);
                                    wobbleLfoOsc.connect(wobbleLfoGain);
                                    wobbleLfoGain.connect(wobbleDelay.delayTime);
                                    wobbleLfoOsc.start();

                                    outputGain.connect(ctx.destination);

                                    this.audioCtx = ctx;
                                    this.audioSource = source;
                                    this.audioInputGain = inputGain;
                                    this.audioEqLow = eqLow;
                                    this.audioEqMid = eqMid;
                                    this.audioEqHigh = eqHigh;
                                    this.audioDistortionNode = distortion;
                                    this.audioDryGain = dryGain;
                                    this.audioDelayNode = delayNode;
                                    this.audioDelayFeedbackGain = delayFeedback;
                                    this.audioEchoWetGain = echoWetGain;
                                    this.audioReverbConvolver = convolver;
                                    this.audioReverbWetGain = reverbWetGain;
                                    this.audioWobbleDelayNode = wobbleDelay;
                                    this.audioWobbleLfoOsc = wobbleLfoOsc;
                                    this.audioWobbleLfoGain = wobbleLfoGain;
                                    this.audioWobbleWetGain = wobbleWetGain;
                                    this.audioOutputGain = outputGain;
                                    this.audioLastReverbKey = '';
                                    this.audioLastDistortionKey = '';
                                    return true;
                                } catch {
                                    try {
                                        this.audioCtx?.close?.();
                                    } catch {
                                        // no-op
                                    }

                                    resetAudioFields();
                                    return false;
                                }
                            },
                            resetAudioNodeEffects() {
                                if (this.audioInputGain) {
                                    this.audioInputGain.gain.value = 1;
                                }
                                if (this.audioEqLow) {
                                    this.audioEqLow.gain.value = 0;
                                }
                                if (this.audioEqMid) {
                                    this.audioEqMid.gain.value = 0;
                                }
                                if (this.audioEqHigh) {
                                    this.audioEqHigh.gain.value = 0;
                                }
                                if (this.audioDistortionNode) {
                                    this.audioDistortionNode.curve = null;
                                    this.audioDistortionNode.oversample = 'none';
                                }
                                if (this.audioDelayNode) {
                                    this.audioDelayNode.delayTime.value = 0.22;
                                }
                                if (this.audioDelayFeedbackGain) {
                                    this.audioDelayFeedbackGain.gain.value = 0;
                                }
                                if (this.audioEchoWetGain) {
                                    this.audioEchoWetGain.gain.value = 0;
                                }
                                if (this.audioReverbConvolver) {
                                    this.audioReverbConvolver.buffer = null;
                                }
                                if (this.audioReverbWetGain) {
                                    this.audioReverbWetGain.gain.value = 0;
                                }
                                if (this.audioWobbleLfoGain) {
                                    this.audioWobbleLfoGain.gain.value = 0;
                                }
                                if (this.audioWobbleDelayNode) {
                                    this.audioWobbleDelayNode.delayTime.value = 0.025;
                                }
                                if (this.audioWobbleWetGain) {
                                    this.audioWobbleWetGain.gain.value = 0;
                                }
                                if (this.audioOutputGain) {
                                    this.audioOutputGain.gain.value = 1;
                                }

                                this.audioLastReverbKey = '';
                                this.audioLastDistortionKey = '';
                            },
                            resetAudioEffects() {
                                // Keep the unpitched user rate; current playbackRate may already
                                // include the pitch multiplier and must never become the new base.
                                this.applyPitchPlaybackRate(0);
                                this.resetAudioNodeEffects();
                            },
                            applyAudioEffects() {
                                if (!this.settings) {
                                    return;
                                }

                                this.ensurePitchRateObserver();

                                const volumeBoost = Math.max(0, Math.min(3, Number(this.settings.AudioVolumeBoost) || 0));
                                const pitchSemitones = Math.max(-24, Math.min(24, Number(this.settings.AudioPitchSemitones) || 0));
                                const reverb = Math.max(0, Math.min(2, Number(this.settings.AudioReverb) || 0));
                                const echo = Math.max(0, Math.min(2, Number(this.settings.AudioEcho) || 0));
                                const distortion = Math.max(0, Math.min(2, Number(this.settings.AudioDistortion) || 0));
                                const wobble = Math.max(0, Math.min(2, Number(this.settings.AudioWobble) || 0));
                                const eqLowDb = Math.max(-30, Math.min(30, Number(this.settings.AudioEqLowDb) || 0));
                                const eqMidDb = Math.max(-30, Math.min(30, Number(this.settings.AudioEqMidDb) || 0));
                                const eqHighDb = Math.max(-30, Math.min(30, Number(this.settings.AudioEqHighDb) || 0));

                                this.applyPitchPlaybackRate(pitchSemitones);

                                const needsNodeEffects = volumeBoost > 0.001 ||
                                    reverb > 0.001 ||
                                    echo > 0.001 ||
                                    distortion > 0.001 ||
                                    wobble > 0.001 ||
                                    Math.abs(eqLowDb) > 0.01 ||
                                    Math.abs(eqMidDb) > 0.01 ||
                                    Math.abs(eqHighDb) > 0.01;

                                if (!needsNodeEffects) {
                                    this.resetAudioNodeEffects();
                                    return;
                                }

                                if (!this.ensureAudioGraph()) {
                                    return;
                                }

                                try {
                                    this.audioCtx?.resume?.();
                                } catch {
                                    // no-op
                                }

                                if (this.audioInputGain) {
                                    this.audioInputGain.gain.value = 1 + volumeBoost * 2.5;
                                }
                                if (this.audioEqLow) {
                                    this.audioEqLow.gain.value = eqLowDb;
                                }
                                if (this.audioEqMid) {
                                    this.audioEqMid.gain.value = eqMidDb;
                                }
                                if (this.audioEqHigh) {
                                    this.audioEqHigh.gain.value = eqHighDb;
                                }
                                if (this.audioDistortionNode) {
                                    const distortionKey = String(Math.round(distortion * 1000));
                                    if (this.audioLastDistortionKey !== distortionKey) {
                                        this.audioDistortionNode.curve = this.buildDistortionCurve(distortion);
                                        this.audioDistortionNode.oversample = distortion > 0.001 ? '2x' : 'none';
                                        this.audioLastDistortionKey = distortionKey;
                                    }
                                }
                                if (this.audioDelayNode) {
                                    this.audioDelayNode.delayTime.value = 0.12 + echo * 0.44;
                                }
                                if (this.audioDelayFeedbackGain) {
                                    this.audioDelayFeedbackGain.gain.value = echo > 0.001 ? Math.min(0.97, 0.06 + echo * 0.43) : 0;
                                }
                                if (this.audioEchoWetGain) {
                                    this.audioEchoWetGain.gain.value = echo > 0.001 ? (0.04 + echo * 0.38) : 0;
                                }
                                if (this.audioReverbConvolver && this.audioReverbWetGain) {
                                    if (reverb > 0.001) {
                                        this.audioReverbConvolver.buffer = this.buildReverbImpulse(reverb);
                                        this.audioReverbWetGain.gain.value = 0.05 + reverb * 0.44;
                                    } else {
                                        this.audioReverbConvolver.buffer = null;
                                        this.audioReverbWetGain.gain.value = 0;
                                        this.audioLastReverbKey = '';
                                    }
                                }
                                if (this.audioWobbleDelayNode) {
                                    this.audioWobbleDelayNode.delayTime.value = wobble > 0.001
                                        ? (0.020 + wobble * 0.010)
                                        : 0.025;
                                }
                                if (this.audioWobbleLfoGain) {
                                    this.audioWobbleLfoGain.gain.value = wobble > 0.001 ? (0.003 + wobble * 0.009) : 0;
                                }
                                if (this.audioWobbleWetGain) {
                                    this.audioWobbleWetGain.gain.value = wobble > 0.001 ? (0.25 + wobble * 0.35) : 0;
                                }
                                if (this.audioWobbleLfoOsc && wobble > 0.001) {
                                    this.audioWobbleLfoOsc.frequency.value = 1.5 + wobble * 3.5;
                                }
                                if (this.audioOutputGain) {
                                    this.audioOutputGain.gain.value = 1;
                                }
                            },
                            closeAudioGraph() {
                                const disconnectNode = (node) => {
                                    if (!node || typeof node.disconnect !== 'function') {
                                        return;
                                    }

                                    try {
                                        node.disconnect();
                                    } catch {
                                        // Ignore disconnect races during navigation.
                                    }
                                };

                                disconnectNode(this.audioSource);
                                disconnectNode(this.audioInputGain);
                                disconnectNode(this.audioEqLow);
                                disconnectNode(this.audioEqMid);
                                disconnectNode(this.audioEqHigh);
                                disconnectNode(this.audioDistortionNode);
                                disconnectNode(this.audioDryGain);
                                disconnectNode(this.audioDelayNode);
                                disconnectNode(this.audioDelayFeedbackGain);
                                disconnectNode(this.audioEchoWetGain);
                                disconnectNode(this.audioReverbConvolver);
                                disconnectNode(this.audioReverbWetGain);
                                if (this.audioWobbleLfoOsc) {
                                    try { this.audioWobbleLfoOsc.stop(); } catch {}
                                }
                                disconnectNode(this.audioWobbleLfoOsc);
                                disconnectNode(this.audioWobbleLfoGain);
                                disconnectNode(this.audioWobbleDelayNode);
                                disconnectNode(this.audioWobbleWetGain);
                                disconnectNode(this.audioOutputGain);

                                if (this.audioCtx && typeof this.audioCtx.close === 'function') {
                                    try {
                                        this.audioCtx.close();
                                    } catch {
                                        // no-op
                                    }
                                }

                                this.audioCtx = null;
                                this.audioSource = null;
                                this.audioInputGain = null;
                                this.audioEqLow = null;
                                this.audioEqMid = null;
                                this.audioEqHigh = null;
                                this.audioDistortionNode = null;
                                this.audioDryGain = null;
                                this.audioDelayNode = null;
                                this.audioDelayFeedbackGain = null;
                                this.audioEchoWetGain = null;
                                this.audioReverbConvolver = null;
                                this.audioReverbWetGain = null;
                                this.audioOutputGain = null;
                                this.audioLastReverbKey = '';
                                this.audioLastDistortionKey = '';
                                this.audioLastPitchFactor = 1;
                            },
                            applyJpegArtifacts(baseSource, targetWidth, targetHeight, strength) {
                                if (!this.jpegCtx || !this.jpegScratchCtx) {
                                    return;
                                }

                                const s = clamp01(strength);
                                if (s <= 0.0001) {
                                    return;
                                }

                                // Stronger macro-pixelation baseline, with extra push near the top of the range.
                                const pixelBoost = s > 0.70 ? (s - 0.70) * 7.5 : 0;
                                const sampleFactor = 1.7 + s * 7.4 + pixelBoost;
                                const sampleWidth = Math.max(8, Math.round(targetWidth / sampleFactor));
                                const sampleHeight = Math.max(8, Math.round(targetHeight / sampleFactor));
                                if (!this.jpegBufferCanvas || this.jpegBufferCanvas.width !== sampleWidth || this.jpegBufferCanvas.height !== sampleHeight) {
                                    this.jpegBufferCanvas = document.createElement('canvas');
                                    this.jpegBufferCanvas.width = sampleWidth;
                                    this.jpegBufferCanvas.height = sampleHeight;
                                    this.jpegBufferCtx = this.jpegBufferCanvas.getContext('2d', { alpha: true, desynchronized: true });
                                }

                                if (!this.jpegBufferCtx) {
                                    return;
                                }

                                this.jpegBufferCtx.clearRect(0, 0, sampleWidth, sampleHeight);
                                this.jpegBufferCtx.imageSmoothingEnabled = true;
                                this.jpegBufferCtx.drawImage(baseSource, 0, 0, sampleWidth, sampleHeight);
                                this.jpegCtx.clearRect(0, 0, targetWidth, targetHeight);
                                this.jpegCtx.imageSmoothingEnabled = false;
                                this.jpegCtx.drawImage(this.jpegBufferCanvas, 0, 0, targetWidth, targetHeight);

                                // Stable snapshot for glitch passes; do not recursively sample already-mutated output.
                                this.jpegScratchCtx.clearRect(0, 0, targetWidth, targetHeight);
                                this.jpegScratchCtx.imageSmoothingEnabled = false;
                                this.jpegScratchCtx.drawImage(this.jpegCanvas, 0, 0, targetWidth, targetHeight);

                                const maxBlockSize = Math.max(2, Math.round(3 + s * 20));
                                const blockPasses = Math.round(24 + s * 240);
                                for (let i = 0; i < blockPasses; i++) {
                                    const w = 1 + Math.floor(Math.random() * maxBlockSize);
                                    const h = 1 + Math.floor(Math.random() * maxBlockSize);
                                    const x = Math.floor(Math.random() * Math.max(1, targetWidth - w + 1));
                                    const y = Math.floor(Math.random() * Math.max(1, targetHeight - h + 1));
                                    const sx = Math.max(0, Math.min(targetWidth - w, x + Math.round((Math.random() - 0.5) * (6 + s * 70))));
                                    const sy = Math.max(0, Math.min(targetHeight - h, y + Math.round((Math.random() - 0.5) * (4 + s * 40))));
                                    this.jpegCtx.globalAlpha = 0.15 + Math.random() * (0.18 + s * 0.35);
                                    this.jpegCtx.drawImage(this.jpegScratchCanvas, sx, sy, w, h, x, y, w, h);
                                    this.jpegCtx.globalAlpha = 1;
                                }

                                const stripPasses = Math.round(4 + s * 26);
                                for (let i = 0; i < stripPasses; i++) {
                                    const horizontal = Math.random() < 0.8;
                                    if (horizontal) {
                                        const h = Math.max(1, Math.round(1 + Math.random() * (2 + s * 12)));
                                        const y = Math.floor(Math.random() * Math.max(1, targetHeight - h + 1));
                                        const shift = Math.round((Math.random() - 0.5) * (6 + s * 120));
                                        const sx = Math.max(0, shift);
                                        const tx = Math.max(0, -shift);
                                        const sw = targetWidth - Math.abs(shift);
                                        if (sw > 1) {
                                            this.jpegCtx.globalAlpha = 0.22 + Math.random() * (0.24 + s * 0.34);
                                            this.jpegCtx.drawImage(this.jpegScratchCanvas, sx, y, sw, h, tx, y, sw, h);
                                            this.jpegCtx.globalAlpha = 1;
                                        }
                                    }
                                    else
                                    {
                                        const w = Math.max(1, Math.round(1 + Math.random() * (1 + s * 5)));
                                        const x = Math.floor(Math.random() * Math.max(1, targetWidth - w + 1));
                                        const shift = Math.round((Math.random() - 0.5) * (4 + s * 60));
                                        const sy = Math.max(0, shift);
                                        const ty = Math.max(0, -shift);
                                        const sh = targetHeight - Math.abs(shift);
                                        if (sh > 1) {
                                            this.jpegCtx.globalAlpha = 0.10 + Math.random() * (0.14 + s * 0.22);
                                            this.jpegCtx.drawImage(this.jpegScratchCanvas, x, sy, w, sh, x, ty, w, sh);
                                            this.jpegCtx.globalAlpha = 1;
                                        }
                                    }
                                }

                                const dotPasses = Math.round(targetWidth * targetHeight * (0.0008 + s * 0.0075));
                                for (let i = 0; i < dotPasses; i++) {
                                    const x = Math.floor(Math.random() * targetWidth);
                                    const y = Math.floor(Math.random() * targetHeight);
                                    const alpha = (0.05 + Math.random() * (0.10 + s * 0.26)).toFixed(3);
                                    if (Math.random() < 0.15 + s * 0.35) {
                                        this.jpegCtx.fillStyle = `rgba(${Math.floor(Math.random() * 255)},${Math.floor(Math.random() * 255)},${Math.floor(Math.random() * 255)},${alpha})`;
                                    }
                                    else
                                    {
                                        const m = Math.random() < 0.5 ? 255 : 0;
                                        this.jpegCtx.fillStyle = `rgba(${m},${m},${m},${alpha})`;
                                    }

                                    this.jpegCtx.fillRect(x, y, 1, 1);
                                }

                                // Full-frame flicker only at the extreme end so mid/high values stay usable.
                                if (s > 0.95) {
                                    const overdrive = (s - 0.95) / 0.05;
                                    const flickerChance = 0.18 + overdrive * 0.70;
                                    if (Math.random() < flickerChance) {
                                        this.jpegCtx.globalAlpha = 0.10 + overdrive * (0.18 + Math.random() * 0.32);
                                        this.jpegCtx.fillStyle = Math.random() < 0.5 ? 'rgba(0,0,0,1)' : 'rgba(255,255,255,1)';
                                        this.jpegCtx.fillRect(0, 0, targetWidth, targetHeight);
                                    }
                                }

                                this.jpegCtx.globalAlpha = 1;
                                this.jpegCtx.imageSmoothingEnabled = false;
                            },
                            applyFisheyeDistortion(sourceCanvas, targetWidth, targetHeight, strength) {
                                if (!sourceCanvas) {
                                    return sourceCanvas;
                                }

                                const signed = clamp11(strength);
                                const absStrength = Math.abs(signed);
                                if (absStrength <= 0.01) {
                                    return sourceCanvas;
                                }

                                if (!this.fisheyeDistortCanvas ||
                                    this.fisheyeDistortCanvas.width !== targetWidth ||
                                    this.fisheyeDistortCanvas.height !== targetHeight)
                                {
                                    this.fisheyeDistortCanvas = document.createElement('canvas');
                                    this.fisheyeDistortCanvas.width = targetWidth;
                                    this.fisheyeDistortCanvas.height = targetHeight;
                                    this.fisheyeDistortCtx = this.fisheyeDistortCanvas.getContext('2d', { alpha: true, desynchronized: true });
                                    this.fisheyeMap = null;
                                    this.fisheyeMapWidth = 0;
                                    this.fisheyeMapHeight = 0;
                                    this.fisheyeMapStrength = 999;
                                }

                                if (!this.fisheyeDistortCtx) {
                                    return sourceCanvas;
                                }

                                try {
                                    const ctx = this.fisheyeDistortCtx;
                                    const cx = targetWidth * 0.5;
                                    const cy = targetHeight * 0.5;
                                    const maxNormRadius = Math.SQRT2; // corners of normalized rect [-1..1]
                                    const tile = Math.max(3, Math.round(9 - absStrength * 4));

                                    // Full-frame warp. Start from original frame to hide any tiny seams.
                                    ctx.clearRect(0, 0, targetWidth, targetHeight);
                                    ctx.imageSmoothingEnabled = true;
                                    try {
                                        ctx.imageSmoothingQuality = 'high';
                                    } catch {
                                        // no-op
                                    }
                                    ctx.drawImage(sourceCanvas, 0, 0, targetWidth, targetHeight);

                                    const mapRadius = (rn) => {
                                        const t = Math.max(0, Math.min(1, rn));
                                        if (signed >= 0) {
                                            // Barrel / fisheye lens: magnify center, compress outer area.
                                            const p = 1 + absStrength * 1.25;
                                            return Math.pow(t, p);
                                        }

                                        // Pinch (reverse fisheye).
                                        const p = 1 + absStrength * 1.25;
                                        return 1 - Math.pow(1 - t, p);
                                    };

                                    for (let y = 0; y < targetHeight; y += tile) {
                                        const h = Math.min(tile, targetHeight - y);
                                        for (let x = 0; x < targetWidth; x += tile) {
                                            const w = Math.min(tile, targetWidth - x);
                                            const nx = ((x + w * 0.5) - cx) / Math.max(1, cx);
                                            const ny = ((y + h * 0.5) - cy) / Math.max(1, cy);
                                            const rUnit = Math.hypot(nx, ny);
                                            const rn = Math.max(0, Math.min(1, rUnit / maxNormRadius));
                                            if (rUnit < 1e-6) {
                                                continue;
                                            }

                                            const srcRn = mapRadius(rn);
                                            const scaleNorm = (srcRn * maxNormRadius) / rUnit;
                                            const srcNx = nx * scaleNorm;
                                            const srcNy = ny * scaleNorm;
                                            const sxCenter = cx + srcNx * cx;
                                            const syCenter = cy + srcNy * cy;

                                            // Approximate local derivative for smoother lens look.
                                            const eps = 1 / Math.max(targetWidth, targetHeight);
                                            const rn2 = Math.max(0, Math.min(1, rn + eps));
                                            const srcRn2 = mapRadius(rn2);
                                            const deriv = Math.max(0.25, Math.min(3.2, (srcRn2 - srcRn) / Math.max(eps, rn2 - rn)));
                                            const localScale = Math.max(0.28, Math.min(3.0, deriv));
                                            const srcW = Math.max(1, w * localScale);
                                            const srcH = Math.max(1, h * localScale);
                                            const sx = Math.max(0, Math.min(targetWidth - srcW, sxCenter - srcW * 0.5));
                                            const sy = Math.max(0, Math.min(targetHeight - srcH, syCenter - srcH * 0.5));

                                            // Slight overlap to hide tile seams.
                                            const expand = 0.9;
                                            const dxDraw = Math.max(0, x - expand);
                                            const dyDraw = Math.max(0, y - expand);
                                            const dwDraw = Math.min(targetWidth - dxDraw, w + expand * 2);
                                            const dhDraw = Math.min(targetHeight - dyDraw, h + expand * 2);

                                            ctx.drawImage(
                                                sourceCanvas,
                                                sx,
                                                sy,
                                                srcW,
                                                srcH,
                                                dxDraw,
                                                dyDraw,
                                                dwDraw,
                                                dhDraw);
                                        }
                                    }

                                    return this.fisheyeDistortCanvas;
                                } catch {
                                    return sourceCanvas;
                                }
                            },
                            ensureFisheyeOverlay() {
                                if (this.fisheyeOverlayCanvas && this.fisheyeOverlayCanvas.isConnected) {
                                    const host = this.video.closest('.html5-video-container') || this.video.parentElement || document.body || document.documentElement;
                                    if (host && this.fisheyeOverlayCanvas.parentElement !== host) {
                                        try {
                                            host.appendChild(this.fisheyeOverlayCanvas);
                                        } catch {
                                            // no-op
                                        }
                                    }

                                    return this.fisheyeOverlayCanvas;
                                }

                                if (this.fisheyeOverlayCanvas && !this.fisheyeOverlayCanvas.isConnected) {
                                    this.fisheyeOverlayCanvas = null;
                                    this.fisheyeGl = null;
                                    this.fisheyeGlProgram = null;
                                    this.fisheyeGlTexture = null;
                                    this.fisheyeGlPosBuffer = null;
                                    this.fisheyeGlUvBuffer = null;
                                    this.fisheyeGlUniformTex = null;
                                    this.fisheyeGlUniformStrength = null;
                                    this.fisheyeGlUniformCenter = null;
                                    this.fisheyeGlAttribPos = -1;
                                    this.fisheyeGlAttribUv = -1;
                                }

                                let canvas = document.getElementById('stwfx-fisheye');
                                if (canvas && !(canvas instanceof HTMLCanvasElement)) {
                                    canvas.remove();
                                    canvas = null;
                                }

                                const host = this.video.closest('.html5-video-container') || this.video.parentElement || document.body || document.documentElement;
                                if (!canvas) {
                                    canvas = document.createElement('canvas');
                                    canvas.id = 'stwfx-fisheye';
                                    canvas.style.position = host === document.body || host === document.documentElement ? 'fixed' : 'absolute';
                                    canvas.style.left = '0';
                                    canvas.style.top = '0';
                                    canvas.style.width = '1px';
                                    canvas.style.height = '1px';
                                    canvas.style.pointerEvents = 'none';
                                    canvas.style.mixBlendMode = 'normal';
                                    canvas.style.zIndex = host === document.body || host === document.documentElement ? '2147483646' : '3';
                                    canvas.style.display = 'none';
                                    if (host instanceof HTMLElement) {
                                        const hostStyle = window.getComputedStyle(host);
                                        if (hostStyle.position === 'static') {
                                            host.style.setProperty('position', 'relative', 'important');
                                        }
                                    }
                                    host.appendChild(canvas);
                                } else if (host && canvas.parentElement !== host) {
                                    if (host instanceof HTMLElement) {
                                        const hostStyle = window.getComputedStyle(host);
                                        if (hostStyle.position === 'static') {
                                            host.style.setProperty('position', 'relative', 'important');
                                        }
                                    }

                                    canvas.style.position = host === document.body || host === document.documentElement ? 'fixed' : 'absolute';
                                    canvas.style.zIndex = host === document.body || host === document.documentElement ? '2147483646' : '3';
                                    host.appendChild(canvas);
                                }

                                this.fisheyeOverlayCanvas = canvas instanceof HTMLCanvasElement ? canvas : null;
                                return this.fisheyeOverlayCanvas;
                            },
                            hideFisheyeOverlay(clearFrame) {
                                const canvas = this.fisheyeOverlayCanvas;
                                if (!canvas) {
                                    return;
                                }

                                canvas.style.removeProperty('transform');
                                canvas.style.removeProperty('transform-origin');
                                canvas.style.filter = 'none';
                                canvas.style.display = 'none';
                                if (clearFrame && this.fisheyeGl && typeof this.fisheyeGl.clear === 'function') {
                                    try {
                                        this.fisheyeGl.viewport(0, 0, canvas.width || 1, canvas.height || 1);
                                        this.fisheyeGl.clearColor(0, 0, 0, 0);
                                        this.fisheyeGl.clear(this.fisheyeGl.COLOR_BUFFER_BIT);
                                    } catch {
                                        // no-op
                                    }
                                }
                            },
                            ensureFisheyeGl() {
                                if (this.fisheyeGlSupported === false) {
                                    return false;
                                }

                                const canvas = this.ensureFisheyeOverlay();
                                if (!(canvas instanceof HTMLCanvasElement)) {
                                    return false;
                                }

                                if (this.fisheyeGl &&
                                    this.fisheyeGl.canvas === canvas &&
                                    this.fisheyeGlProgram &&
                                    this.fisheyeGlTexture &&
                                    this.fisheyeGlPosBuffer &&
                                    this.fisheyeGlUvBuffer)
                                {
                                    return true;
                                }

                                const gl = canvas.getContext('webgl', {
                                    alpha: true,
                                    antialias: true,
                                    depth: false,
                                    stencil: false,
                                    preserveDrawingBuffer: false,
                                    premultipliedAlpha: true,
                                    desynchronized: true
                                }) || canvas.getContext('experimental-webgl', {
                                    alpha: true,
                                    antialias: true,
                                    depth: false,
                                    stencil: false,
                                    preserveDrawingBuffer: false,
                                    premultipliedAlpha: true
                                });

                                if (!gl) {
                                    this.fisheyeGlSupported = false;
                                    return false;
                                }

                                const compile = (type, source) => {
                                    const shader = gl.createShader(type);
                                    if (!shader) {
                                        return null;
                                    }
                                    gl.shaderSource(shader, source);
                                    gl.compileShader(shader);
                                    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) {
                                        try {
                                            gl.deleteShader(shader);
                                        } catch {
                                            // no-op
                                        }
                                        return null;
                                    }
                                    return shader;
                                };

                                const vertexSource = `
                                    attribute vec2 aPosition;
                                    attribute vec2 aUv;
                                    varying vec2 vUv;
                                    void main() {
                                        vUv = aUv;
                                        gl_Position = vec4(aPosition, 0.0, 1.0);
                                    }
                                `;
                                const fragmentSource = `
                                    precision mediump float;
                                    varying vec2 vUv;
                                    uniform sampler2D uTex;
                                    uniform float uStrength;
                                    uniform vec2 uCenter;

                                    void main() {
                                        vec2 center = clamp(uCenter, vec2(0.0), vec2(1.0));
                                        vec2 p = (vUv - center) * 2.0;
                                        float r = length(p);
                                        vec2 uv = vUv;
                                        float s = clamp(uStrength, -1.0, 1.0);
                                        if (abs(s) > 0.0001 && r > 0.00001) {
                                            vec2 edge = vec2(
                                                max(center.x, 1.0 - center.x),
                                                max(center.y, 1.0 - center.y)
                                            ) * 2.0;
                                            float maxR = max(0.0001, length(edge));
                                            float rn = clamp(r / maxR, 0.0, 1.0);
                                            float pw = 1.0 + abs(s) * 1.85;
                                            float srcRn = s >= 0.0
                                                ? pow(rn, pw)
                                                : (1.0 - pow(1.0 - rn, pw));
                                            float srcR = srcRn * maxR;
                                            vec2 srcP = (p / r) * srcR;
                                            uv = clamp(center + srcP * 0.5, 0.0, 1.0);
                                        }
                                        gl_FragColor = texture2D(uTex, uv);
                                    }
                                `;

                                const vs = compile(gl.VERTEX_SHADER, vertexSource);
                                const fs = compile(gl.FRAGMENT_SHADER, fragmentSource);
                                if (!vs || !fs) {
                                    this.fisheyeGlSupported = false;
                                    return false;
                                }

                                const program = gl.createProgram();
                                if (!program) {
                                    this.fisheyeGlSupported = false;
                                    return false;
                                }
                                gl.attachShader(program, vs);
                                gl.attachShader(program, fs);
                                gl.linkProgram(program);
                                try {
                                    gl.deleteShader(vs);
                                    gl.deleteShader(fs);
                                } catch {
                                    // no-op
                                }
                                if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
                                    try {
                                        gl.deleteProgram(program);
                                    } catch {
                                        // no-op
                                    }
                                    this.fisheyeGlSupported = false;
                                    return false;
                                }

                                const posBuffer = gl.createBuffer();
                                const uvBuffer = gl.createBuffer();
                                const texture = gl.createTexture();
                                if (!posBuffer || !uvBuffer || !texture) {
                                    this.fisheyeGlSupported = false;
                                    return false;
                                }

                                gl.bindBuffer(gl.ARRAY_BUFFER, posBuffer);
                                gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([
                                    -1, -1,
                                     1, -1,
                                    -1,  1,
                                     1,  1
                                ]), gl.STATIC_DRAW);

                                gl.bindBuffer(gl.ARRAY_BUFFER, uvBuffer);
                                gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([
                                    0, 0,
                                    1, 0,
                                    0, 1,
                                    1, 1
                                ]), gl.STATIC_DRAW);

                                gl.bindTexture(gl.TEXTURE_2D, texture);
                                gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
                                gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
                                gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
                                gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
                                gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true);
                                try {
                                    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
                                } catch {
                                    // no-op
                                }

                                const attribPos = gl.getAttribLocation(program, 'aPosition');
                                const attribUv = gl.getAttribLocation(program, 'aUv');
                                const uniformTex = gl.getUniformLocation(program, 'uTex');
                                const uniformStrength = gl.getUniformLocation(program, 'uStrength');
                                const uniformCenter = gl.getUniformLocation(program, 'uCenter');

                                this.fisheyeGl = gl;
                                this.fisheyeGlProgram = program;
                                this.fisheyeGlTexture = texture;
                                this.fisheyeGlPosBuffer = posBuffer;
                                this.fisheyeGlUvBuffer = uvBuffer;
                                this.fisheyeGlUniformTex = uniformTex;
                                this.fisheyeGlUniformStrength = uniformStrength;
                                this.fisheyeGlUniformCenter = uniformCenter;
                                this.fisheyeGlAttribPos = attribPos;
                                this.fisheyeGlAttribUv = attribUv;
                                this.fisheyeGlSupported = true;
                                return true;
                            },
                            renderFisheyeOverlayFrame(sourceElement, rect, filtersAlreadyBaked) {
                                if (!sourceElement) {
                                    this.hideFisheyeOverlay(false);
                                    return false;
                                }

                                if (!this.ensureFisheyeGl()) {
                                    this.hideFisheyeOverlay(false);
                                    return false;
                                }

                                const canvas = this.fisheyeOverlayCanvas;
                                const gl = this.fisheyeGl;
                                if (!(canvas instanceof HTMLCanvasElement) || !gl || !this.fisheyeGlProgram || !this.fisheyeGlTexture) {
                                    this.hideFisheyeOverlay(false);
                                    return false;
                                }

                                const parentRect = canvas.parentElement?.getBoundingClientRect?.() || null;
                                const useFixedPosition = !parentRect ||
                                    canvas.parentElement === document.body ||
                                    canvas.parentElement === document.documentElement;
                                const cssLeft = useFixedPosition ? rect.left : (rect.left - parentRect.left);
                                const cssTop = useFixedPosition ? rect.top : (rect.top - parentRect.top);
                                canvas.style.position = useFixedPosition ? 'fixed' : 'absolute';
                                canvas.style.left = `${cssLeft.toFixed(3)}px`;
                                canvas.style.top = `${cssTop.toFixed(3)}px`;
                                canvas.style.width = `${rect.width.toFixed(3)}px`;
                                canvas.style.height = `${rect.height.toFixed(3)}px`;
                                canvas.style.display = 'block';
                                canvas.style.mixBlendMode = 'normal';
                                canvas.style.opacity = '1';

                                const fxFlags = Array.isArray(this.settings?.Flags) ? this.settings.Flags : [];
                                const overlayScaleX = fxFlags[11] === true ? -1 : 1;
                                const overlayScaleY = fxFlags[14] === true ? -1 : 1;
                                const shakeEnabled = fxFlags[10] === true;
                                const tx = shakeEnabled ? this.shakeX : 0;
                                const ty = shakeEnabled ? this.shakeY : 0;
                                canvas.style.transformOrigin = 'center center';
                                canvas.style.transform = `translate3d(${tx.toFixed(2)}px, ${ty.toFixed(2)}px, 0) scale(${overlayScaleX}, ${overlayScaleY})`;
                                canvas.style.filter = filtersAlreadyBaked ? 'none' : this.postFxBaseFilter;
                                canvas.style.willChange = 'transform, filter';

                                const dpr = Math.min(1.5, Math.max(1, Number(window.devicePixelRatio) || 1));
                                const targetWidth = Math.max(2, Math.round(rect.width * dpr));
                                const targetHeight = Math.max(2, Math.round(rect.height * dpr));
                                if (canvas.width !== targetWidth || canvas.height !== targetHeight) {
                                    canvas.width = targetWidth;
                                    canvas.height = targetHeight;
                                }

                                try {
                                    gl.viewport(0, 0, targetWidth, targetHeight);
                                    gl.disable(gl.BLEND);
                                    gl.useProgram(this.fisheyeGlProgram);

                                    gl.bindBuffer(gl.ARRAY_BUFFER, this.fisheyeGlPosBuffer);
                                    gl.enableVertexAttribArray(this.fisheyeGlAttribPos);
                                    gl.vertexAttribPointer(this.fisheyeGlAttribPos, 2, gl.FLOAT, false, 0, 0);

                                    gl.bindBuffer(gl.ARRAY_BUFFER, this.fisheyeGlUvBuffer);
                                    gl.enableVertexAttribArray(this.fisheyeGlAttribUv);
                                    gl.vertexAttribPointer(this.fisheyeGlAttribUv, 2, gl.FLOAT, false, 0, 0);

                                    gl.activeTexture(gl.TEXTURE0);
                                    gl.bindTexture(gl.TEXTURE_2D, this.fisheyeGlTexture);
                                    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true);
                                    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, sourceElement);

                                    if (this.fisheyeGlUniformTex) {
                                        gl.uniform1i(this.fisheyeGlUniformTex, 0);
                                    }
                                    if (this.fisheyeGlUniformStrength) {
                                        gl.uniform1f(this.fisheyeGlUniformStrength, clamp11(this.fisheyeStrength));
                                    }
                                    if (this.fisheyeGlUniformCenter) {
                                        gl.uniform2f(
                                            this.fisheyeGlUniformCenter,
                                            clamp01(this.fisheyeCenterX),
                                            1.0 - clamp01(this.fisheyeCenterY));
                                    }

                                    gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
                                    return true;
                                } catch {
                                    this.fisheyeGlSupported = false;
                                    this.hideFisheyeOverlay(false);
                                    return false;
                                }
                            },
                            ensureJpegOverlay() {
                                if (this.jpegCanvas && this.jpegCtx && this.jpegCanvas.isConnected) {
                                    const host = this.video.closest('.html5-video-container') || this.video.parentElement || document.body || document.documentElement;
                                    if (host && this.jpegCanvas.parentElement !== host) {
                                        try {
                                            host.appendChild(this.jpegCanvas);
                                        } catch {
                                            // no-op
                                        }
                                    }

                                    return this.jpegCanvas;
                                }

                                if (this.jpegCanvas && !this.jpegCanvas.isConnected) {
                                    this.jpegCanvas = null;
                                    this.jpegCtx = null;
                                }

                                let canvas = document.getElementById('stwfx-jpeg');
                                if (canvas && !(canvas instanceof HTMLCanvasElement)) {
                                    canvas.remove();
                                    canvas = null;
                                }

                                const host = this.video.closest('.html5-video-container') || this.video.parentElement || document.body || document.documentElement;
                                if (!canvas) {
                                    canvas = document.createElement('canvas');
                                    canvas.id = 'stwfx-jpeg';
                                    canvas.style.position = host === document.body || host === document.documentElement ? 'fixed' : 'absolute';
                                    canvas.style.left = '0';
                                    canvas.style.top = '0';
                                    canvas.style.width = '1px';
                                    canvas.style.height = '1px';
                                    canvas.style.pointerEvents = 'none';
                                    canvas.style.mixBlendMode = 'normal';
                                    canvas.style.zIndex = host === document.body || host === document.documentElement ? '2147483645' : '2';
                                    canvas.style.display = 'none';
                                    if (host instanceof HTMLElement) {
                                        const hostStyle = window.getComputedStyle(host);
                                        if (hostStyle.position === 'static') {
                                            host.style.setProperty('position', 'relative', 'important');
                                        }
                                    }
                                    host.appendChild(canvas);
                                } else if (host && canvas.parentElement !== host) {
                                    if (host instanceof HTMLElement) {
                                        const hostStyle = window.getComputedStyle(host);
                                        if (hostStyle.position === 'static') {
                                            host.style.setProperty('position', 'relative', 'important');
                                        }
                                    }

                                    canvas.style.position = host === document.body || host === document.documentElement ? 'fixed' : 'absolute';
                                    canvas.style.zIndex = host === document.body || host === document.documentElement ? '2147483645' : '2';
                                    host.appendChild(canvas);
                                }

                                if (!(canvas instanceof HTMLCanvasElement)) {
                                    return null;
                                }

                                this.jpegCanvas = canvas;
                                this.jpegCtx = canvas.getContext('2d', { alpha: true, desynchronized: true, willReadFrequently: true });
                                return this.jpegCanvas;
                            },
                            isPostFxActive() {
                                return (this.jpegDamageEnabled && clamp01(this.jpegStrength) > 0.0001) ||
                                    (this.fisheyeEnabled && Math.abs(clamp11(this.fisheyeStrength)) > 0.01);
                            },
                            stopPostFxLoop(clearOverlay) {
                                if (this.postFxRafId) {
                                    cancelAnimationFrame(this.postFxRafId);
                                    this.postFxRafId = 0;
                                }

                                this.postFxRunning = false;
                                if (clearOverlay && this.jpegCanvas) {
                                    this.jpegCanvas.style.removeProperty('transform');
                                    this.jpegCanvas.style.removeProperty('transform-origin');
                                    this.jpegCanvas.style.filter = 'none';
                                    this.jpegCanvas.style.display = 'none';
                                    this.jpegCanvas.style.opacity = '1';
                                    if (this.jpegCtx) {
                                        this.jpegCtx.clearRect(0, 0, this.jpegCanvas.width, this.jpegCanvas.height);
                                    }
                                }
                                if (clearOverlay) {
                                    this.hideFisheyeOverlay(true);
                                }
                            },
                            ensurePostFxLoop() {
                                if (!this.isPostFxActive()) {
                                    this.stopPostFxLoop(true);
                                    return;
                                }

                                this.renderJpegDamageFrame();
                                if (this.postFxRunning) {
                                    return;
                                }

                                this.postFxRunning = true;
                                this.postFxRafId = requestAnimationFrame(this.postFxTick);
                            },
                            stopFisheye() {
                                this.updateFisheyeFilter(0, this.fisheyeCenterX, this.fisheyeCenterY);
                                this.applyJpegOverlayFisheyeFilter();
                                this.ensurePostFxLoop();
                            },
                            startFisheye(strength, centerX, centerY) {
                                this.updateFisheyeFilter(strength, centerX, centerY);
                                this.applyJpegOverlayFisheyeFilter();
                                this.ensurePostFxLoop();
                            },
                            stopJpegDamage() {
                                this.jpegDamageEnabled = false;
                                this.jpegStrength = 0;
                                this.applyJpegOverlayFisheyeFilter();
                                this.ensurePostFxLoop();
                            },
                            renderJpegDamageFrame() {
                                if (!this.isPostFxActive()) {
                                    this.stopPostFxLoop(true);
                                    return;
                                }

                                const rect = this.video.getBoundingClientRect();
                                if (!Number.isFinite(rect.width) || !Number.isFinite(rect.height) || rect.width < 2 || rect.height < 2) {
                                    this.stopPostFxLoop(true);
                                    return;
                                }

                                const strength = this.jpegDamageEnabled ? clamp01(this.jpegStrength) : 0;
                                const fisheye = this.fisheyeEnabled ? clamp11(this.fisheyeStrength) : 0;
                                const fisheyeAbs = Math.abs(fisheye);
                                const jpegActive = strength > 0.0001;
                                const fisheyeActive = fisheyeAbs > 0.01;

                                try {
                                    let jpegRendered = false;

                                    if (jpegActive) {
                                        if (!this.ensureJpegOverlay()) {
                                            return;
                                        }
                                        if (!this.jpegCanvas || !this.jpegCtx) {
                                            return;
                                        }

                                        this.jpegCanvas.style.display = 'block';
                                        const parentRect = this.jpegCanvas.parentElement?.getBoundingClientRect?.() || null;
                                        const useFixedPosition = !parentRect ||
                                            this.jpegCanvas.parentElement === document.body ||
                                            this.jpegCanvas.parentElement === document.documentElement;
                                        const cssLeft = useFixedPosition ? rect.left : (rect.left - parentRect.left);
                                        const cssTop = useFixedPosition ? rect.top : (rect.top - parentRect.top);
                                        this.jpegCanvas.style.position = useFixedPosition ? 'fixed' : 'absolute';
                                        this.jpegCanvas.style.left = `${cssLeft.toFixed(3)}px`;
                                        this.jpegCanvas.style.top = `${cssTop.toFixed(3)}px`;
                                        this.jpegCanvas.style.width = `${rect.width.toFixed(3)}px`;
                                        this.jpegCanvas.style.height = `${rect.height.toFixed(3)}px`;
                                        const fxFlags = Array.isArray(this.settings?.Flags) ? this.settings.Flags : [];
                                        const overlayScaleX = fxFlags[11] === true ? -1 : 1;
                                        const overlayScaleY = fxFlags[14] === true ? -1 : 1;
                                        const shakeEnabled = fxFlags[10] === true;
                                        const tx = shakeEnabled ? this.shakeX : 0;
                                        const ty = shakeEnabled ? this.shakeY : 0;
                                        this.jpegCanvas.style.transformOrigin = 'center center';
                                        this.jpegCanvas.style.transform = `translate3d(${tx.toFixed(2)}px, ${ty.toFixed(2)}px, 0) scale(${overlayScaleX}, ${overlayScaleY})`;

                                        const maxSide = 1280;
                                        const renderScale = Math.min(1, maxSide / Math.max(rect.width, rect.height));
                                        const targetWidth = Math.max(2, Math.round(rect.width * renderScale));
                                        const targetHeight = Math.max(2, Math.round(rect.height * renderScale));
                                        if (this.jpegCanvas.width !== targetWidth || this.jpegCanvas.height !== targetHeight) {
                                            this.jpegCanvas.width = targetWidth;
                                            this.jpegCanvas.height = targetHeight;
                                        }

                                        if (!this.jpegScratchCanvas || this.jpegScratchCanvas.width !== targetWidth || this.jpegScratchCanvas.height !== targetHeight) {
                                            this.jpegScratchCanvas = document.createElement('canvas');
                                            this.jpegScratchCanvas.width = targetWidth;
                                            this.jpegScratchCanvas.height = targetHeight;
                                            this.jpegScratchCtx = this.jpegScratchCanvas.getContext('2d', { alpha: true, desynchronized: true, willReadFrequently: true });
                                        }

                                        if (!this.jpegScratchCtx) {
                                            this.stopPostFxLoop(true);
                                            return;
                                        }

                                        this.jpegScratchCtx.clearRect(0, 0, targetWidth, targetHeight);
                                        this.jpegScratchCtx.filter = this.postFxBaseFilter;
                                        this.jpegScratchCtx.imageSmoothingEnabled = true;
                                        this.jpegScratchCtx.drawImage(this.video, 0, 0, targetWidth, targetHeight);
                                        this.jpegScratchCtx.filter = 'none';

                                        const sourceForDamage = this.jpegScratchCanvas;

                                        this.jpegCanvas.style.mixBlendMode = 'normal';
                                        this.jpegCanvas.style.opacity = fisheyeActive ? '0' : '1';
                                        this.jpegCanvas.style.filter = 'none';
                                        this.jpegCtx.clearRect(0, 0, targetWidth, targetHeight);
                                        this.jpegCtx.imageSmoothingEnabled = true;
                                        this.jpegCtx.drawImage(sourceForDamage, 0, 0, targetWidth, targetHeight);
                                        this.applyJpegArtifacts(sourceForDamage, targetWidth, targetHeight, strength);
                                        jpegRendered = true;
                                    } else if (this.jpegCanvas) {
                                        this.jpegCanvas.style.display = 'none';
                                        this.jpegCanvas.style.opacity = '1';
                                        this.jpegCanvas.style.filter = 'none';
                                    }

                                    if (fisheyeActive) {
                                        const fisheyeSource = jpegRendered ? this.jpegCanvas : this.video;
                                        const fisheyeOk = this.renderFisheyeOverlayFrame(fisheyeSource, rect, jpegRendered);
                                        if (!fisheyeOk && this.jpegCanvas) {
                                            // If GPU fisheye failed, at least keep JPEG visible.
                                            this.jpegCanvas.style.opacity = jpegRendered ? '1' : this.jpegCanvas.style.opacity;
                                        }
                                    } else {
                                        this.hideFisheyeOverlay(false);
                                    }
                                } catch {
                                    if (this.jpegCanvas) {
                                        this.jpegCanvas.style.display = 'none';
                                        this.jpegCanvas.style.opacity = '1';
                                    }
                                    this.hideFisheyeOverlay(false);
                                }
                            },
                            postFxTick: () => {
                                const state = window.__stwfxRuntime;
                                if (!state || !state.postFxRunning) {
                                    return;
                                }

                                state.renderJpegDamageFrame();
                                if (!state.postFxRunning) {
                                    return;
                                }
                                state.postFxRafId = requestAnimationFrame(state.postFxTick);
                            },
                            startJpegDamage(strength, fisheyeStrength, fisheyeCenterX, fisheyeCenterY) {
                                const normalized = clamp01(strength);
                                const fisheyeNormalized = clamp11(fisheyeStrength);
                                this.jpegDamageEnabled = normalized > 0.0001;
                                this.jpegStrength = normalized;
                                this.updateFisheyeFilter(fisheyeNormalized, fisheyeCenterX, fisheyeCenterY);
                                this.applyJpegOverlayFisheyeFilter();
                                this.ensurePostFxLoop();
                            },
                            tick: () => {
                                const runtimeState = window.__stwfxRuntime;
                                if (!runtimeState || !runtimeState.running || !runtimeState.settings) {
                                    return;
                                }

                                const shakeStrength = clamp01(runtimeState.settings.Shake);
                                const amplitude = 1.5 + shakeStrength * 20.0;
                                const smoothing = 0.38 + shakeStrength * 0.32;
                                const targetX = (Math.random() * 2 - 1) * amplitude;
                                const targetY = (Math.random() * 2 - 1) * amplitude;
                                runtimeState.shakeX += (targetX - runtimeState.shakeX) * smoothing;
                                runtimeState.shakeY += (targetY - runtimeState.shakeY) * smoothing;
                                runtimeState.applyTransform();
                                runtimeState.rafId = requestAnimationFrame(runtimeState.tick);
                            },
                            startShake() {
                                if (this.running) {
                                    return;
                                }

                                this.running = true;
                                this.tick();
                            },
                            destroy() {
                                if (this.audioRateChangeHandler && this.video) {
                                    try {
                                        this.video.removeEventListener('ratechange', this.audioRateChangeHandler, true);
                                    } catch {
                                        // no-op
                                    }
                                }
                                this.audioRateChangeHandler = null;
                                this.resetAudioEffects();
                                this.closeAudioGraph();
                                this.stopShake();
                                this.stopFisheye();
                                this.stopJpegDamage();
                                removeNode('stwfx-vhs');
                                removeNode('stwfx-jpeg');
                                removeNode('stwfx-fisheye');
                                removeNode('stwfx-fisheye-svg');
                            }
                        };

                        window.__stwfxRuntime = runtime;
                        return runtime;
                    };

                    const runtime = getRuntime();
                    runtime.settings = settings;
                    runtime.applyAudioEffects();
                    const activeCount = flags.reduce((acc, value) => acc + (value ? 1 : 0), 0);
                    const audioFxActive =
                        Math.max(0, Math.min(3, Number(settings.AudioVolumeBoost) || 0)) > 0.001 ||
                        Math.abs(Math.max(-24, Math.min(24, Number(settings.AudioPitchSemitones) || 0))) > 0.05 ||
                        Math.max(0, Math.min(2, Number(settings.AudioReverb) || 0)) > 0.001 ||
                        Math.max(0, Math.min(2, Number(settings.AudioEcho) || 0)) > 0.001 ||
                        Math.max(0, Math.min(2, Number(settings.AudioDistortion) || 0)) > 0.001 ||
                        Math.max(0, Math.min(2, Number(settings.AudioWobble) || 0)) > 0.001 ||
                        Math.abs(Math.max(-30, Math.min(30, Number(settings.AudioEqLowDb) || 0))) > 0.01 ||
                        Math.abs(Math.max(-30, Math.min(30, Number(settings.AudioEqMidDb) || 0))) > 0.01 ||
                        Math.abs(Math.max(-30, Math.min(30, Number(settings.AudioEqHighDb) || 0))) > 0.01;

                    if (activeCount === 0 && !audioFxActive) {
                        runtime.stopShake();
                        runtime.resetAudioEffects();
                        runtime.stopFisheye();
                        runtime.stopJpegDamage();
                        video.style.setProperty('filter', 'none', 'important');
                        video.style.setProperty('transform', 'none', 'important');
                        video.style.setProperty('transform-origin', 'center center', 'important');
                        video.style.setProperty('image-rendering', 'auto', 'important');
                        video.style.setProperty('animation', 'none', 'important');
                        video.style.setProperty('will-change', 'auto', 'important');
                        removeNode('stwfx-vhs');
                        return true;
                    }

                    if (activeCount === 0) {
                        runtime.stopShake();
                        runtime.stopFisheye();
                        runtime.stopJpegDamage();
                        video.style.setProperty('filter', 'none', 'important');
                        video.style.setProperty('transform', 'none', 'important');
                        video.style.setProperty('transform-origin', 'center center', 'important');
                        video.style.setProperty('image-rendering', 'auto', 'important');
                        video.style.setProperty('animation', 'none', 'important');
                        video.style.setProperty('will-change', 'auto', 'important');
                        removeNode('stwfx-vhs');
                        return true;
                    }

                    const filters = [];
                    if (flags[0]) filters.push('grayscale(1)');
                    if (flags[1]) filters.push('sepia(1)');
                    if (flags[2]) filters.push('invert(1)');
                    if (flags[3]) {
                        const contrast = settings.Contrast >= 0
                            ? 1 + settings.Contrast * 4.0
                            : 1 + settings.Contrast * 0.75;
                        filters.push(`contrast(${Math.max(0.2, contrast).toFixed(2)})`);
                    }
                    if (flags[4]) {
                        const brightness = 1 - settings.Darkness * 0.9;
                        filters.push(`brightness(${Math.max(0.1, brightness).toFixed(2)})`);
                    }
                    if (flags[5]) {
                        const saturation = settings.Saturation >= 0
                            ? 1 + settings.Saturation * 5.0
                            : 1 + settings.Saturation * 0.95;
                        filters.push(`saturate(${Math.max(0.05, saturation).toFixed(2)})`);
                    }
                    if (flags[6]) filters.push(`hue-rotate(${Math.round(settings.HueShift * 260)}deg)`);
                    if (flags[7]) filters.push(`blur(${(0.6 + settings.Blur * 9.4).toFixed(1)}px)`);
                    const fisheyeAmount = flags[8] ? clamp11(settings.Fisheye) : 0;
                    const fisheyeCenterX = clamp01(Number.isFinite(settings.FisheyeCenterX) ? settings.FisheyeCenterX : 0.5);
                    const fisheyeCenterY = clamp01(Number.isFinite(settings.FisheyeCenterY) ? settings.FisheyeCenterY : 0.5);
                    const jpegStrength = flags[12] ? clamp01(settings.JpegDamage) : 0;
                    if (flags[13]) {
                        const toneHue = settings.ColdTone >= 0
                            ? 170 + settings.ColdTone * 170
                            : settings.ColdTone * 120;
                        const toneSat = 1 + Math.abs(settings.ColdTone) * 1.6;
                        filters.push(`hue-rotate(${Math.round(toneHue)}deg) saturate(${toneSat.toFixed(2)})`);
                    }

                    const baseFilterCss = filters.length > 0 ? filters.join(' ') : 'none';
                    runtime.setPostFxBaseFilter(baseFilterCss);

                    if (flags[10]) {
                        runtime.startShake();
                    } else {
                        runtime.stopShake();
                        runtime.applyTransform();
                    }

                    if (Math.abs(fisheyeAmount) > 0.01 || jpegStrength > 0.0001) {
                        runtime.startJpegDamage(jpegStrength, fisheyeAmount, fisheyeCenterX, fisheyeCenterY);
                    } else {
                        runtime.stopFisheye();
                        runtime.stopJpegDamage();
                    }
                    video.style.setProperty('filter', runtime.composeVideoFilter(baseFilterCss), 'important');
                    runtime.applyTransform();

                    const vhsOverlay = ensureOverlay('stwfx-vhs', (overlay) => {
                        overlay.style.position = 'fixed';
                        overlay.style.left = '0';
                        overlay.style.top = '0';
                        overlay.style.width = '100%';
                        overlay.style.height = '100%';
                        overlay.style.pointerEvents = 'none';
                        overlay.style.mixBlendMode = 'screen';
                        overlay.style.backgroundImage =
                            'repeating-linear-gradient(0deg, rgba(255,255,255,0.26) 0px, rgba(255,255,255,0.26) 1px, rgba(0,0,0,0) 2px, rgba(0,0,0,0) 4px), ' +
                            'repeating-linear-gradient(180deg, rgba(15,15,15,0.18) 0px, rgba(15,15,15,0.18) 2px, rgba(0,0,0,0) 3px, rgba(0,0,0,0) 5px)';
                        overlay.style.zIndex = '2147483647';
                        overlay.style.display = 'none';
                    });
                    vhsOverlay.style.display = flags[9] ? 'block' : 'none';
                    vhsOverlay.style.opacity = (0.30 + clamp01(settings.Vhs) * 0.70).toFixed(2);
                    return true;
                })();
                """;

        }

        private async void ResetEffectsButton_Click(object sender, RoutedEventArgs e)
        {
            StopAllSoundEffects();
            _suppressEffectUiEvents = true;
            try
            {
                foreach (var effect in new[]
                         {
                             Fx1, Fx2, Fx3, Fx4, Fx5,
                             Fx6, Fx7, Fx8, Fx9, Fx10,
                             Fx11, Fx12, Fx13, Fx14, Fx15
                         })
                {
                    effect.IsChecked = false;
                }

                ContrastStrengthSlider.Value = 0;
                DarknessStrengthSlider.Value = 0;
                SaturationStrengthSlider.Value = 0;
                HueShiftStrengthSlider.Value = 0;
                BlurStrengthSlider.Value = 0;
                FisheyeStrengthSlider.Value = 0;
                _fisheyeCenterX = 0.5;
                _fisheyeCenterY = 0.5;
                UpdateFisheyeCenterPadVisual();
                VhsStrengthSlider.Value = 0;
                ShakeStrengthSlider.Value = 0;
                JpegDamageStrengthSlider.Value = 0.4;
                ColdToneStrengthSlider.Value = 0;
                ResetAudioControls();
                UpdateStrengthSlidersEnabledState();
                UpdateEffectDetailsVisibility(animate: false);

            }
            finally { _suppressEffectUiEvents = false; }
            _effectsApplyTimer.Stop();
            await ApplyEffectsSafelyAsync(force: true);
        }

        private void ResetAudioFxButton_Click(object sender, RoutedEventArgs e)
        {
            _suppressEffectUiEvents = true;
            try
            {
                ResetAudioControls();
            }
            finally { _suppressEffectUiEvents = false; }
            RequestApplyEffects(immediate: true, force: true);
        }

        private void ResetAudioControls()
        {
            foreach (var slider in new[] { AudioVolumeBoostSlider, AudioPitchSemitonesSlider,
                         AudioReverbStrengthSlider, AudioEchoStrengthSlider, AudioDistortionStrengthSlider,
                         AudioWobbleStrengthSlider, AudioEqLowDbSlider, AudioEqMidDbSlider, AudioEqHighDbSlider })
                slider.Value = 0;
        }

        private void UpdateStrengthSlidersEnabledState()
        {
            ContrastStrengthSlider.IsEnabled = Fx4.IsChecked == true;
            DarknessStrengthSlider.IsEnabled = Fx5.IsChecked == true;
            SaturationStrengthSlider.IsEnabled = Fx6.IsChecked == true;
            HueShiftStrengthSlider.IsEnabled = Fx7.IsChecked == true;
            BlurStrengthSlider.IsEnabled = Fx8.IsChecked == true;
            var fisheyeEnabled = Fx9.IsChecked == true;
            FisheyeStrengthSlider.IsEnabled = fisheyeEnabled;
            if (FisheyeCenterPad is not null)
            {
                FisheyeCenterPad.IsEnabled = fisheyeEnabled;
            }
            if (FisheyeCenterPadContainer is not null)
            {
                FisheyeCenterPadContainer.Opacity = fisheyeEnabled ? 1 : 0.55;
            }
            VhsStrengthSlider.IsEnabled = Fx10.IsChecked == true;
            ShakeStrengthSlider.IsEnabled = Fx11.IsChecked == true;
            JpegDamageStrengthSlider.IsEnabled = Fx13.IsChecked == true;
            ColdToneStrengthSlider.IsEnabled = Fx14.IsChecked == true;
        }

        private void UpdateEffectDetailsVisibility(bool animate)
        {
            foreach (var (toggle, details) in _effectDetails)
            {
                AnimateDetailsPanel(details, toggle.IsChecked == true, animate);
            }
        }

        private static void AnimateDetailsPanel(FrameworkElement details, bool expand, bool animate)
        {
            var expandedHeight = 44d;
            if (details.Tag is double taggedHeight && taggedHeight > 0)
            {
                expandedHeight = taggedHeight;
            }
            else if (details.Tag is string taggedHeightText &&
                     double.TryParse(taggedHeightText, out var parsedTaggedHeight) &&
                     parsedTaggedHeight > 0)
            {
                expandedHeight = parsedTaggedHeight;
            }
            details.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
            details.BeginAnimation(UIElement.OpacityProperty, null);

            if (!animate)
            {
                details.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
                details.MaxHeight = expand ? expandedHeight : 0;
                details.Opacity = expand ? 1 : 0;
                return;
            }

            var duration = TimeSpan.FromMilliseconds(180);
            var easing = new QuadraticEase { EasingMode = EasingMode.EaseOut };

            if (expand)
            {
                details.Visibility = Visibility.Visible;
                details.BeginAnimation(
                    FrameworkElement.MaxHeightProperty,
                    new DoubleAnimation(0, expandedHeight, duration) { EasingFunction = easing });
                details.BeginAnimation(
                    UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
                return;
            }

            var collapseAnimation = new DoubleAnimation(details.ActualHeight, 0, duration) { EasingFunction = easing };
            collapseAnimation.Completed += (_, _) =>
            {
                details.Visibility = Visibility.Collapsed;
            };
            details.BeginAnimation(FrameworkElement.MaxHeightProperty, collapseAnimation);
            details.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(details.Opacity, 0, duration) { EasingFunction = easing });
        }

        private async void ToggleEffectsPanelButton_Click(object sender, RoutedEventArgs e)
        {
            await ToggleEffectsPanelStateAsync();
        }

        private async Task ToggleEffectsPanelStateAsync()
        {
            if (_isTogglingEffectsPanel || _isPlayerClosing)
            {
                return;
            }

            _isTogglingEffectsPanel = true;
            try
            {
                if (_isPlayerElementFullScreen)
                {
                    await ExitEmbeddedPlayerFullscreenAsync();
                    if (_isPlayerClosing)
                    {
                        return;
                    }
                }

#if TRACKER_ENGINE
                DesktopEngine.Signal("effects");
#else
                ToggleEffectsPanelStateCore();
#endif
            }
            finally
            {
                _isTogglingEffectsPanel = false;
            }
        }

        private void ToggleEffectsPanelStateCore()
        {
            _effectsPanelExpanded = !_effectsPanelExpanded;
            ApplyEffectsPanelLayout();
            RequestApplyEffects(immediate: true);
            TriggerEffectsReapplyBurst();
        }

        private void ApplyEffectsPanelLayout()
        {
            if (_effectsPanelExpanded)
            {
                EffectsPanel.BeginAnimation(UIElement.OpacityProperty, null);
                EffectsPanel.IsHitTestVisible = true;
                EffectsPanel.Visibility = Visibility.Visible;
                EffectsColumn.Width = new GridLength(EffectsPanelWidth);
                EffectsSplitterColumn.Width = new GridLength(10);
                ToggleEffectsPanelButton.Content = PT("Скрыть эффекты", "Hide effects");
                if (_appSettings.AnimationsEnabled)
                {
                    EffectsPanel.Opacity = 0;
                    EffectsPanel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
                    {
                        From = 0,
                        To = 1,
                        Duration = TimeSpan.FromMilliseconds(240),
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                }
                else
                {
                    EffectsPanel.Opacity = 1;
                }
                return;
            }

            // Collapse column and kill hit-testing IMMEDIATELY so the invisible-but-present
            // panel doesn't absorb clicks during the fade animation (Opacity=0 ≠ Collapsed).
            EffectsPanel.IsHitTestVisible = false;
            EffectsSplitterColumn.Width = new GridLength(0);
            EffectsColumn.Width = new GridLength(0);

            if (_appSettings.AnimationsEnabled)
            {
                var fade = new DoubleAnimation
                {
                    From = 1,
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(220),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
                };
                fade.Completed += (_, _) =>
                {
                    if (!_effectsPanelExpanded)
                    {
                        EffectsPanel.Visibility = Visibility.Collapsed;
                    }
                };
                EffectsPanel.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            else
            {
                EffectsPanel.Visibility = Visibility.Collapsed;
            }

            ToggleEffectsPanelButton.Content = PT("Показать эффекты", "Show effects");
        }

    }
}
