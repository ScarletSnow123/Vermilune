using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Vermilune.Core;

namespace Vermilune.UI.Dialogs;

/// <summary>独立的下载任务列表窗口（对应主页右下角的下载任务条）。</summary>
public partial class TaskListWindow : Window
{
    private static TaskListWindow? _instance;
    private readonly DispatcherTimer _clock;

    public TaskListWindow()
    {
        InitializeComponent();
        TaskList.ItemsSource = TaskCenter.Tasks;
        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => RefreshClocks();
        _clock.Start();
        TaskCenter.Changed += OnTasksChanged;
        Closed += (_, _) =>
        {
            TaskCenter.Changed -= OnTasksChanged;
            _clock.Stop();
        };
        RefreshState();
    }

    public static void ShowSingle(Window? owner)
    {
        if (_instance is not null)
        {
            if (_instance.WindowState == WindowState.Minimized) _instance.WindowState = WindowState.Normal;
            _instance.Activate();
            return;
        }
        _instance = new TaskListWindow { Owner = owner is { IsLoaded: true } ? owner : null };
        _instance.Closed += (_, _) => _instance = null;
        _instance.Show();
    }

    private void OnTasksChanged() => RefreshState();

    private void RefreshState()
    {
        var running = TaskCenter.RunningCount;
        CountText.Text = TaskCenter.Tasks.Count == 0
            ? ""
            : $"{running} 个进行中{(DownloadGate.IsPaused ? " · 已暂停" : "")} · 共 {TaskCenter.Tasks.Count} 个";
        EmptyHint.Visibility = TaskCenter.Tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PauseButton.Content = DownloadGate.IsPaused ? "继续下载" : "暂停全部";
        PauseButton.IsEnabled = running > 0 || DownloadGate.IsPaused;
    }

    private void RefreshClocks()
    {
        foreach (var task in TaskCenter.Tasks) task.RefreshClock();
        RefreshState();
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        DownloadGate.Toggle();
        RefreshState();
    }

    private void CancelOne_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DownloadTaskItem task }) task.Cancel();
    }

    private void CancelAll_Click(object sender, RoutedEventArgs e) => TaskCenter.CancelAll();

    private void Clear_Click(object sender, RoutedEventArgs e) => TaskCenter.ClearFinished();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
