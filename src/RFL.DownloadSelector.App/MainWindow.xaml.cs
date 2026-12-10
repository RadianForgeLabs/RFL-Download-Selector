// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using RFL.DownloadSelector.Core.Integrations;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.App;

public partial class MainWindow : Window
{
    private readonly App _app;
    private Dictionary<string, ManagerInfo> _currentApps = new(StringComparer.OrdinalIgnoreCase);
    private ChromeIntegrationSnapshot _currentChromeSnapshot = new();
    private UserPreferences _prefs = new();

    public MainWindow(App app, string? initialSection = null)
    {
        _app = app;
        InitializeComponent();

        AboutVersionText.Text = $"Version {ProductMetadata.Version} (Build {ProductMetadata.BuildNumber}) · {RuntimeInformation.FrameworkDescription} · {ProductMetadata.LicenseIdentifier}";
        AboutRuntimeText.Text = $"{RuntimeInformation.FrameworkDescription} · {RuntimeInformation.OSArchitecture} · {Environment.OSVersion}";
        AboutConfigPathText.Text = _app.SettingsService.SettingsFilePath;
        AboutLogsPathText.Text = _app.ActivityLogService.LogsDirectory;
        NavFooterVersionText.Text = $"v{ProductMetadata.Version} · {ProductMetadata.LicenseIdentifier}";
        SettingsPathInfoText.Text = $"Settings file: {_app.SettingsService.SettingsFilePath}";

        Loaded += async (_, _) =>
        {
            await RefreshAllStateAsync();
            if (!string.IsNullOrWhiteSpace(initialSection))
            {
                NavigateToSection(initialSection);
            }
        };
    }

