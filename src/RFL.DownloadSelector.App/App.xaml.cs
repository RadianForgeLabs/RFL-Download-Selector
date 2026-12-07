// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.App;

public partial class App : Application
{
    public ISettingsService SettingsService { get; } = new SettingsService();
    public IActivityLogService ActivityLogService { get; } = new ActivityLogService();
    public IApplicationDetector ApplicationDetector { get; }
    public ChromeIntegrationService ChromeIntegrationService { get; } = new();
    public IDownloadRouter DownloadRouter { get; }

    public App()
    {
        ApplicationDetector = new ApplicationDetector(settingsService: SettingsService);
        DownloadRouter = new DownloadRouter(ApplicationDetector, SettingsService, ActivityLogService);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var prefs = SettingsService.Load();
        ApplyTheme(prefs.Theme);

        // Handle dedicated interactive yt-dlp launch mode from Chrome extension / Native Host:
        // RFL.DownloadSelector.exe --ytdlp-download "<url>" --format "<fmt>" --output-dir "<dir>"
        string? ytdlpUrl = GetArgValue(e.Args, "--ytdlp-download");
        if (!string.IsNullOrWhiteSpace(ytdlpUrl))
        {
            string format = GetArgValue(e.Args, "--format") ?? prefs.DefaultYtDlpFormat;
            string? outputDir = GetArgValue(e.Args, "--output-dir");

            var progressWin = new YtDlpProgressWindow(
                ytdlpUrl,
                format,
                outputDir ?? prefs.DefaultDownloadDirectory,
                ApplicationDetector,
                SettingsService,
                ActivityLogService);

            MainWindow = progressWin;
            ApplyWindowTitleBarTheme(progressWin, prefs.Theme);
            progressWin.Show();
            return;
        }

        string? initialSection = GetArgValue(e.Args, "--section");
        bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        bool noSplash = e.Args.Any(a => string.Equals(a, "--no-splash", StringComparison.OrdinalIgnoreCase));

        if (!startMinimized && !noSplash)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var splashWin = new SplashScreenWindow();
            splashWin.Show();

            var mainWin = new MainWindow(this, initialSection);
            ApplyWindowTitleBarTheme(mainWin, prefs.Theme);

            await splashWin.WaitForIntroAsync();

            MainWindow = mainWin;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWin.Show();

            await splashWin.FadeOutAndCloseAsync();
        }
        else
        {
            var mainWin = new MainWindow(this, initialSection);
            MainWindow = mainWin;
            ApplyWindowTitleBarTheme(mainWin, prefs.Theme);
            if (startMinimized)
            {
                mainWin.WindowState = WindowState.Minimized;
            }
            mainWin.Show();
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyWindowTitleBarTheme(Window window, ThemePreference preference)
    {
        bool useDark = preference switch
        {
            ThemePreference.Light => false,
            ThemePreference.System => !IsWindowsLightTheme(),
            _ => true
        };

        void Apply()
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                int darkMode = useDark ? 1 : 0;
                // DWMWA_USE_IMMERSIVE_DARK_MODE = 20 (Windows 11 / 10 20H1+)
                if (DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, 19, ref darkMode, sizeof(int));
                }
            }
            catch { }
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            Apply();
        }
        else
        {
            window.SourceInitialized += (_, _) => Apply();
        }
    }

    public void ApplyTheme(ThemePreference preference)
    {
        ThemePreference effective = preference;
        if (effective == ThemePreference.System)
        {
            effective = IsWindowsLightTheme() ? ThemePreference.Light : ThemePreference.Dark;
        }

        string uriStr = effective == ThemePreference.Light
            ? "Themes/LightTheme.xaml"
            : "Themes/DarkTheme.xaml";

        var merged = Resources.MergedDictionaries;
        if (merged.Count > 0)
        {
            merged[0] = new ResourceDictionary { Source = new Uri(uriStr, UriKind.Relative) };
        }
        else
        {
            merged.Add(new ResourceDictionary { Source = new Uri(uriStr, UriKind.Relative) });
        }

        foreach (Window win in Windows)
        {
            ApplyWindowTitleBarTheme(win, effective);
        }
    }

    private static bool IsWindowsLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 1;
        }
        catch
        {
            return false;
        }
    }

    private static string? GetArgValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }
}
