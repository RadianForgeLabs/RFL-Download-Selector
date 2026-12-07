// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Windows;

namespace RFL.DownloadSelector.App;

public partial class TextViewerWindow : Window
{
    public TextViewerWindow(string title, string subtitle, string content)
    {
        InitializeComponent();
        Title = $"{title} — RFL Download Selector";
        TitleText.Text = title;
        SubtitleText.Text = subtitle;
        ContentBox.Text = content;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