    private void NavigateToSection(string section)
    {
        switch (section.Trim().ToLowerInvariant())
        {
            case "applications": NavApplications.IsChecked = true; break;
            case "browserintegration":
            case "browser": NavBrowser.IsChecked = true; break;
            case "preferences": NavPreferences.IsChecked = true; break;
            case "activity": NavActivity.IsChecked = true; break;
            case "settings": NavSettings.IsChecked = true; break;
            case "about": NavAbout.IsChecked = true; break;
            default: NavDashboard.IsChecked = true; break;
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageDashboard == null) return;

        PageDashboard.Visibility = NavDashboard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageApplications.Visibility = NavApplications.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageBrowser.Visibility = NavBrowser.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PagePreferences.Visibility = NavPreferences.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageActivity.Visibility = NavActivity.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = NavAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RefreshAllStateAsync()
    {
        SetStatus("Scanning applications, Chrome & Edge integration, and recent activity...");
        _prefs = _app.SettingsService.Load();

        var (apps, chromeSnapshot) = await Task.Run(() =>
        {
            var detected = _app.ApplicationDetector.DetectAll(_prefs);
            string? expectedHost = ResolveNativeHostExecutablePath();
            var snap = _app.ChromeIntegrationService.GetIntegrationSnapshot(_prefs, expectedHost);
            return (detected, snap);
        });

        _currentApps = apps;
        _currentChromeSnapshot = chromeSnapshot;

        BindDashboard();
        BindApplicationsPage();
        BindBrowserIntegrationPage();
        BindPreferencesPage();
        BindActivityPage();
        BindSettingsPage();

        SetStatus("Ready.");
    }

    private void BindDashboard()
    {
        var snap = _currentChromeSnapshot;
        int readyCount = _currentApps.Values.Count(a => a.Installed && a.PassesValidation);
        bool hostHealthy = snap.NativeHost.IsHealthy;
        bool installedBrowsersRegistered =
            (!snap.Chrome.Installed || snap.NativeHost.ChromeRegistered) &&
            (!snap.Edge.Installed || snap.NativeHost.EdgeRegistered);

        DashOverallStatus.Text = readyCount > 0 && hostHealthy && installedBrowsersRegistered
            ? "Ready"
            : readyCount > 0
                ? "Partially Configured"
                : "Setup Needed";
        DashOverallDetail.Text = $"{readyCount}/4 external tools ready · Native Host: {(hostHealthy && installedBrowsersRegistered ? "Chrome & Edge Healthy" : hostHealthy ? "Repair Browser Key" : "Action required")}";

        DashDefaultPolicy.Text = _prefs.AskEveryTime
            ? "Ask Every Time"
            : _prefs.PreferredDownloader == PreferredDownloader.Chrome
                ? "Browser In-Build (Chrome / Edge)"
                : _prefs.PreferredDownloader.ToString();

        DashChromeStatus.Text = (snap.Chrome.Installed, snap.Edge.Installed) switch
        {
            (true, true) => "Chrome & Edge Ready",
            (true, false) => $"Chrome {snap.Chrome.Version ?? "Installed"}",
            (false, true) => $"Edge {snap.Edge.Version ?? "Installed"}",
            _ => "No Supported Browser"
        };

        var detailParts = new List<string>();
        detailParts.Add($"Chrome: {(snap.Chrome.Installed ? $"v{snap.Chrome.Version ?? "OK"}" : "Not found")}");
        detailParts.Add($"Edge: {(snap.Edge.Installed ? $"v{snap.Edge.Version ?? "OK"}" : "Not found")}");
        DashChromeDetail.Text = $"{string.Join(" · ", detailParts)}\n{snap.RflExtension.StatusSummary}";

        NavFooterHostText.Text = hostHealthy && installedBrowsersRegistered
            ? "Native Host: Chrome & Edge Ready"
            : hostHealthy
                ? "Native Host: Partial (Repair Key)"
                : "Native Host: Needs Repair";

        // Conflict Banner
        var activeConflicts = snap.Conflicts.Where(c => c.IsActiveConflict).ToList();
        if (activeConflicts.Count > 0)
        {
            DashConflictBanner.Visibility = Visibility.Visible;
            DashConflictText.Text = $"Active conflicting extension(s): {string.Join(", ", activeConflicts.Select(c => c.Name))}. Disable them in chrome://extensions or edge://extensions so RFL routes reliably.";
        }
        else
        {
            DashConflictBanner.Visibility = Visibility.Collapsed;
        }

        // Supported Browsers (Tested) Tiles
        DashBrowsersGrid.Children.Clear();
        DashBrowsersGrid.Children.Add(BuildSupportedBrowserTile(
            "Google Chrome",
            snap.Chrome,
            snap.NativeHost.ChromeRegistered,
            snap.RflExtension.ChromeStatusSummary));
        DashBrowsersGrid.Children.Add(BuildSupportedBrowserTile(
            "Microsoft Edge",
            snap.Edge,
            snap.NativeHost.EdgeRegistered,
            snap.RflExtension.EdgeStatusSummary));

        // 4 Quick App Tiles
        DashAppsGrid.Children.Clear();
        foreach (string key in new[] { AppKeys.Fdm, AppKeys.Idm, AppKeys.YtDlp, AppKeys.Ffmpeg })
        {
            if (!_currentApps.TryGetValue(key, out var appInfo)) continue;
            var card = new Border
            {
                Background = (Brush)FindResource("CardSubtleBrush"),
                BorderBrush = (Brush)FindResource("BorderSubtleBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12),
                Margin = new Thickness(4)
            };

            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = appInfo.DisplayName, FontWeight = FontWeights.SemiBold, FontSize = 12.5 });
            sp.Children.Add(CreateStatusPill(appInfo.DetectionStatus, margin: new Thickness(0, 6, 0, 4)));
            sp.Children.Add(new TextBlock
            {
                Text = appInfo.Installed ? $"v{appInfo.Version ?? "detected"}" : "Not installed",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextMutedBrush")
            });
            card.Child = sp;
            DashAppsGrid.Children.Add(card);
        }

        // Recent Activity
        var recent = _app.ActivityLogService.GetRecentEntries(8);
        DashRecentActivityList.ItemsSource = recent;
        DashNoActivityText.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BindApplicationsPage()
    {
        ApplicationCardsHost.Children.Clear();
        foreach (string key in new[] { AppKeys.Fdm, AppKeys.Idm, AppKeys.YtDlp, AppKeys.Ffmpeg })
        {
            if (!_currentApps.TryGetValue(key, out var info)) continue;
            ApplicationCardsHost.Children.Add(BuildApplicationCard(info));
        }
    }

    private Border BuildApplicationCard(ManagerInfo info)
    {
        var border = new Border
        {
            Style = (Style)FindResource("CardBorderStyle"),
            Margin = new Thickness(0, 0, 0, 12)
        };

        var root = new StackPanel();

        // Top Header Row
        var topGrid = new Grid();
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock { Text = info.DisplayName, FontSize = 16, FontWeight = FontWeights.SemiBold });
        titleStack.Children.Add(new TextBlock
        {
            Text = info.StatusMessage ?? string.Empty,
            FontSize = 12.5,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });

        topGrid.Children.Add(titleStack);
        var pill = CreateStatusPill(info.DetectionStatus);
        Grid.SetColumn(pill, 1);
        topGrid.Children.Add(pill);
        root.Children.Add(topGrid);

        // Details Grid
        var metaGrid = new Grid { Margin = new Thickness(0, 10, 0, 10) };
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 4; r++) metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        AddMetaRow(metaGrid, 0, "Version:", info.Version ?? "—");
        AddMetaRow(metaGrid, 1, "Executable Path:", string.IsNullOrWhiteSpace(info.ExecutablePath) ? "Not configured" : info.ExecutablePath, monospace: true);
        AddMetaRow(metaGrid, 2, "Detection Method:", $"{info.DetectionMethod}{(info.IsManualOverride ? " (Manual Override)" : "")}");
        AddMetaRow(metaGrid, 3, "Integration Mode:", info.Mechanism ?? "—");
        root.Children.Add(metaGrid);

