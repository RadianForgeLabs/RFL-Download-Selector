// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RFL.DownloadSelector.App;

public partial class SplashScreenWindow : Window
{
    private const double WipeDurationMs = 3200.0;
    private const double HoldAfterWipeMs = 450.0;
    private const double ProgressBarWidth = 320.0;

    private readonly TaskCompletionSource<bool> _introCompletedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Stopwatch _stopwatch = new();
    private bool _isPlayingCustomVideo;
    private bool _renderHooked;
    private bool _wipeFinished;

    public SplashScreenWindow()
    {
        InitializeComponent();
        Loaded += SplashScreenWindow_Loaded;
        Closed += (_, _) => UnhookRendering();
    }

    public Task WaitForIntroAsync() => _introCompletedTcs.Task;

    private void SplashScreenWindow_Loaded(object sender, RoutedEventArgs e)
    {
        RootContainer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

        string? customVideoPath = FindCustomSplashVideoPath();
        if (!string.IsNullOrEmpty(customVideoPath))
        {
            _isPlayingCustomVideo = true;
            AnimatedStageGrid.Visibility = Visibility.Collapsed;
            CustomSplashVideo.Visibility = Visibility.Visible;
            CustomSplashVideo.Source = new Uri(customVideoPath, UriKind.Absolute);
            CustomSplashVideo.Play();
            return;
        }

        StartGradientWipeAnimation();
    }

    private void StartGradientWipeAnimation()
    {
        if (_renderHooked) return;
        _wipeFinished = false;
        _stopwatch.Restart();
        _renderHooked = true;
        CompositionTarget.Rendering += OnCompositionTargetRendering;
    }

    private void UnhookRendering()
    {
        if (!_renderHooked) return;
        _renderHooked = false;
        CompositionTarget.Rendering -= OnCompositionTargetRendering;
    }

    private async void OnCompositionTargetRendering(object? sender, EventArgs e)
    {
        if (_wipeFinished) return;

        double p = Math.Min(_stopwatch.Elapsed.TotalMilliseconds / WipeDurationMs, 1.0);
        // Exact cubic ease-in-out curve matching: e = p < .5 ? 4*p^3 : 1 - (-2*p + 2)^3 / 2
        double eased = p < 0.5
            ? 4.0 * p * p * p
            : 1.0 - Math.Pow(-2.0 * p + 2.0, 3.0) / 2.0;

        ProgressFill.Width = ProgressBarWidth * eased;

        double w = Math.Clamp((p - 0.18) / 0.68, 0.0, 1.0);
        double pos = -0.18 + w * 1.36;
        double edge0 = pos - 0.07;
        double edge1 = pos + 0.07;

        LabsMaskStop0.Offset = edge0;
        LabsMaskStop1.Offset = edge1;
        StudiosMaskStop0.Offset = edge0;
        StudiosMaskStop1.Offset = edge1;

        ProgressBlueOverlay.Opacity = w;
        PresentsPanel.Opacity = Math.Clamp((w - 0.35) / 0.65, 0.0, 1.0);

        if (p >= 1.0)
        {
            _wipeFinished = true;
            UnhookRendering();
            await Task.Delay((int)HoldAfterWipeMs);
            _introCompletedTcs.TrySetResult(true);
        }
    }

    public async Task FadeOutAndCloseAsync()
    {
        UnhookRendering();
        try
        {
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var tcs = new TaskCompletionSource<bool>();
            fade.Completed += (_, _) => tcs.TrySetResult(true);
            RootContainer.BeginAnimation(OpacityProperty, fade);
            await Task.WhenAny(tcs.Task, Task.Delay(540));
        }
        catch { }

        if (_isPlayingCustomVideo)
        {
            try { CustomSplashVideo.Stop(); } catch { }
        }

        Close();
    }

    private void CustomSplashVideo_MediaEnded(object sender, RoutedEventArgs e)
    {
        _introCompletedTcs.TrySetResult(true);
    }

    private void CustomSplashVideo_MediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        _isPlayingCustomVideo = false;
        CustomSplashVideo.Visibility = Visibility.Collapsed;
        AnimatedStageGrid.Visibility = Visibility.Visible;
        StartGradientWipeAnimation();
    }

    private static string? FindCustomSplashVideoPath()
    {
        string userDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RADIANFORGELABS",
            "RFLDownloadSelector");

        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "Assets", "splash.mp4"),
            Path.Combine(AppContext.BaseDirectory, "splash.mp4"),
            Path.Combine(userDataDir, "splash.mp4")
        ];

        return candidates.FirstOrDefault(File.Exists);
    }
}
