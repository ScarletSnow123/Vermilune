using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views.Dialogs;

public partial class DebugDialog : Window
{
    private int _fakeCount;

    public DebugDialog()
    {
        InitializeComponent();
        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        Opened += (_, _) => RefreshStats();
    }

    public static async Task ShowAsync(Window? owner)
    {
        if (owner is null) return;
        var dialog = new DebugDialog();
        await dialog.ShowDialog(owner);
    }

    private MainWindow? Host => Owner as MainWindow;

    private void RefreshStats()
    {
        var app = LauncherApp.I;
        var mem = Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024;
        var info = System.Reflection.Assembly.GetExecutingAssembly()
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? UpdateService.CurrentVersion;
        var plus = info.IndexOf('+');
        if (plus > 0) info = info[..plus];
        StatsText.Text = $"版本 {info} · 实例 {app.Versions.Versions.Count} 个\n" +
                         $"任务 {TaskCenter.Tasks.Count} 个 · 内存 {mem} MB\n" +
                         $"数据目录 {AppPaths.DataDir}";
    }

    private void Toast_Click(object? sender, RoutedEventArgs e)
        => Host?.ShowToast("测试提示", "这条是调试面板弹的，几秒后自己消失。");

    private void FakeTask_Click(object? sender, RoutedEventArgs e)
    {
        _fakeCount++;
        var task = TaskCenter.Begin($"假下载 #{_fakeCount}");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        var progress = 0.0;
        timer.Tick += (_, _) =>
        {
            progress += 0.04;
            task.Report(new DownloadProgress
            {
                Stage = "假装在下载",
                Current = (long)(progress * 100),
                Total = 100,
                Detail = "fake.jar"
            });
            if (progress >= 1)
            {
                timer.Stop();
                task.Done();
                RefreshStats();
            }
        };
        timer.Start();
    }

    private void Replay_Click(object? sender, RoutedEventArgs e) => Host?.ReplayCurrentPage();

    private void FakeUpdate_Click(object? sender, RoutedEventArgs e)
        => Host?.ShowToast("有新版本 9.9.9", "假的，别去下。");

    private void Dialog_Click(object? sender, RoutedEventArgs e)
    {
        _ = MessageDialog.ShowAsync(this, "确认一下", "这就是个测试用的确认框，点哪个都行。", "好的", "算了");
    }

    private async void Latency_Click(object? sender, RoutedEventArgs e)
    {
        LatencyText.Text = "量三次，取最差的看看…";
        var worst = 0.0;
        for (var i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            sw.Stop();
            worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds);
            await Task.Delay(80);
        }
        LatencyText.Text = $"UI 线程最差延迟 {worst:0.0} ms";
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