        if (!string.IsNullOrWhiteSpace(info.Guidance))
        {
            root.Children.Add(new TextBlock
            {
                Text = info.Guidance,
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
        }

        // Action Buttons
        var actions = new WrapPanel();

        var btnBrowse = new Button { Style = (Style)FindResource("PrimaryButtonStyle"), Content = "Browse...", Margin = new Thickness(0, 0, 8, 4) };
        btnBrowse.Click += async (_, _) => await BrowseExecutableForAppAsync(info.AppKey, info.DisplayName);
        actions.Children.Add(btnBrowse);

        var btnTest = new Button { Style = (Style)FindResource("SecondaryButtonStyle"), Content = "Test Integration", Margin = new Thickness(0, 0, 8, 4) };
        btnTest.Click += async (_, _) => await TestApplicationIntegrationAsync(info);
        actions.Children.Add(btnTest);

        var btnRescan = new Button { Style = (Style)FindResource("SecondaryButtonStyle"), Content = "Rescan", Margin = new Thickness(0, 0, 8, 4) };
        btnRescan.Click += async (_, _) => await RefreshAllStateAsync();
        actions.Children.Add(btnRescan);

        var btnClear = new Button
        {
            Style = (Style)FindResource("SecondaryButtonStyle"),
            Content = "Clear Manual Path",
            Margin = new Thickness(0, 0, 8, 4),
            IsEnabled = info.IsManualOverride
        };
        btnClear.Click += async (_, _) =>
        {
            var prefs = _app.SettingsService.Load();
            prefs.ManualPaths.Remove(info.AppKey);
            _app.SettingsService.Save(prefs);
            await RefreshAllStateAsync();
            SetStatus($"Cleared manual path override for {info.DisplayName}; reverted to automatic detection.");
        };
        actions.Children.Add(btnClear);

        if (!string.IsNullOrWhiteSpace(info.OfficialUrl))
        {
            var btnOfficial = new Button { Style = (Style)FindResource("SecondaryButtonStyle"), Content = "Official Website ↗", Margin = new Thickness(0, 0, 8, 4) };
            btnOfficial.Click += (_, _) => OpenUrlInDefaultBrowser(info.OfficialUrl);
            actions.Children.Add(btnOfficial);
        }

        root.Children.Add(actions);
        border.Child = root;
        return border;
    }

    private void BindBrowserIntegrationPage()
    {
        var snap = _currentChromeSnapshot;
        BrowserChromeInfoText.Text = FormatBrowserInfo(snap.Chrome, "Google Chrome executable was not found in standard Windows locations.");
        BrowserEdgeInfoText.Text = FormatBrowserInfo(snap.Edge, "Microsoft Edge executable was not found in standard Windows locations.");

        string chromeReg = snap.NativeHost.ChromeRegistered ? "Chrome Key ✓" : "Chrome Key ✗";
        string edgeReg = snap.NativeHost.EdgeRegistered ? "Edge Key ✓" : "Edge Key ✗";

        BrowserNativeStatusText.Text = snap.NativeHost.IsHealthy
            ? (snap.NativeHost.ChromeRegistered && snap.NativeHost.EdgeRegistered
                ? $"Healthy & Registered ({chromeReg} · {edgeReg}) — {snap.NativeHost.RegisteredManifestPath}"
                : $"Partially Registered ({chromeReg} · {edgeReg}) — Click 'Register / Repair Native Host' to register both browsers.")
            : snap.NativeHost.HasWildcardOrigin
                ? "Security Warning: Wildcard origin detected in manifest. Click 'Register / Repair Native Host'."
                : !snap.NativeHost.RegistryKeyExists
                    ? "Not Registered in Windows Registry (Chrome & Edge)."
                    : !snap.NativeHost.MatchesActiveChannelOrigin
                        ? $"Origin mismatch for {_prefs.ActiveExtensionChannel} channel ({chromeReg} · {edgeReg}). Click 'Register / Repair Native Host'."
                        : $"Native host manifest or executable missing ({chromeReg} · {edgeReg}). Click 'Register / Repair Native Host'.";

        BrowserRflExtText.Text = snap.RflExtension.ChromeStatusSummary;
        BrowserRflEdgeExtText.Text = snap.RflExtension.EdgeStatusSummary;
        BrowserAllowedOriginsText.Text = snap.NativeHost.AllowedOrigins.Count > 0
            ? string.Join(", ", snap.NativeHost.AllowedOrigins)
            : "(none registered)";

        RadioChannelDev.IsChecked = _prefs.ActiveExtensionChannel == ExtensionChannel.Development;
        RadioChannelProd.IsChecked = _prefs.ActiveExtensionChannel == ExtensionChannel.Production;
        TxtDevExtensionId.Text = _prefs.DevelopmentExtensionId;
        TxtProdExtensionId.Text = _prefs.ProductionExtensionId;

        BindConflictCards();
    }

    private Border BuildSupportedBrowserTile(string browserTitle, ChromeInstallationInfo browserInfo, bool nativeRegistered, string extSummary)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("CardSubtleBrush"),
            BorderBrush = (Brush)FindResource("BorderSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Margin = new Thickness(4)
        };

        var sp = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        top.Children.Add(new TextBlock
        {
            Text = browserTitle,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        });

        var testedPill = new Border
        {
            Background = (Brush)FindResource(browserInfo.Installed && nativeRegistered ? "SuccessBgBrush" : "AccentBlueSubtleBrush"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 2, 8, 2),
            VerticalAlignment = VerticalAlignment.Center
        };
        testedPill.Child = new TextBlock
        {
            Text = browserInfo.Installed ? "Supported · Tested" : "Supported · Not Found",
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource(browserInfo.Installed && nativeRegistered ? "SuccessFgBrush" : "AccentBlueBrush")
        };
        Grid.SetColumn(testedPill, 1);
        top.Children.Add(testedPill);
        sp.Children.Add(top);

        string versionLine = browserInfo.Installed
            ? $"Installed v{browserInfo.Version ?? "detected"} · Native Host: {(nativeRegistered ? "Registered" : "Needs Repair")}"
            : "Browser not currently installed on this system";
        sp.Children.Add(new TextBlock
        {
            Text = versionLine,
            FontSize = 11.5,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Margin = new Thickness(0, 6, 0, 2),
            TextWrapping = TextWrapping.Wrap
        });
        sp.Children.Add(new TextBlock
        {
            Text = $"Extension: {extSummary}",
            FontSize = 11.5,
            Foreground = (Brush)FindResource("TextMutedBrush"),
            TextWrapping = TextWrapping.Wrap
        });

        card.Child = sp;
        return card;
    }

    private static string FormatBrowserInfo(ChromeInstallationInfo info, string notFoundText)
        => info.Installed
            ? $"Installed v{info.Version ?? "detected"} · {info.ExecutablePath} (Profiles: {(info.DiscoveredProfiles.Count > 0 ? string.Join(", ", info.DiscoveredProfiles) : "Default")})"
            : notFoundText;

