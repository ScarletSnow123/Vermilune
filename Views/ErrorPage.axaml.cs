using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class ErrorPage : UserControl
{
    private readonly List<FileInfo> _reports = new();

    public ErrorPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
    }

    private void Reload()
    {
        _reports.Clear();
        try
        {
            var dir = AppPaths.CrashDir;
            if (Directory.Exists(dir))
                _reports.AddRange(new DirectoryInfo(dir)
                    .GetFiles("*", SearchOption.AllDirectories)
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(50));
        }
        catch (Exception ex)
        {
            ReportTitle.Text = "读报告失败了";
            ReportBody.Text = ex.Message;
            return;
        }

        ReportList.ItemsSource = _reports.Select(f => f.Name).ToList();
        ReportTitle.Text = _reports.Count == 0 ? "没崩过，挺好" : $"最近崩了 {_reports.Count} 次";
        ReportBody.Text = _reports.Count == 0 ? "游戏崩了就会在这儿冒出一份报告，能直接看原文。" : "左边点一份。";
    }

    private void Report_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var index = ReportList.SelectedIndex;
        if (index < 0 || index >= _reports.Count) return;
        var file = _reports[index];
        ReportTitle.Text = file.Name;
        try
        {
            var text = File.ReadAllText(file.FullName);
            ReportBody.Text = text.Length > 20000 ? text[..20000] + "\n…（已截断）" : text;
        }
        catch (Exception ex) { ReportBody.Text = "读取失败：" + ex.Message; }
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null) await clipboard.SetTextAsync(ReportBody.Text ?? "");
            ReportTitle.Text = "已复制到剪贴板";
        }
        catch (Exception ex) { ReportBody.Text = "复制失败：" + ex.Message; }
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.CrashDir);
            Process.Start(new ProcessStartInfo { FileName = AppPaths.CrashDir, UseShellExecute = true });
        }
        catch (Exception ex) { ReportBody.Text = "打开目录失败：" + ex.Message; }
        Reload();
    }
}
