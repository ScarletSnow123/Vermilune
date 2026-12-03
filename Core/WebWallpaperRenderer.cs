using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Vermilune.Core;

/// <summary>
/// 用隐藏的 WebView2 渲染 Web 壁纸，再以固定帧率抓成位图交给 WPF 窗口显示。
/// 这样不会出现 WebView2 的 HWND 盖住启动器界面的问题。
/// </summary>
public sealed class WebWallpaperRenderer : IDisposable
{
    private Window? _host;
    private WebView2? _view;
    private TimeSpan _frameInterval = TimeSpan.FromMilliseconds(33);
    private bool _capturing;
    private bool _ready;

    public event Action<BitmapSource>? FrameReady;
    public event Action<string>? Failed;

    public async Task StartAsync(string htmlPath, int frameRate = 30)
    {
        _frameInterval = AnimationFps.WallpaperInterval(frameRate);
        try
        {
            _host = new Window
            {
                Width = 1280,
                Height = 720,
                Left = -20000,
                Top = -20000,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                Background = System.Windows.Media.Brushes.Black,
                Content = null
            };
            _view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Black };
            _host.Content = _view;
            _host.Show();

            var userData = Path.Combine(AppPaths.CacheDir, "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, userData);
            await _view.EnsureCoreWebView2Async(environment);
            _view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _view.CoreWebView2.Settings.AreDevToolsEnabled = false;
            _view.CoreWebView2.Settings.IsStatusBarEnabled = false;
            _view.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnNavigation(object? sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (!e.IsSuccess) completed.TrySetException(new InvalidOperationException("Web 壁纸加载失败：" + e.WebErrorStatus));
                else completed.TrySetResult(true);
            }
            _view.CoreWebView2.NavigationCompleted += OnNavigation;
            try
            {
                _view.Source = new Uri(htmlPath, UriKind.Absolute);
                await completed.Task.WaitAsync(TimeSpan.FromSeconds(20));
            }
            finally { _view.CoreWebView2.NavigationCompleted -= OnNavigation; }

            _ready = true;
            // 自定节奏的抓帧循环：目标 30fps，抓取慢于 33ms 就自然降到能跑满的速度。
            _ = RenderLoopAsync();
            await CaptureAsync();
        }
        catch (Exception ex)
        {
            Log.Warn("Web 壁纸渲染失败：" + ex.Message);
            Failed?.Invoke(ex.Message);
            Dispose();
        }
    }

    private async Task RenderLoopAsync()
    {
        var target = _frameInterval;
        while (_ready)
        {
            var start = Stopwatch.GetTimestamp();
            await CaptureAsync();
            var elapsed = Stopwatch.GetElapsedTime(start);
            var wait = target - elapsed;
            // Task.Delay 的精度只有 ~15ms，落后于目标时直接让出一下继续抓，避免被睡成 20fps。
            if (wait > TimeSpan.FromMilliseconds(1)) await Task.Delay(wait);
            else await Task.Yield();
        }
    }

    private async Task CaptureAsync()
    {
        if (!_ready || _capturing || UiAnimationGate.Busy || _view?.CoreWebView2 is null) return;
        _capturing = true;
        try
        {
            using var stream = new MemoryStream();
            // JPEG 比 PNG 编码快得多，壁纸不需要透明通道，能明显提高抓帧速度。
            await _view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, stream);
            var bytes = stream.ToArray();

            // 解码放到后台线程再冻结，避免 30fps 下把 UI 线程占满。
            var bmp = await Task.Run<BitmapSource>(() =>
            {
                using var input = new MemoryStream(bytes);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = input;
                image.EndInit();
                image.Freeze();
                return image;
            });
            FrameReady?.Invoke(bmp);
        }
        catch (Exception ex)
        {
            Log.Warn("抓取 Web 壁纸帧失败：" + ex.Message);
        }
        finally { _capturing = false; }
    }

    public void Stop()
    {
        _ready = false;
        try { _view?.Dispose(); } catch { }
        _view = null;
        try { _host?.Close(); } catch { }
        _host = null;
    }

    public void Dispose() => Stop();
}