    private void BindConflictCards()
    {
        ConflictCardsHost.Children.Clear();
        foreach (var conflict in _currentChromeSnapshot.Conflicts)
        {
            var border = new Border
            {
                Background = (Brush)FindResource("CardSubtleBrush"),
                BorderBrush = (Brush)FindResource(conflict.IsActiveConflict ? "WarningFgBrush" : "BorderSubtleBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var sp = new StackPanel();
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            header.Children.Add(new TextBlock
            {
                Text = $"{conflict.Name} ({conflict.ExtensionId})",
                FontWeight = FontWeights.SemiBold,
                FontSize = 13
            });

            string statusLabel = !conflict.Detected
                ? "Not Detected"
                : conflict.EnabledInProfiles.Count > 0
                    ? $"ACTIVE CONFLICT ({string.Join(", ", conflict.EnabledInProfiles)})"
                    : conflict.IsActiveConflict
                        ? "Needs User Confirmation"
                        : "Disabled / Confirmed";

            var badge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 3, 8, 3),
                Background = (Brush)FindResource(conflict.IsActiveConflict ? "WarningBgBrush" : "SuccessBgBrush")
            };
            badge.Child = new TextBlock
            {
                Text = statusLabel,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource(conflict.IsActiveConflict ? "WarningFgBrush" : "SuccessFgBrush")
            };
            Grid.SetColumn(badge, 1);
            header.Children.Add(badge);
            sp.Children.Add(header);

            sp.Children.Add(new TextBlock
            {
                Text = $"Detection: {conflict.DetectionMethod}{(conflict.DetectedVersion != null ? $" · v{conflict.DetectedVersion}" : "")}",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(0, 4, 0, 4)
            });

            if (conflict.Detected)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = conflict.Guidance,
                    FontSize = 12,
                    Foreground = (Brush)FindResource("TextSecondaryBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 8)
                });

                var btnRow = new WrapPanel();
                var openChromeBtn = new Button { Style = (Style)FindResource("SecondaryButtonStyle"), Content = "Open chrome://extensions", Margin = new Thickness(0, 0, 8, 4) };
                openChromeBtn.Click += OpenChromeExtensions_Click;
                btnRow.Children.Add(openChromeBtn);

                var openEdgeBtn = new Button { Style = (Style)FindResource("SecondaryButtonStyle"), Content = "Open edge://extensions", Margin = new Thickness(0, 0, 8, 4) };
                openEdgeBtn.Click += OpenEdgeExtensions_Click;
                btnRow.Children.Add(openEdgeBtn);

                if (conflict.IsActiveConflict)
                {
                    var confirmBtn = new Button { Style = (Style)FindResource("PrimaryButtonStyle"), Content = "Confirm I Disabled It", Margin = new Thickness(0, 0, 8, 4) };
                    confirmBtn.Click += async (_, _) => await ConfirmConflictDisabledAsync(conflict);
                    btnRow.Children.Add(confirmBtn);
                }

                sp.Children.Add(btnRow);
            }

