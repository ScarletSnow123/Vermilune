using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class DownloadPage : UserControl
{
    public DownloadPage()
    {
        InitializeComponent();
        TaskList.ItemsSource = TaskCenter.Tasks;
        TaskCenter.Changed += OnChanged;
        Loaded += (_, _) => Refresh();
        Unloaded += (_, _) => TaskCenter.Changed -= OnChanged;
    }

    private void OnChanged() => Dispatcher.UIThread.Post(Refresh);

    private void Refresh()
    {
        var tasks = TaskCenter.Tasks;
        var running = tasks.Count(t => t.IsRunning);
        var done = tasks.Count(t => t.State == DownloadTaskState.Done);
        SummaryText.Text = $"{tasks.Count} 个任务 · 进行中 {running} · 完成 {done}" +
                           (DownloadGate.IsPaused ? " · 已暂停" : "");
    }

    private async void Install_Click(object? sender, RoutedEventArgs e)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        var installed = await Dialogs.InstallDialog.ShowAsync(owner);
        if (installed)
        {
            StatusText.Text = "安装完成，版本列表已刷新。";
            LauncherApp.I.Versions.Refresh();
        }
    }

    private void CancelTask_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: DownloadTaskItem item })
        {
            item.Cancel();
            StatusText.Text = "已取消：" + item.Title;
        }
    }

    private void ToggleGate_Click(object? sender, RoutedEventArgs e)
    {
        DownloadGate.Toggle();
        StatusText.Text = DownloadGate.IsPaused ? "已暂停全部下载" : "已继续全部下载";
        Refresh();
    }

    private void CancelAll_Click(object? sender, RoutedEventArgs e)
    {
        var count = 0;
        foreach (var task in TaskCenter.Tasks.Where(t => t.IsRunning).ToList())
        {
            task.Cancel();
            count++;
        }
        StatusText.Text = $"已取消 {count} 个任务";
    }

    private void Clear_Click(object? sender, RoutedEventArgs e)
    {
        var finished = TaskCenter.Tasks.Where(t => !t.IsRunning).ToList();
        foreach (var task in finished) TaskCenter.Tasks.Remove(task);
        StatusText.Text = $"清理了 {finished.Count} 个已完成任务";
        Refresh();
    }
}
