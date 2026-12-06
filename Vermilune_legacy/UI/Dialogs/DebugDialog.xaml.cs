using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Vermilune.Core;

namespace Vermilune.UI.Dialogs;

/// <summary>高级设置里的调试面板：通知、下载任务条、界面动画的快速验证入口。</summary>
public partial class DebugDialog : Window
{
    private const long SimTotalBytes = 100L * 1024 * 1024;

    private static DebugDialog? _instance;
    private DownloadTaskItem? _sim;
    private DispatcherTimer? _simTimer;
    private long _simDone;
    private bool _pausedByDebug;

    public DebugDialog()
    {
        InitializeComponent();
        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
        _fpsTimer.Tick += (_, _) => UpdateFps();
        Loaded += (_, _) =>
        {
            System.Windows.Media.CompositionTarget.Rendering += OnFrameRendering;
            _fpsTimer.Start();
        };
        Closed += (_, _) =>
        {
            System.Windows.Media.CompositionTarget.Rendering -= OnFrameRendering;
            _fpsTimer.Stop();
            StopSimulation(cancel: true);
            if (_pausedByDebug) DownloadGate.Resume();
            _instance = null;
        };
        UpdateSimUi();
    }

    private readonly DispatcherTimer _fpsTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _frameCount;
    private long _lastFpsAt;

    private void OnFrameRendering(object? sender, EventArgs e) => _frameCount++;

    private void UpdateFps()
    {
        var now = Environment.TickCount64;
        var span = _lastFpsAt == 0 ? 1.0 : Math.Max(0.2, (now - _lastFpsAt) / 1000.0);
        var fps = _frameCount / span;
        _frameCount = 0;
        _lastFpsAt = now;
        var mode = LauncherApp.I.Settings.PerformanceMode ? "性能模式（透明关闭）" : "普通（窗口透明）";
        FpsText.Text = $"界面帧率：{fps:0} fps（{mode}）";
        TierText.Text = $"渲染 Tier {RenderCapability.Tier >> 16} · 动画上限 {AnimationFps.Ui} fps";
    }

    public static void Open(Window? owner)
    {
        if (_instance is not null)
        {
            _instance.Activate();
            return;
        }
        _instance = new DebugDialog { Owner = owner is { IsLoaded: true } ? owner : null };
        _instance.Show();
    }

    // ---------------- 通知 ----------------

    private void ToastSingle_Click(object sender, RoutedEventArgs e) =>
        LauncherApp.I.Notify("调试通知", "这是一条普通通知，右下角会显示倒计时滑条");

    private void ToastLong_Click(object sender, RoutedEventArgs e) =>
        LauncherApp.I.Notify("调试通知 · 长文本",
            "这条通知比较长，用来检查右上角卡片的换行和高度是否正常。" +
            "第二行再加一点内容，看看文字会不会把卡片撑得太宽或者挤在一起。");

    private void ToastStack_Click(object sender, RoutedEventArgs e)
    {
        for (var i = 1; i <= 4; i++)
            LauncherApp.I.Notify($"调试通知 {i}/4", "测试同屏堆叠与上限（最多 4 条）");
    }

    // ---------------- 下载任务 ----------------

    private void Simulate_Click(object sender, RoutedEventArgs e)
    {
        StopSimulation(cancel: false);
        _sim = TaskCenter.Begin("调试任务 · 模拟下载");
        _simDone = 0;
        _simTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _simTimer.Tick -= SimTick;
        _simTimer.Tick += SimTick;
        _simTimer.Start();
        SimButton.IsEnabled = false;
        CancelSimButton.Visibility = Visibility.Visible;
        UpdateSimUi();
    }

    private void SimTick(object? sender, EventArgs e)
    {
        if (_sim is null) return;
        if (DownloadGate.IsPaused) { UpdateSimUi(); return; }

        _simDone += 3L * 1024 * 1024;
        if (_simDone >= SimTotalBytes)
        {
            _sim.Report(new DownloadProgress
            {
                Stage = "下载运行库", Current = SimTotalBytes, Total = SimTotalBytes, Detail = "100 MB / 100 MB"
            });
            _sim.Done();
            StopSimulation(cancel: false);
            return;
        }

        var stage = _simDone < SimTotalBytes / 2 ? "下载客户端" : "下载运行库";
        _sim.Report(new DownloadProgress
        {
            Stage = stage,
            Current = _simDone,
            Total = SimTotalBytes,
            Detail = $"{_simDone / 1024 / 1024} MB / 100 MB"
        });
        UpdateSimUi();
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (DownloadGate.IsPaused)
        {
            DownloadGate.Resume();
            _pausedByDebug = false;
        }
        else
        {
            DownloadGate.Pause();
            _pausedByDebug = true;
        }
        UpdateSimUi();
    }

    private void CancelSim_Click(object sender, RoutedEventArgs e) => StopSimulation(cancel: true);

    private void OpenTasks_Click(object sender, RoutedEventArgs e) => TaskListWindow.ShowSingle(this);

    private void StopSimulation(bool cancel)
    {
        _simTimer?.Stop();
        if (_sim is not null && cancel && _sim.IsRunning)
        {
            _sim.Cancel();
            _sim.Cancelled();
        }
        SimButton.IsEnabled = true;
        CancelSimButton.Visibility = Visibility.Collapsed;
        UpdateSimUi();
    }

    private void UpdateSimUi()
    {
        PauseButton.Content = DownloadGate.IsPaused ? "继续下载" : "暂停下载";
        if (_sim is null)
        {
            SimStatus.Text = "没有正在运行的模拟任务";
            return;
        }
        SimStatus.Text = DownloadGate.IsPaused
            ? $"{_sim.Title} · 已暂停（点「继续下载」恢复）"
            : $"{_sim.Title} · {_sim.DetailLine} · {_sim.StateText} {_sim.PercentText}";
    }

    // ---------------- 界面动画 ----------------

    private void ReplayAnimation_Click(object sender, RoutedEventArgs e)
    {
        if (Owner is MainWindow window) window.ReplayPageAnimation();
    }

    // ---------------- 更新提示 ----------------

    private void TestUpdateNotice_Click(object sender, RoutedEventArgs e)
    {
        if (Owner is MainWindow window) window.ShowUpdateNoticePreview();
    }

    // ---------------- 弹窗 ----------------

    private void InfoDialog_Click(object sender, RoutedEventArgs e) =>
        MessageDialog.Show(this, "调试提示", "这是一条普通提示弹窗，用来检查遮罩、阴影与按钮样式。", "知道了", info: true);

    private void DangerDialog_Click(object sender, RoutedEventArgs e) =>
        MessageDialog.Show(this, "调试警告", "这是一条危险提示弹窗，用来检查红色图标与主按钮样式。",
            "仍然继续", "取消", danger: true);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