            border.Child = sp;
            ConflictCardsHost.Children.Add(border);
        }
    }

    private void BindPreferencesPage()
    {
        SelectComboByTag(CmbPreferredDownloader, _prefs.PreferredDownloader.ToString());
        ChkAskEveryTime.IsChecked = _prefs.AskEveryTime;
        ChkAllowChromeFallback.IsChecked = _prefs.AllowChromeFallbackForNormal;
        SelectComboByTag(CmbVideoMode, _prefs.VideoRoutingMode.ToString());
        SelectComboByTag(CmbYtDlpFormat, _prefs.DefaultYtDlpFormat);
        ChkPreferFfmpeg.IsChecked = _prefs.PreferFfmpegMuxing;
        TxtYtDlpCookiesPath.Text = _prefs.YtDlpCookiesFilePath ?? string.Empty;
        TxtDefaultDownloadDir.Text = _prefs.DefaultDownloadDirectory;
        ChkSanitizeFilenames.IsChecked = _prefs.SanitizeFilenames;

        if (_currentApps.TryGetValue(AppKeys.Fdm, out var fdm) && fdm.Installed && fdm.PassesValidation)
        {
            PrefTorrentFdmStatusText.Text = $"✓ Free Download Manager Ready (v{fdm.Version ?? "detected"}) — Torrent & magnet routing is active.";
            PrefTorrentFdmStatusText.Foreground = (Brush)FindResource("SuccessFgBrush");
        }
        else
        {
            PrefTorrentFdmStatusText.Text = "⚠️ Free Download Manager is not currently detected. Torrent and magnet requests will prompt you to install or locate FDM.";
            PrefTorrentFdmStatusText.Foreground = (Brush)FindResource("WarningFgBrush");
        }
    }

    private void BindActivityPage()
    {
        var entries = _app.ActivityLogService.GetRecentEntries(100);
        ActivityDataGrid.ItemsSource = entries;
        ActivityEmptyText.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ActivityDataGrid.Visibility = entries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BindSettingsPage()
    {
        SelectComboByTag(CmbTheme, _prefs.Theme.ToString());
        ChkStartWithWindows.IsChecked = _prefs.StartWithWindows;
        ChkAutoScanStartup.IsChecked = _prefs.RescanApplicationsOnStartup;
        ChkScanPathTools.IsChecked = _prefs.ScanPathForTools;
        ChkVerboseLogs.IsChecked = _prefs.VerboseDiagnostics;
        TxtLogRetentionDays.Text = _prefs.LogRetentionDays.ToString();
    }

    // Event Handlers

    private async void RefreshAll_Click(object sender, RoutedEventArgs e) => await RefreshAllStateAsync();
    private async void ScanApplications_Click(object sender, RoutedEventArgs e) => await RefreshAllStateAsync();
    private void JumpToApplications_Click(object sender, RoutedEventArgs e) => NavApplications.IsChecked = true;
    private void JumpToBrowserConflicts_Click(object sender, RoutedEventArgs e) => NavBrowser.IsChecked = true;
    private void JumpToActivity_Click(object sender, RoutedEventArgs e) => NavActivity.IsChecked = true;

    private async Task BrowseExecutableForAppAsync(string appKey, string displayName)
    {
        var dlg = new OpenFileDialog
        {
            Title = $"Select Executable for {displayName}",
            Filter = "Windows Executables (*.exe)|*.exe",
            CheckFileExists = true
        };

        if (dlg.ShowDialog(this) != true)
            return;

        var (isValid, version, message) = _app.ApplicationDetector.ValidateManualExecutable(appKey, dlg.FileName);
        if (!isValid)
        {
            MessageBox.Show($"Selected file failed validation:\n\n{message}", $"Invalid {displayName} Executable", MessageBoxButton.OK, MessageBoxImage.Warning);
            SetStatus($"Manual selection rejected for {displayName}: {message}");
            return;
        }

        var prefs = _app.SettingsService.Load();
        prefs.ManualPaths[appKey] = dlg.FileName;
        _app.SettingsService.Save(prefs);
        await RefreshAllStateAsync();
        SetStatus($"Saved and validated {displayName} ({version ?? "OK"}) -> {dlg.FileName}");
    }

    private async Task TestApplicationIntegrationAsync(ManagerInfo info)
    {
        if (string.IsNullOrWhiteSpace(info.ExecutablePath))
        {
            MessageBox.Show($"{info.DisplayName} is not configured. Install it or click 'Browse...' to choose its executable.", info.DisplayName, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SetStatus($"Testing {info.DisplayName} integration...");
        var (ok, ver, msg) = await Task.Run(() => _app.ApplicationDetector.ValidateManualExecutable(info.AppKey, info.ExecutablePath));
        await RefreshAllStateAsync();
        MessageBox.Show(
            ok ? $"Integration Test Passed!\n\n{msg}\nVersion: {ver ?? "detected"}" : $"Integration Test Failed!\n\n{msg}",
            $"{info.DisplayName} Integration Test",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Error);
    }

    private async void DashQuickRoute_Click(object sender, RoutedEventArgs e)
    {
        string url = DashQuickUrlBox.Text?.Trim() ?? string.Empty;
        string? targetTag = (DashQuickTargetBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();

        var req = new DownloadRouteRequest
        {
            Url = url,
            RequestedManager = string.IsNullOrWhiteSpace(targetTag) ? null : targetTag,
            AllowPrompt = false,
            Interactive = true,
            OutputDir = _prefs.DefaultDownloadDirectory,
            YtDlpFormat = _prefs.DefaultYtDlpFormat
        };

        SetStatus("Routing request...");
        var decision = await _app.DownloadRouter.RouteAsync(req);

        DashQuickResultText.Visibility = Visibility.Visible;
        DashQuickResultText.Text = $"{decision.RequestType} -> {decision.SelectedManager.ToUpperInvariant()}: {decision.Message}" +
                                   (!string.IsNullOrWhiteSpace(decision.RecoveryAction) ? $" ({decision.RecoveryAction})" : "");
        DashQuickResultText.Foreground = (Brush)FindResource(decision.Ok ? "SuccessFgBrush" : "WarningFgBrush");

        if (!decision.Ok && decision.RouteAction == RouteActionType.RequireFdmForTorrent)
        {
            var r = MessageBox.Show(
                $"{decision.Message}\n\nWould you like to open the official Free Download Manager download page?",
                "Free Download Manager Required for Torrents",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (r == MessageBoxResult.Yes && !string.IsNullOrWhiteSpace(decision.OfficialDownloadUrl))
            {
                OpenUrlInDefaultBrowser(decision.OfficialDownloadUrl);
            }
        }

        await RefreshAllStateAsync();
    }

    private async void RegisterRepairNativeHost_Click(object sender, RoutedEventArgs e)
    {
        var prefs = _app.SettingsService.Load();
        prefs.ActiveExtensionChannel = RadioChannelProd.IsChecked == true ? ExtensionChannel.Production : ExtensionChannel.Development;
        prefs.DevelopmentExtensionId = TxtDevExtensionId.Text.Trim().ToLowerInvariant();
        prefs.ProductionExtensionId = TxtProdExtensionId.Text.Trim().ToLowerInvariant();
        _app.SettingsService.Save(prefs);

        string? hostExe = ResolveNativeHostExecutablePath();
        if (string.IsNullOrWhiteSpace(hostExe))
        {
            ShowBrowserFeedback("Native Messaging host executable (RFL.DownloadSelector.Host.exe) was not found.", isSuccess: false);
            return;
        }

        string manifestDir = Path.GetDirectoryName(hostExe)!;
        var (ok, msg) = _app.ChromeIntegrationService.RegisterOrRepairNativeHost(prefs, hostExe, manifestDir);
        await RefreshAllStateAsync();
        ShowBrowserFeedback(msg, isSuccess: ok);
    }

    private async void TestNativeHost_Click(object sender, RoutedEventArgs e)
    {
        string? hostExe = ResolveNativeHostExecutablePath();
        if (string.IsNullOrWhiteSpace(hostExe))
        {
            ShowBrowserFeedback("Native host executable not found.", isSuccess: false);
            return;
        }

        SetStatus("Testing Native Messaging host handshake...");
        var (ok, msg, _) = await _app.ChromeIntegrationService.TestNativeHostConnectionAsync(hostExe);
        ShowBrowserFeedback(msg, isSuccess: ok);
        SetStatus(ok ? "Native host test passed." : "Native host test failed.");
    }

    private async void UninstallNativeHost_Click(object sender, RoutedEventArgs e)
    {
        string? hostExe = ResolveNativeHostExecutablePath();
        string? dir = !string.IsNullOrWhiteSpace(hostExe) ? Path.GetDirectoryName(hostExe) : null;
        var (ok, msg) = _app.ChromeIntegrationService.UninstallNativeHostRegistration(dir);
        await RefreshAllStateAsync();
        ShowBrowserFeedback(msg, isSuccess: ok);
    }

    private void OpenChromeExtensions_Click(object sender, RoutedEventArgs e)
    {
        LaunchBrowserAtUrl("chrome://extensions/", _currentChromeSnapshot.Chrome.ExecutablePath, "Google Chrome");
    }

    private void OpenEdgeExtensions_Click(object sender, RoutedEventArgs e)
    {
        LaunchBrowserAtUrl("edge://extensions/", _currentChromeSnapshot.Edge.ExecutablePath, "Microsoft Edge");
    }

    private void OpenUnpackedExtensionFolder_Click(object sender, RoutedEventArgs e)
    {
        string? extFolder = ResolveUnpackedExtensionDirectory();
        if (string.IsNullOrWhiteSpace(extFolder) || !Directory.Exists(extFolder))
        {
            MessageBox.Show("Unpacked browser extension folder (Chrome & Edge) was not found next to the application.", ProductMetadata.ProductName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", ArgumentList = { extFolder }, UseShellExecute = false });
    }

    private void OpenChromeWebStore_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ProductMetadata.ChromeWebStoreListingUrl))
        {
            OpenUrlInDefaultBrowser(ProductMetadata.ChromeWebStoreListingUrl);
        }
        else
        {
            MessageBox.Show(
                "No Chrome Web Store production listing URL is configured in this build yet.\n\nUse the Development channel ('Load unpacked' from the extension folder) until the extension is published.",
                "Chrome Web Store Listing Not Configured",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void OpenEdgeAddOns_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ProductMetadata.EdgeAddOnsListingUrl))
        {
            OpenUrlInDefaultBrowser(ProductMetadata.EdgeAddOnsListingUrl);
        }
        else
        {
            MessageBox.Show(
                "No Microsoft Edge Add-ons store listing URL is configured in this build yet.\n\nUse the Development channel ('Load unpacked' in edge://extensions from the extension folder) until the extension is published.",
                "Edge Add-ons Listing Not Configured",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private async void RecheckConflicts_Click(object sender, RoutedEventArgs e)
    {
        await RefreshAllStateAsync();
        ShowBrowserFeedback("Rechecked Chrome and Microsoft Edge profiles and registry for FDM/IDM extensions.", isSuccess: !_currentChromeSnapshot.HasActiveConflicts);
    }

    private async Task ConfirmConflictDisabledAsync(ConflictExtensionInfo conflict)
    {
        // Re-inspect Chrome and Edge profiles right now so we never blindly clear an enabled extension!
        await RefreshAllStateAsync();
        var refreshed = _currentChromeSnapshot.Conflicts.FirstOrDefault(c => c.Key == conflict.Key);
        if (refreshed != null && refreshed.EnabledInProfiles.Count > 0)
        {
            MessageBox.Show(
                $"{conflict.Name} still appears ENABLED in browser profile(s): {string.Join(", ", refreshed.EnabledInProfiles)}.\n\nPlease disable it on chrome://extensions or edge://extensions first, close or reload browser preferences, and then re-check.",
                "Extension Still Enabled",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var prefs = _app.SettingsService.Load();
        prefs.ConfirmedDisabledConflicts[conflict.Key] = DateTimeOffset.UtcNow;
        _app.SettingsService.Save(prefs);
        await RefreshAllStateAsync();
        ShowBrowserFeedback($"Confirmed: {conflict.Name} marked disabled by user.", isSuccess: true);
    }

    private void BrowseDownloadDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Select Default Download Folder",
            InitialDirectory = Directory.Exists(TxtDefaultDownloadDir.Text) ? TxtDefaultDownloadDir.Text : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        if (dlg.ShowDialog(this) == true)
        {
            TxtDefaultDownloadDir.Text = dlg.FolderName;
        }
    }

    private async void SavePreferences_Click(object sender, RoutedEventArgs e)
    {
        var prefs = _app.SettingsService.Load();

        if (Enum.TryParse<PreferredDownloader>(GetSelectedComboTag(CmbPreferredDownloader), out var prefDl))
            prefs.PreferredDownloader = prefDl;

        prefs.AskEveryTime = ChkAskEveryTime.IsChecked == true;
        prefs.AllowChromeFallbackForNormal = ChkAllowChromeFallback.IsChecked == true;

        if (Enum.TryParse<VideoRoutingMode>(GetSelectedComboTag(CmbVideoMode), out var vidMode))
            prefs.VideoRoutingMode = vidMode;

        prefs.DefaultYtDlpFormat = GetSelectedComboTag(CmbYtDlpFormat) ?? "best";
        prefs.PreferFfmpegMuxing = ChkPreferFfmpeg.IsChecked == true;

        string rawCookies = TxtYtDlpCookiesPath.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(rawCookies))
        {
            prefs.YtDlpCookiesFilePath = string.Empty;
        }
        else
        {
            string? validCookies = YtDlpAdapter.ValidateCookiesFilePath(rawCookies);
            if (validCookies == null)
            {
                MessageBox.Show("Cookies file must be an existing .txt Netscape cookies file with a full path.", ProductMetadata.ProductName, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            prefs.YtDlpCookiesFilePath = validCookies;
        }

        string? safeDir = SecurityValidator.ValidateSafeDirectory(TxtDefaultDownloadDir.Text);
        if (safeDir != null)
            prefs.DefaultDownloadDirectory = safeDir;

        prefs.SanitizeFilenames = ChkSanitizeFilenames.IsChecked == true;

        _app.SettingsService.Save(prefs);
        await RefreshAllStateAsync();

        PrefSavedText.Text = "✓ Preferences saved.";
        PrefSavedText.Visibility = Visibility.Visible;
        SetStatus("Download preferences saved.");
    }

    private void BrowseCookiesFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Netscape cookies.txt File for yt-dlp",
            Filter = "Cookies Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() == true)
        {
            TxtYtDlpCookiesPath.Text = dialog.FileName;
        }
    }

    private void ClearCookiesFile_Click(object sender, RoutedEventArgs e)
    {
        TxtYtDlpCookiesPath.Text = string.Empty;
    }

    private void RefreshActivity_Click(object sender, RoutedEventArgs e) => BindActivityPage();

    private void ClearActivity_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Clear recorded routing activity history?", ProductMetadata.ProductName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _app.ActivityLogService.ClearActivity();
            BindActivityPage();
            BindDashboard();
            SetStatus("Activity history cleared.");
        }
    }

    private void OpenLogsFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_app.ActivityLogService.LogsDirectory);
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", ArgumentList = { _app.ActivityLogService.LogsDirectory }, UseShellExecute = false });
    }

    private async void RunDiagnosticsReport_Click(object sender, RoutedEventArgs e)
    {
        await RefreshAllStateAsync();
        var sb = new StringBuilder();
        sb.AppendLine($"Product: {ProductMetadata.ProductName} v{ProductMetadata.Version} ({ProductMetadata.Organization} / {ProductMetadata.Division})");
        sb.AppendLine($"OS: {RuntimeInformation.OSDescription} | Runtime: {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"Supported Browsers: {ProductMetadata.SupportedBrowsersSummary}");
        sb.AppendLine($"Google Chrome: {(_currentChromeSnapshot.Chrome.Installed ? _currentChromeSnapshot.Chrome.ExecutablePath : "Not Found")}");
        sb.AppendLine($"Microsoft Edge: {(_currentChromeSnapshot.Edge.Installed ? _currentChromeSnapshot.Edge.ExecutablePath : "Not Found")}");
        sb.AppendLine($"Native Host Healthy: {_currentChromeSnapshot.NativeHost.IsHealthy} (ChromeKey={_currentChromeSnapshot.NativeHost.ChromeRegistered}, EdgeKey={_currentChromeSnapshot.NativeHost.EdgeRegistered})");
        sb.AppendLine($"RFL Extension (Chrome): {_currentChromeSnapshot.RflExtension.ChromeStatusSummary}");
        sb.AppendLine($"RFL Extension (Edge): {_currentChromeSnapshot.RflExtension.EdgeStatusSummary}");
        foreach (var kv in _currentApps)
        {
            sb.AppendLine($"App [{kv.Key}]: {kv.Value.DetectionStatus} | v={kv.Value.Version ?? "-"} | Path={kv.Value.ExecutablePath ?? "-"}");
        }
        foreach (var c in _currentChromeSnapshot.Conflicts)
        {
            sb.AppendLine($"Conflict [{c.Key}]: Detected={c.Detected} Active={c.IsActiveConflict} Method={c.DetectionMethod}");
        }

        string? hostExe = ResolveNativeHostExecutablePath();
        if (!string.IsNullOrEmpty(hostExe))
        {
            var (ok, msg, _) = await _app.ChromeIntegrationService.TestNativeHostConnectionAsync(hostExe);
            sb.AppendLine($"Native Host Live Ping: {ok} ({msg})");
        }

        DiagReportText.Text = sb.ToString().TrimEnd();
        SetStatus("Live diagnostic check finished.");
    }

    private async void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var prefs = _app.SettingsService.Load();

        if (Enum.TryParse<ThemePreference>(GetSelectedComboTag(CmbTheme), out var theme))
            prefs.Theme = theme;

        prefs.StartWithWindows = ChkStartWithWindows.IsChecked == true;
        prefs.RescanApplicationsOnStartup = ChkAutoScanStartup.IsChecked == true;
        prefs.ScanPathForTools = ChkScanPathTools.IsChecked == true;
        prefs.VerboseDiagnostics = ChkVerboseLogs.IsChecked == true;

        if (int.TryParse(TxtLogRetentionDays.Text, out int days))
            prefs.LogRetentionDays = Math.Clamp(days, 1, 365);

        _app.SettingsService.Save(prefs);
        _app.ApplyTheme(prefs.Theme);

        string? appExe = Environment.ProcessPath;
        _app.SettingsService.ApplyWindowsStartupSetting(prefs.StartWithWindows, appExe);

        await RefreshAllStateAsync();
        SettingsSavedText.Text = "✓ Settings applied.";
        SettingsSavedText.Visibility = Visibility.Visible;
        SetStatus("Application settings saved.");
    }

    private void PurgeLogs_Click(object sender, RoutedEventArgs e)
    {
        _app.ActivityLogService.PurgeOldLogs(_prefs.LogRetentionDays);
        SetStatus($"Purged diagnostic logs older than {_prefs.LogRetentionDays} days.");
    }

    private async void ResetSettings_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Reset all RFL Download Selector settings to defaults?", "Reset Settings", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var defaults = _app.SettingsService.ResetToDefaults();
        _app.ApplyTheme(defaults.Theme);
        _app.SettingsService.ApplyWindowsStartupSetting(false, Environment.ProcessPath);
        await RefreshAllStateAsync();
        SetStatus("All settings reset to defaults.");
    }

    private void ViewLicense_Click(object sender, RoutedEventArgs e)
    {
        string content = ReadRepoOrAppDocument("LICENSE")
                         ?? "GNU GENERAL PUBLIC LICENSE Version 3, 29 June 2007\n\nLICENSE file could not be located next to the executable. Refer to https://www.gnu.org/licenses/gpl-3.0.txt.";
        new TextViewerWindow("GNU General Public License v3.0", "RFL Download Selector — SPDX-License-Identifier: GPL-3.0-only", content) { Owner = this }.ShowDialog();
    }

    private void ViewThirdPartyNotices_Click(object sender, RoutedEventArgs e)
    {
        string content = ReadRepoOrAppDocument("THIRD-PARTY-NOTICES.md")
                         ?? "THIRD-PARTY-NOTICES.md was not found next to the executable.";
        new TextViewerWindow("Third-Party Software Notices", "Independent licenses and acknowledgments", content) { Owner = this }.ShowDialog();
    }

    private void OpenRepository_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ProductMetadata.RepositoryUrl))
        {
            OpenUrlInDefaultBrowser(ProductMetadata.RepositoryUrl);
        }
        else
        {
            MessageBox.Show(
                "No verified public repository URL is configured in this release build.",
                "Repository Link Not Configured",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void ReportIssue_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ProductMetadata.IssueTrackerUrl))
        {
            OpenUrlInDefaultBrowser(ProductMetadata.IssueTrackerUrl);
        }
        else
        {
            MessageBox.Show(
                "No verified public issue tracker URL is configured in this release build. Use Activity & Diagnostics -> Open Logs to inspect local diagnostic logs.",
                "Issue Tracker Not Configured",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    // Helpers

    private void ShowBrowserFeedback(string message, bool isSuccess)
    {
        BrowserActionFeedbackText.Text = message;
        BrowserActionFeedbackText.Foreground = (Brush)FindResource(isSuccess ? "SuccessFgBrush" : "ErrorFgBrush");
        BrowserActionFeedbackText.Visibility = Visibility.Visible;
    }

    private void SetStatus(string text) => StatusBarText.Text = text;

    private Border CreateStatusPill(ApplicationDetectionStatus status, Thickness? margin = null)
    {
        (string label, string bgKey, string fgKey) = status switch
        {
            ApplicationDetectionStatus.Ready => ("Ready", "SuccessBgBrush", "SuccessFgBrush"),
            ApplicationDetectionStatus.Detected => ("Detected", "AccentBlueSubtleBrush", "AccentBlueBrush"),
            ApplicationDetectionStatus.Invalid => ("Invalid", "ErrorBgBrush", "ErrorFgBrush"),
            ApplicationDetectionStatus.MissingDependency => ("Missing Dep", "WarningBgBrush", "WarningFgBrush"),
            _ => ("Not Detected", "WarningBgBrush", "WarningFgBrush")
        };

        var pill = new Border
        {
            Background = (Brush)FindResource(bgKey),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(9, 3, 9, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = margin ?? new Thickness(0)
        };
        pill.Child = new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource(fgKey)
        };
        return pill;
    }

    private void AddMetaRow(Grid grid, int row, string label, string value, bool monospace = false)
    {
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = (Brush)FindResource("TextMutedBrush"),
            Margin = new Thickness(0, 2, 0, 2)
        };
        var val = new TextBlock
        {
            Text = value,
            FontSize = 12,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = value,
            Margin = new Thickness(0, 2, 0, 2)
        };
        if (monospace)
        {
            val.FontFamily = new FontFamily("Consolas, monospace");
        }
        Grid.SetRow(lbl, row);
        Grid.SetColumn(lbl, 0);
        Grid.SetRow(val, row);
        Grid.SetColumn(val, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(val);
    }

    private static void SelectComboByTag(ComboBox combo, string tagValue)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tagValue, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static string? GetSelectedComboTag(ComboBox combo)
        => (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString();

    private static void LaunchBrowserAtUrl(string url, string? executablePath, string browserDisplayName)
    {
        if (!string.IsNullOrWhiteSpace(executablePath) && File.Exists(executablePath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = executablePath,
                ArgumentList = { url },
                UseShellExecute = false
            });
            return;
        }

        MessageBox.Show($"{browserDisplayName} was not found. Open '{url}' manually inside {browserDisplayName}.", ProductMetadata.ProductName, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void OpenUrlInDefaultBrowser(string url)
    {
        if (!SecurityValidator.TryValidateUrl(url, allowMagnet: false, out _, out _))
            return;
        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }

    private static string? ResolveNativeHostExecutablePath()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "RFL.DownloadSelector.Host.exe"),
            Path.Combine(baseDir, "native-host", "RFL.DownloadSelector.Host.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "native-host", "publish", "RFL.DownloadSelector.Host.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "native-host", "bin", "Release", "net8.0-windows", "RFL.DownloadSelector.Host.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "native-host", "bin", "Debug", "net8.0-windows", "RFL.DownloadSelector.Host.exe"))
        ];

        return candidates.FirstOrDefault(File.Exists);
    }

    private static string? ResolveUnpackedExtensionDirectory()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "extension"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "extension")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "extension"))
        ];

        return candidates.FirstOrDefault(d => Directory.Exists(d) && File.Exists(Path.Combine(d, "manifest.json")));
    }

    private static string? ReadRepoOrAppDocument(string fileName)
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, fileName),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", fileName)),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", fileName))
        ];

        string? found = candidates.FirstOrDefault(File.Exists);
        return found != null ? File.ReadAllText(found) : null;
    }
}
