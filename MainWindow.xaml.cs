using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Vermilune.Core;
using Vermilune.UI;
using Vermilune.UI.Dialogs;
using Vermilune.UI.Pages;

namespace Vermilune;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _taskTimer;
    private readonly Queue<(string Title, string Message)> _toastQueue = new();
    private int _taskTick;
    private string _currentPage = "launch";
    private string _currentHomeLayout = "classic";
    private bool _isMaximized;
    private bool _ready;
    private bool _backgroundRolled;
    private bool _checkingUpdate;
    private bool _updatingSliders;
    private bool _navExpanded;
    private bool _navCompact;
    private bool _navDensityApplied;
    private bool _closeForGame;
    private Rect _restoreBounds;
    private string _loadedBackgroundPath = "";
    private string _updateUrl = "";
    private BitmapImage? _loadedBackground;
    private DispatcherTimer? _wallpaperTimer;
    private DispatcherTimer? _wallpaperDebounce;
    private FileSystemWatcher? _wallpaperWatcher;
    private string _lastWallpaperPath = "";
    private DispatcherTimer? _gifTimer;
    private List<BitmapSource>? _gifFrames;
    private List<TimeSpan>? _gifDelays;
    private int _gifIndex;
    private WebWallpaperRenderer? _webRenderer;
    private string _webPath = "";
    private int _webFps = -1;

    public MainWindow()
    {
        InitializeComponent();
        _taskTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _taskTimer.Tick += (_, _) => TickTasks();
        SizeChanged += (_, _) => UpdateNavDensity();
        NavRail.SizeChanged += (_, _) => UpdateNavDensity();
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
                Closed += (_, _) =>
        {
            LauncherApp.I.Frp.Stop();
            LauncherApp.I.Vox.Stop();
            LauncherApp.I.Server.Dispose();
            _webRenderer?.Dispose();
            _gifTimer?.Stop();
            _wallpaperWatcher?.Dispose();
            _wallpaperDebounce?.Stop();
        };
        StateChanged += (_, _) => { };
    }

    public void OnAppReady()
    {
        _ready = true;
        var s = LauncherApp.I.Settings;
        _currentHomeLayout = s.HomeLayout;
        try
        {
            var work = SystemParameters.WorkArea;
            var targetWidth = s.WindowWidth >= MinWidth ? s.WindowWidth : 1280;
            var targetHeight = s.WindowHeight >= MinHeight ? s.WindowHeight : 800;
            Width = Math.Max(MinWidth, Math.Min(targetWidth, work.Width - 24));
            Height = Math.Max(MinHeight, Math.Min(targetHeight, work.Height - 24));
            Left = work.Left + Math.Max(0, (work.Width - Width) / 2);
            Top = work.Top + Math.Max(0, (work.Height - Height) / 2);
        }
        catch { }

        if (s.Maximized) ToggleMaximize();
        RollRandomBackground();
        ApplyTheme();
        WallpaperEngineService.HighQualityPreviewReady += _ =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (LauncherApp.I.Settings.BackgroundMode == "wallpaper") ApplyTheme();
            }));
        _wallpaperTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _wallpaperTimer.Tick += (_, _) => RefreshWallpaperIfChanged();
        _wallpaperTimer.Start();
        StartWallpaperWatcher();
        _updatingSliders = true;
        OpacitySlider.Value = s.UiOpacity * 100;
        BgOpacitySlider.Value = s.BackgroundImageOpacity * 100;
        _updatingSliders = false;
        OpacityValue.Text = $"{s.UiOpacity * 100:0}%";
        RailVersion.Text = "v" + UpdateService.CurrentVersion;

        LauncherApp.I.SettingsChanged += OnSettingsChanged;
        LauncherApp.I.VersionsChanged += OnVersionsChanged;
        LauncherApp.I.JavaScanned += OnVersionsChanged;
        LauncherApp.I.Toast += ShowToast;
        TaskCenter.Changed += RefreshTaskBar;
        _taskTimer.Start();
        RefreshTaskBar();
        LauncherApp.I.Launch.ProgressChanged += OnLaunchProgress;
        LauncherApp.I.Launch.Exited += OnLaunchExited;

        NavigateTo("launch");
        UpdateNavDensity();
        UpdateTitleStatus();
        Dispatcher.BeginInvoke(new Action(PreloadPages), DispatcherPriority.ApplicationIdle);
        _ = CheckForUpdatesAsync(true);
    }

    private void PreloadPages()
    {
        // 首次切页时现场构造页面会有一次短暂卡顿，利用空闲时间先建好。
        foreach (var key in new[] { "download", "versions", "settings", "multiplayer", "sync", "error", "more" })
        {
            if (_pages.ContainsKey(key)) continue;
            try { _pages[key] = CreatePage(key); }
            catch (Exception ex) { Log.Warn("预加载页面失败 " + key + "：" + ex.Message); }
        }
    }

    public async Task CheckForUpdatesAsync(bool silent)
    {
        if (_checkingUpdate) return;
        _checkingUpdate = true;
        try
        {
            var update = await UpdateService.CheckAsync();
            if (update is null)
            {
                // 已经是最新版就不打扰；只有手动检查时才给一句反馈。
                if (!silent) LauncherApp.I.Notify("检查更新", "已经是最新版本 " + UpdateService.CurrentVersion);
                return;
            }
            ShowUpdateNotice(update);
        }
        catch (Exception ex)
        {
            Log.Warn("检查更新失败：" + ex.Message);
            if (!silent) LauncherApp.I.Notify("检查更新失败", "网络不可用或 GitHub API 被拦截");
        }
        finally { _checkingUpdate = false; }
    }

    /// <summary>发现新版本时在左上角放一张常驻卡片：没有倒计时，不会自己消失。</summary>
    private void ShowUpdateNotice(UpdateInfo update)
    {
        _updateUrl = update.Url;
        UpdateTitle.Text = "发现新版本 " + update.Version;
        UpdateMessage.Text = $"你现在是 {UpdateService.CurrentVersion}，点「查看更新」去下载页看看吧";
        UpdateNotice.Visibility = Visibility.Visible;
    }

    private void UpdateAction_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_updateUrl)) Shell.OpenUrl(_updateUrl);
    }

    private void UpdateClose_Click(object sender, RoutedEventArgs e) => UpdateNotice.Visibility = Visibility.Collapsed;

    /// <summary>调试用：用假版本号触发更新提示，检查文字与排版。</summary>
    public void ShowUpdateNoticePreview()
    {
        ShowUpdateNotice(new UpdateInfo(
            UpdateService.CurrentVersion + "-preview",
            "Vermilune v" + UpdateService.CurrentVersion,
            "https://github.com/ScarletSnow123/Vermilune/releases",
            "测试文本"));
    }

    private void OnSettingsChanged()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var layout = LauncherApp.I.Settings.HomeLayout;
            if (!string.Equals(layout, _currentHomeLayout, StringComparison.OrdinalIgnoreCase))
            {
                _currentHomeLayout = layout;
                _pages.Remove("launch");
                if (string.Equals(_currentPage, "launch", StringComparison.OrdinalIgnoreCase)) NavigateTo("launch");
            }
            ApplyTheme();
            UpdateTitleStatus();
        }));
    }

    private void OnVersionsChanged()
    {
        Dispatcher.BeginInvoke(new Action(UpdateTitleStatus));
    }

    private void OnLaunchProgress(LaunchProgress p)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            TitleStatus.Text = p.State switch
            {
                LaunchState.Preparing => p.Stage,
                LaunchState.Downloading => p.Stage,
                LaunchState.Starting => "正在启动游戏…",
                LaunchState.Running => "游戏运行中",
                LaunchState.Failed => "启动失败",
                LaunchState.Exited => "游戏已退出",
                _ => "就绪"
            };
        }));
    }

    private void OnLaunchExited(int code, string? crash)
    {
        Dispatcher.BeginInvoke(new Action(UpdateTitleStatus));
    }

    private void RollRandomBackground()
    {
        if (_backgroundRolled) return;
        var s = LauncherApp.I.Settings;
        if (s.BackgroundMode != "custom" || !s.RandomCustomBackground) return;
        _backgroundRolled = true;
        var picked = BackgroundService.PickRandom(s.BackgroundImage);
        if (string.IsNullOrWhiteSpace(picked)) return;
        if (string.Equals(picked, s.BackgroundImage, StringComparison.OrdinalIgnoreCase)) return;
        s.BackgroundImage = picked;
        LauncherApp.I.Save();
    }

    private void ApplyTheme()
    {
        if (!_ready) return;
        var s = LauncherApp.I.Settings;
        string? backgroundPath = null;
        if (s.BackgroundMode == "custom" && !string.IsNullOrWhiteSpace(s.BackgroundImage) &&
            s.BackgroundImage != "none" && File.Exists(s.BackgroundImage))
            backgroundPath = s.BackgroundImage;
        else if (s.BackgroundMode == "wallpaper")
            backgroundPath = WallpaperEngineService.GetCurrentWallpaper();

        var hasBackground = !string.IsNullOrWhiteSpace(backgroundPath) && File.Exists(backgroundPath);
        var light = string.Equals(s.UiThemeMode, "light", StringComparison.OrdinalIgnoreCase);
        // 浅色模式仍要保留背景图，不能让它被白底完全盖住。
        var backgroundOpacity = light && hasBackground
            ? Math.Max(s.BackgroundImageOpacity, 0.55)
            : s.BackgroundImageOpacity;
        ThemeManager.Apply(s.Accent, s.UiOpacity, hasBackground, light);
        if (string.Equals(s.BackgroundMode, "wallpaper", StringComparison.OrdinalIgnoreCase))
            _lastWallpaperPath = backgroundPath ?? "";
        if (hasBackground && BackgroundService.IsVideo(backgroundPath!))
            ApplyVideoBackground(backgroundPath!, backgroundOpacity);
        else if (hasBackground && string.Equals(Path.GetExtension(backgroundPath), ".html", StringComparison.OrdinalIgnoreCase))
            ApplyWebBackground(backgroundPath!, backgroundOpacity);
        else if (hasBackground)
            ApplyImageBackground(backgroundPath!, backgroundOpacity);
        else
            ClearBackground();
    }

    private void StartWallpaperWatcher()
    {
        try
        {
            var config = WallpaperEngineService.FindConfig();
            if (string.IsNullOrWhiteSpace(config) || !File.Exists(config)) return;
            _wallpaperWatcher = new FileSystemWatcher(Path.GetDirectoryName(config)!, Path.GetFileName(config))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            _wallpaperWatcher.Changed += (_, _) => ScheduleWallpaperRefresh();
            _wallpaperWatcher.Renamed += (_, _) => ScheduleWallpaperRefresh();
            _wallpaperWatcher.Created += (_, _) => ScheduleWallpaperRefresh();
        }
        catch (Exception ex)
        {
            Log.Warn("监听 Wallpaper Engine 配置失败：" + ex.Message);
        }
    }

    private void ScheduleWallpaperRefresh()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _wallpaperDebounce ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _wallpaperDebounce.Stop();
            _wallpaperDebounce.Tick -= WallpaperDebounce_Tick;
            _wallpaperDebounce.Tick += WallpaperDebounce_Tick;
            _wallpaperDebounce.Start();
        }));
    }

    private void WallpaperDebounce_Tick(object? sender, EventArgs e)
    {
        _wallpaperDebounce?.Stop();
        RefreshWallpaperIfChanged();
    }

    private void RefreshWallpaperIfChanged()
    {
        if (!_ready || !string.Equals(LauncherApp.I.Settings.BackgroundMode, "wallpaper", StringComparison.OrdinalIgnoreCase)) return;
        var path = WallpaperEngineService.GetCurrentWallpaper() ?? "";
        if (!string.Equals(path, _lastWallpaperPath, StringComparison.OrdinalIgnoreCase))
            ApplyTheme();
    }

    private void ApplyImageBackground(string path, double opacity)
    {
        BgVideo.Stop();
        BgVideo.Visibility = Visibility.Collapsed;
        BgVideo.Source = null;
        StopAnimatedBackgrounds();
        var s = LauncherApp.I.Settings;
        try
        {
            if (string.Equals(Path.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase))
            {
                StartGifBackground(path, opacity);
                return;
            }
            if (!string.Equals(_loadedBackgroundPath, path, StringComparison.OrdinalIgnoreCase) || _loadedBackground is null)
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                var targetWidth = Math.Max(1280, Math.Min(1920, (int)SystemParameters.WorkArea.Width));
                bmp.DecodePixelWidth = targetWidth;
                bmp.StreamSource = new MemoryStream(File.ReadAllBytes(path));
                bmp.EndInit();
                bmp.Freeze();
                BgImageBrush.ImageSource = null;
                _loadedBackground = bmp;
                _loadedBackgroundPath = path;
            }
            BgImageBrush.ImageSource = _loadedBackground;
            BgImageBorder.Visibility = Visibility.Visible;
            BgImageBorder.Opacity = opacity;
        }
        catch (Exception ex)
        {
            Log.Warn("加载背景图失败：" + ex.Message);
            BgImageBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyVideoBackground(string path, double opacity)
    {
        StopAnimatedBackgrounds();
        BgImageBrush.ImageSource = null;
        BgImageBorder.Visibility = Visibility.Collapsed;
        try
        {
            if (!string.Equals(_loadedBackgroundPath, path, StringComparison.OrdinalIgnoreCase) ||
                BgVideo.Source is null)
            {
                BgVideo.Stop();
                BgVideo.Source = new Uri(path, UriKind.Absolute);
                _loadedBackgroundPath = path;
            }
            BgVideo.Visibility = Visibility.Visible;
            BgVideo.Opacity = opacity;
            BgVideo.Play();
        }
        catch (Exception ex)
        {
            Log.Warn("加载背景视频失败：" + ex.Message);
            BgVideo.Visibility = Visibility.Collapsed;
        }
    }

    private void ClearBackground()
    {
        StopAnimatedBackgrounds();
        BgImageBrush.ImageSource = null;
        _loadedBackground = null;
        _loadedBackgroundPath = "";
        BgImageBorder.Visibility = Visibility.Collapsed;
        BgVideo.Stop();
        BgVideo.Source = null;
        BgVideo.Visibility = Visibility.Collapsed;
    }

    private void StopAnimatedBackgrounds()
    {
        _gifTimer?.Stop();
        _gifTimer = null;
        _gifFrames = null;
        _gifDelays = null;
        _gifIndex = 0;
        _webPath = "";
        try { _webRenderer?.Dispose(); } catch { }
        _webRenderer = null;
    }

    private void StartGifBackground(string path, double opacity)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frames = decoder.Frames.Cast<BitmapSource>().ToList();
            if (frames.Count == 0) return;
            foreach (var frame in frames) if (frame.CanFreeze) frame.Freeze();

            // 按 GIF 自己的每帧延迟播放（原来固定 90ms，快节奏的 GIF 会被拖慢）。
            var delays = new List<TimeSpan>(frames.Count);
            foreach (var frame in decoder.Frames)
            {
                var centi = 0;
                try
                {
                    if (frame.Metadata is BitmapMetadata meta && meta.GetQuery("/grctlext/Delay") is ushort value)
                        centi = value;
                }
                catch { }
                // 0/1（浏览器里会被当成 100ms）统一按 100ms，其余限制在 20~1000ms
                var ms = centi <= 1 ? 100 : centi * 10;
                delays.Add(TimeSpan.FromMilliseconds(Math.Clamp(ms, 20, 1000)));
            }

            // 壁纸帧率上限（省电档会继续拉长间隔）
            var minInterval = AnimationFps.WallpaperInterval(LauncherApp.I.Settings.WallpaperFrameRate);
            for (var i = 0; i < delays.Count; i++)
                if (delays[i] < minInterval) delays[i] = minInterval;

            _gifFrames = frames;
            _gifDelays = delays;
            _gifIndex = 0;
            BgImageBorder.Visibility = Visibility.Visible;
            BgImageBorder.Opacity = opacity;
            BgImageBrush.ImageSource = frames[0];
            _gifTimer = new DispatcherTimer { Interval = delays[0] };
            _gifTimer.Tick += (_, _) =>
            {
                if (_gifFrames is null || _gifFrames.Count == 0) return;
                if (UiAnimationGate.Busy) return;   // 界面动画期间先别刷帧
                _gifIndex = (_gifIndex + 1) % _gifFrames.Count;
                BgImageBrush.ImageSource = _gifFrames[_gifIndex];
                if (_gifDelays is not null && _gifTimer is not null)
                    _gifTimer.Interval = _gifDelays[Math.Min(_gifIndex, _gifDelays.Count - 1)];
            };
            _gifTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Warn("加载动态背景失败：" + ex.Message);
            BgImageBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyWebBackground(string path, double opacity)
    {
        BgVideo.Stop();
        BgVideo.Visibility = Visibility.Collapsed;
        BgVideo.Source = null;
        if (_webRenderer is not null && string.Equals(_webPath, path, StringComparison.OrdinalIgnoreCase) &&
            _webFps == LauncherApp.I.Settings.WallpaperFrameRate)
        {
            BgImageBorder.Visibility = Visibility.Visible;
            BgImageBorder.Opacity = opacity;
            return;
        }
        StopAnimatedBackgrounds();
        _webPath = path;
        _webFps = LauncherApp.I.Settings.WallpaperFrameRate;
        BgImageBorder.Visibility = Visibility.Visible;
        BgImageBorder.Opacity = opacity;
        var renderer = new WebWallpaperRenderer();
        _webRenderer = renderer;
        renderer.FrameReady += frame => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!ReferenceEquals(_webRenderer, renderer)) return;
            BgImageBrush.ImageSource = frame;
            BgImageBorder.Visibility = Visibility.Visible;
            BgImageBorder.Opacity = opacity;
        }));
        renderer.Failed += message => Dispatcher.BeginInvoke(new Action(() =>
        {
            Log.Warn("Web 壁纸不可用：" + message);
            BgImageBorder.Visibility = Visibility.Collapsed;
        }));
        _ = renderer.StartAsync(path, LauncherApp.I.Settings.WallpaperFrameRate);
    }

    private void BgVideo_MediaEnded(object sender, RoutedEventArgs e)
    {
        try
        {
            BgVideo.Position = TimeSpan.Zero;
            BgVideo.Play();
        }
        catch { }
    }

    private void BgVideo_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        Log.Warn("背景视频播放失败：" + e.ErrorException.Message);
        BgVideo.Visibility = Visibility.Collapsed;
    }

    private void UpdateTitleStatus()
    {
        if (!_ready) return;
        var app = LauncherApp.I;
        if (app.Launch.IsRunning)
        {
            TitleStatus.Text = "游戏运行中";
            return;
        }
        var java = app.Java.All.Count;
        var javaText = java > 0 ? $"Java {java} 个" : (app.JavaScanning ? "扫描 Java…" : "未发现 Java");
        TitleStatus.Text = $"就绪 · {app.Versions.Versions.Count} 个版本 · {javaText}";
    }

    public void NavigateTo(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) key = "launch";
        key = key.ToLowerInvariant();
        if (key == "launch" && _pages.TryGetValue(key, out var cached) && !HomePageMatches(cached))
            _pages.Remove(key);
        if (!_pages.TryGetValue(key, out var page))
        {
            page = CreatePage(key);
            _pages[key] = page;
        }
        if (ReferenceEquals(PageHost.Content, page))
        {
            _currentPage = key;
            SetNav(key);
            if (page is IPage same) same.OnShown();
            return;
        }
        _currentPage = key;
        PageHost.Content = page;
        SetNav(key);
        RefreshTaskBar();
        if (page is IPage p) p.OnShown();

        AnimatePageIn(page);
    }

    private static (TranslateTransform Translate, ScaleTransform Scale, RotateTransform Rotate) EnsurePageTransform(FrameworkElement page)
    {
        if (page.RenderTransform is TransformGroup group &&
            group.Children.OfType<TranslateTransform>().FirstOrDefault() is { } existingTranslate &&
            group.Children.OfType<ScaleTransform>().FirstOrDefault() is { } existingScale &&
            group.Children.OfType<RotateTransform>().FirstOrDefault() is { } existingRotate)
            return (existingTranslate, existingScale, existingRotate);

        var translate = new TranslateTransform();
        var scale = new ScaleTransform(1, 1);
        var rotate = new RotateTransform();
        var created = new TransformGroup();
        created.Children.Add(translate);
        created.Children.Add(scale);
        created.Children.Add(rotate);
        page.RenderTransform = created;
        page.RenderTransformOrigin = new Point(0.5, 0.5);
        return (translate, scale, rotate);
    }

    private void AnimatePageIn(FrameworkElement page)
    {
        var mode = LauncherApp.I.Settings.AnimationMode;
        if (mode is not ("off" or "smooth" or "default" or "fancy")) mode = "default";
        if (mode != "off") HoldAnimatedBackdrop(TimeSpan.FromMilliseconds(300));
        var (translate, scale, rotate) = EnsurePageTransform(page);
        page.BeginAnimation(OpacityProperty, null);
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        rotate.BeginAnimation(RotateTransform.AngleProperty, null);
        translate.Y = 0;
        scale.ScaleX = 1;
        scale.ScaleY = 1;
        rotate.Angle = 0;
        page.Opacity = 1;
        page.CacheMode = null;
        page.Effect = null;
        PageHost.Effect = null;

        if (mode == "off") return;

        if (mode == "smooth")
        {
            page.Opacity = 1;
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

            if (LauncherApp.I.Settings.EnableVisualEffects)
            {
                var blurMs = Math.Clamp(LauncherApp.I.Settings.BlurDelayMs, 360, 1000);
                var blur = new BlurEffect { Radius = 0 };
                PageHost.Effect = blur;
                var blurIn = new DoubleAnimation(3, 0, TimeSpan.FromMilliseconds(blurMs))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                blurIn.Completed += (_, _) =>
                {
                    if (ReferenceEquals(PageHost.Content, page))
                    {
                        PageHost.Effect = null;
                        page.CacheMode = null;
                    }
                };
                blur.BeginAnimation(BlurEffect.RadiusProperty, blurIn);
            }
            return;
        }

        if (mode == "default")
        {
            // 默认档：只做切页动画，不扫光、不加模糊，比华丽档轻一点。
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(190))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(210))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            var scaleInDefault = new DoubleAnimation(0.99, 1, TimeSpan.FromMilliseconds(210))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleInDefault);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleInDefault.Clone());
            return;
        }

        // 华丽模式：柔和的错峰缩放与上移，不使用旋转、粒子和辉光。
        page.Opacity = 1;
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        translate.Y = 0;
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        scale.ScaleX = 1;
        scale.ScaleY = 1;
        var scaleIn = new DoubleAnimation(0.995, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleIn);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleIn.Clone());
        rotate.Angle = 0;
        PlayAccentSweep();

        // 华丽模式也可以叠加高级模糊；模糊放在 PageHost 上，缩放仍作用于页面本身。
        if (LauncherApp.I.Settings.EnableVisualEffects)
        {
            var blurMs = Math.Clamp(LauncherApp.I.Settings.BlurDelayMs, 360, 1000);
            var blur = new BlurEffect { Radius = 0 };
            PageHost.Effect = blur;
            var blurIn = new DoubleAnimation(5, 0, TimeSpan.FromMilliseconds(Math.Min(300, blurMs)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            blurIn.Completed += (_, _) =>
            {
                if (ReferenceEquals(PageHost.Content, page)) PageHost.Effect = null;
            };
            blur.BeginAnimation(BlurEffect.RadiusProperty, blurIn);
        }
    }

    private void PlayAccentSweep()
    {
        if (FxSweep is null) return;
        FxSweep.BeginAnimation(OpacityProperty, null);
        FxSweep.Visibility = Visibility.Visible;
        FxSweep.Width = Math.Max(1, ActualWidth);
        if (FxSweep.RenderTransform is not TranslateTransform move)
        {
            move = new TranslateTransform(-FxSweep.Width, 0);
            FxSweep.RenderTransform = move;
        }
        move.BeginAnimation(TranslateTransform.XProperty, null);
        move.X = -FxSweep.Width;
        FxSweep.Opacity = 0.9;
        var slide = new DoubleAnimation(-FxSweep.Width, FxSweep.Width, TimeSpan.FromMilliseconds(500))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var fade = new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(500));
        fade.Completed += (_, _) => FxSweep.Visibility = Visibility.Collapsed;
        move.BeginAnimation(TranslateTransform.XProperty, slide);
        FxSweep.BeginAnimation(OpacityProperty, fade);
    }

    public void NavigateToVersions(string versionId)
    {
        if (!string.IsNullOrWhiteSpace(versionId))
        {
            LauncherApp.I.SetCurrentVersion(versionId);
            if (_pages.TryGetValue("launch", out var launchPage) && launchPage is LaunchPage lp)
            {
                var version = LauncherApp.I.Versions.Find(versionId);
                if (version is not null) lp.SelectedVersion = version;
            }
        }
        NavigateTo("versions");
        if (_pages.TryGetValue("versions", out var page) && page is VersionsPage vp)
            vp.SelectVersion(versionId);
        BringToFront();
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        // 从模态对话框返回时，Windows 有时不会自动把 Owner 提到前台。
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void LaunchVersion(string versionId)
    {
        var version = LauncherApp.I.Versions.Find(versionId);
        if (version is null) return;
        NavigateTo("launch");
        if (_pages.TryGetValue("launch", out var page))
        {
            if (page is LaunchPage lp)
            {
                lp.SelectedVersion = version;
                LauncherApp.I.SetCurrentVersion(version.Id);
                _ = lp.LaunchSelectedAsync(version);
            }
        }
    }

    private static bool HomePageMatches(UserControl page)
    {
        var modern = string.Equals(LauncherApp.I.Settings.HomeLayout, "modern", StringComparison.OrdinalIgnoreCase);
        return modern ? page is ModernHomePage : page is LaunchPage;
    }

    private UserControl CreatePage(string key)
    {
        return key switch
        {
            "launch" => string.Equals(LauncherApp.I.Settings.HomeLayout, "modern", StringComparison.OrdinalIgnoreCase)
                ? new ModernHomePage() : new LaunchPage(),
            "download" => new DownloadPage(),
            "versions" => new VersionsPage(),
            "multiplayer" => new MultiplayerPage(),
            "sync" => new SyncPage(),
            "settings" => new SettingsPage(),
            "error" => new ErrorPage(),
            "more" => new MorePage(),
            _ => new LaunchPage()
        };
    }

    private void SetNav(string key)
    {
        NavLaunch.IsChecked = key == "launch";
        NavDownload.IsChecked = key == "download";
        NavVersions.IsChecked = key == "versions";
        NavMultiplayer.IsChecked = key == "multiplayer";
        NavSync.IsChecked = key == "sync";
        NavSettings.IsChecked = key == "settings";
        NavError.IsChecked = key == "error";
        NavMore.IsChecked = key == "more";
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton rb) return;
        if (rb.Tag is string key && key != _currentPage) NavigateTo(key);
    }

    private void NavRail_MouseEnter(object sender, MouseEventArgs e) => SetNavExpanded(true);

    private void NavRail_MouseLeave(object sender, MouseEventArgs e) => SetNavExpanded(false);

    /// <summary>窗口太矮时把导航项压紧一点，避免底部的「更多」和版本号被裁掉。</summary>
    private void UpdateNavDensity()
    {
        if (NavRail is null) return;
        var available = NavRail.ActualHeight > 0 ? NavRail.ActualHeight : Math.Max(0, Height - 52);
        if (available < 200) return;

        // 常规：8 项 × (56 + 上下 4) ≈ 512，加顶部 12 和版本号，约需 558
        var compact = available < 558;
        if (compact == _navCompact && _navDensityApplied) return;
        _navCompact = compact;
        _navDensityApplied = true;

        // 模板上下各留 7px 内边距，图标 18 + 间距 4 + 文字 ≈ 36，所以最矮也要 50
        var height = compact ? 50.0 : 56.0;
        var margin = compact ? new Thickness(0, 2, 0, 2) : new Thickness(0, 4, 0, 4);
        foreach (var item in new[] { NavLaunch, NavSettings, NavDownload, NavVersions, NavMultiplayer, NavSync, NavError, NavMore })
        {
            item.Height = height;
            item.Margin = margin;
        }
    }

    /// <summary>导航栏默认只显示图标，鼠标移上去展开成原来的样子。</summary>
    private void SetNavExpanded(bool expanded)
    {
        if (_navExpanded == expanded) return;
        _navExpanded = expanded;

        var labels = expanded ? Visibility.Visible : Visibility.Collapsed;

        // 默认只保留切页动画；边栏收缩这类额外动画要单独打开
        if (!LauncherApp.I.Settings.EnableExtraAnimations)
        {
            ApplyRailVisual(expanded);
            NavLaunchLabel.Visibility = labels;
            NavSettingsLabel.Visibility = labels;
            NavDownloadLabel.Visibility = labels;
            NavVersionsLabel.Visibility = labels;
            NavMultiplayerLabel.Visibility = labels;
            NavSyncLabel.Visibility = labels;
            NavErrorLabel.Visibility = labels;
            NavMoreLabel.Visibility = labels;
            return;
        }

        var mode = LauncherApp.I.Settings.AnimationMode;

        // WPF 动画时钟锁在 ~60fps，位移型动画在全长 38px 时会看出阶梯。
        // 流畅档改成"宽度瞬切 + 文字淡入"，没有位移就没有阶梯感；华丽档保留滑动。
        if (mode == "smooth")
        {
            ApplyRailVisual(expanded);
            var labelList = new[] { NavLaunchLabel, NavSettingsLabel, NavDownloadLabel, NavVersionsLabel,
                                    NavMultiplayerLabel, NavSyncLabel, NavErrorLabel, NavMoreLabel };
            foreach (var label in labelList)
            {
                label.Visibility = labels;
                label.BeginAnimation(OpacityProperty, null);
                if (expanded)
                {
                    label.Opacity = 0;
                    label.BeginAnimation(OpacityProperty,
                        new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110))
                        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                }
                else label.Opacity = 1;
            }
            return;
        }

        NavLaunchLabel.Visibility = labels;
        NavSettingsLabel.Visibility = labels;
        NavDownloadLabel.Visibility = labels;
        NavVersionsLabel.Visibility = labels;
        NavMultiplayerLabel.Visibility = labels;
        NavSyncLabel.Visibility = labels;
        NavErrorLabel.Visibility = labels;
        NavMoreLabel.Visibility = labels;

        var duration = mode == "off" ? TimeSpan.Zero : TimeSpan.FromMilliseconds(150);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        // 只动裁剪矩形和位移，布局宽度恒定为 56 → 不触发页面重排
        var clipTo = new Rect(0, 0, expanded ? 94.0 : 56.0, 4000);
        var shiftTo = expanded ? 0.0 : -19.0;
        NavRailClip.BeginAnimation(RectangleGeometry.RectProperty,
            new RectAnimation(clipTo, duration) { EasingFunction = ease });
        NavRailShift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(shiftTo, duration) { EasingFunction = ease });

        // 动画期间让动态壁纸暂停抓帧，别和它抢帧
        if (duration > TimeSpan.Zero) HoldAnimatedBackdrop(duration);
    }

    /// <summary>直接落到目标状态（不做补间）。</summary>
    private void ApplyRailVisual(bool expanded)
    {
        NavRailClip.BeginAnimation(RectangleGeometry.RectProperty, null);
        NavRailShift.BeginAnimation(TranslateTransform.XProperty, null);
        NavRailClip.Rect = new Rect(0, 0, expanded ? 94.0 : 56.0, 4000);
        NavRailShift.X = expanded ? 0.0 : -19.0;
    }

    /// <summary>界面动画期间暂停动态壁纸/GIF，动画结束后恢复。</summary>
    private void HoldAnimatedBackdrop(TimeSpan duration)
    {
        UiAnimationGate.Enter();
        var timer = new DispatcherTimer { Interval = duration + TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            UiAnimationGate.Exit();
        };
        timer.Start();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null) return;
        if (FindAncestor<TextBox>(e.OriginalSource as DependencyObject) is not null) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (_isMaximized) return;
        try { DragMove(); } catch { }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        if (!_isMaximized)
        {
            _restoreBounds = new Rect(Left, Top, Width, Height);
            var wa = SystemParameters.WorkArea;
            Left = wa.Left;
            Top = wa.Top;
            Width = wa.Width;
            Height = wa.Height;
            _isMaximized = true;
        }
        else
        {
            var wa = SystemParameters.WorkArea;
            Width = Math.Max(MinWidth, Math.Min(_restoreBounds.Width, wa.Width));
            Height = Math.Max(MinHeight, Math.Min(_restoreBounds.Height, wa.Height));
            Left = Math.Clamp(_restoreBounds.Left, wa.Left, Math.Max(wa.Left, wa.Right - Width));
            Top = Math.Clamp(_restoreBounds.Top, wa.Top, Math.Max(wa.Top, wa.Bottom - Height));
            _isMaximized = false;
        }
        UpdateMaximizeVisuals();
    }

    private void UpdateMaximizeVisuals()
    {
        var radius = _isMaximized ? new CornerRadius(0) : new CornerRadius(16);
        Frame.CornerRadius = radius;
        BgTint.CornerRadius = radius;
        BgImageBorder.CornerRadius = radius;
        MaximizeIcon.Data = (Geometry)Application.Current.Resources[_isMaximized ? "IconRestore" : "IconMaximize"];
        var vis = _isMaximized ? Visibility.Collapsed : Visibility.Visible;
        ThumbLeft.Visibility = vis;
        ThumbRight.Visibility = vis;
        ThumbTop.Visibility = vis;
        ThumbBottom.Visibility = vis;
        ThumbTL.Visibility = vis;
        ThumbTR.Visibility = vis;
        ThumbBL.Visibility = vis;
        ThumbBR.Visibility = vis;
    }

    private void Resize_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_isMaximized || sender is not Thumb { Tag: string dir }) return;
        var minW = MinWidth;
        var minH = MinHeight;
        var dx = e.HorizontalChange;
        var dy = e.VerticalChange;
        if (dir.Contains('L'))
        {
            var newWidth = Width - dx;
            if (newWidth >= minW) { Width = newWidth; Left += dx; }
        }
        if (dir.Contains('R'))
        {
            var newWidth = Width + dx;
            if (newWidth >= minW) Width = newWidth;
        }
        if (dir.Contains('T'))
        {
            var newHeight = Height - dy;
            if (newHeight >= minH) { Height = newHeight; Top += dy; }
        }
        if (dir.Contains('B'))
        {
            var newHeight = Height + dy;
            if (newHeight >= minH) Height = newHeight;
        }
    }

    private void OpacityButton_Click(object sender, RoutedEventArgs e)
    {
        var s = LauncherApp.I.Settings;
        _updatingSliders = true;
        OpacitySlider.Value = Math.Clamp(s.UiOpacity * 100, 30, 100);
        BgOpacitySlider.Value = Math.Clamp(s.BackgroundImageOpacity * 100, 0, 100);
        _updatingSliders = false;
        OpacityValue.Text = $"{s.UiOpacity * 100:0}%";
        OpacityPopup.IsOpen = !OpacityPopup.IsOpen;
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _updatingSliders) return;
        var s = LauncherApp.I.Settings;
        s.UiOpacity = Math.Clamp(e.NewValue / 100.0, 0.3, 1.0);
        OpacityValue.Text = $"{e.NewValue:0}%";
        ApplyTheme();
        LauncherApp.I.SaveDebounced();
    }

    private void BgOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _updatingSliders) return;
        var s = LauncherApp.I.Settings;
        s.BackgroundImageOpacity = Math.Clamp(e.NewValue / 100.0, 0, 1);
        BgImageBorder.Opacity = s.BackgroundImageOpacity;
        LauncherApp.I.SaveDebounced();
    }

    /// <summary>右上角矩形通知，卡片下方带倒计时滑条；同屏最多 4 条，新的在最上面。</summary>
    public void ShowToast(string title, string message)
    {
        Dispatcher.BeginInvoke(new Action(() => AddToast(title, message)));
    }

    private void AddToast(string title, string message)
    {
        // 同屏最多 4 条，超出的排队；每关掉一条就补上一条，直到队列空。
        if (ToastHost.Items.Count >= 4)
        {
            _toastQueue.Enqueue((title, message));
            UpdateToastMore();
            return;
        }
        PushToast(title, message, newest: true);
    }

    private void PushToast(string title, string message, bool newest)
    {
        var mode = LauncherApp.I.Settings.EnableExtraAnimations
            ? LauncherApp.I.Settings.AnimationMode
            : "off";
        var card = new UI.Controls.ToastCard(title, message, TimeSpan.FromSeconds(4.2), mode)
        {
            Margin = new Thickness(0, 0, 0, 10)
        };
        card.Closed += closed =>
        {
            ToastHost.Items.Remove(closed);
            DrainToastQueue();
        };
        if (newest) ToastHost.Items.Insert(0, card);
        else ToastHost.Items.Add(card);
    }

    private void DrainToastQueue()
    {
        while (ToastHost.Items.Count < 4 && _toastQueue.Count > 0)
        {
            var (title, message) = _toastQueue.Dequeue();
            PushToast(title, message, newest: false);
        }
        UpdateToastMore();
    }

    private void UpdateToastMore()
    {
        ToastMoreText.Text = "+" + _toastQueue.Count;
        ToastMore.Visibility = _toastQueue.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void TaskBar_Click(object sender, MouseButtonEventArgs e) => TaskListWindow.ShowSingle(this);

    private void TickTasks()
    {
        // 进度条 10Hz 刷新，时间文本 1Hz 刷新。
        if (++_taskTick % 10 == 0)
            foreach (var task in TaskCenter.Tasks.Take(4)) task.RefreshClock();
        RefreshTaskBar();
    }

    /// <summary>窗口底部下载任务条：有进行中的任务就出现（所有页面通用），完成后还保留几秒。</summary>
    private void RefreshTaskBar()
    {
        if (TaskBar is null) return;
        var tasks = TaskCenter.Tasks;
        if (!TaskCenter.HasRecentActivity || tasks.Count == 0)
        {
            TaskBar.Visibility = Visibility.Collapsed;
            return;
        }

        TaskBar.Visibility = Visibility.Visible;
        var current = TaskCenter.Current;
        if (current is not null)
        {
            var running = TaskCenter.RunningCount;
            SetText(TaskBarTitle, running > 1 ? $"下载任务 ({running})" : "下载任务");
            SetText(TaskBarDetail, current.Title + " · " + current.DetailLine + (DownloadGate.IsPaused ? " · 已暂停" : ""));
            SetText(TaskBarPercent, current.PercentText);
            SetBarValue(current.BarValue);
            return;
        }

        // 刚结束：显示最后一条的状态一会儿，再收起。
        var last = tasks[0];
        SetText(TaskBarTitle, "下载任务");
        SetText(TaskBarDetail, last.Title + " · " + last.StateText);
        SetText(TaskBarPercent, last.PercentText);
        SetBarValue(last.BarValue);
    }

    private static void SetText(TextBlock target, string text)
    {
        if (!string.Equals(target.Text, text, StringComparison.Ordinal)) target.Text = text;
    }

    /// <summary>把进度条平滑推到目标值：短动画补间，避免离散汇报造成的“一顿一顿”。</summary>
    private void SetBarValue(double target)
    {
        target = Math.Clamp(target, 0, 100);
        var from = TaskBarProgress.Value;
        if (Math.Abs(target - from) < 0.05)
        {
            TaskBarProgress.Value = target;
            return;
        }

        // 先落基值，再用 Stop 填充的补间覆盖：动画结束后自然停在目标值，也不会回弹。
        TaskBarProgress.Value = target;
        if (LauncherApp.I.Settings.AnimationMode == "off")
        {
            TaskBarProgress.BeginAnimation(RangeBase.ValueProperty, null);
            return;
        }

        TaskBarProgress.BeginAnimation(RangeBase.ValueProperty,
            new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
    }

    /// <summary>
    /// 关闭窗口透明：AllowsTransparency 会让 WPF 用分层窗口做软件合成，动画容易发涩。
    /// 换成普通窗口 + WindowChrome 后走硬件合成，代价是没有圆角和半透明窗口。
    /// 必须在 Show() 之前调用。
    /// </summary>
    public void ApplyPerformanceMode()
    {
        AllowsTransparency = false;
        WindowStyle = WindowStyle.None;
        Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0C, 0x0D));
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(6),
            CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0),
            UseAeroCaptionButtons = false
        });
        Frame.CornerRadius = new CornerRadius(0);
    }

    /// <summary>调试用：重播当前页面的切换动画。</summary>
    public void ReplayPageAnimation()
    {
        if (PageHost.Content is FrameworkElement page) AnimatePageIn(page);
    }

    public void CloseForGame()
    {
        _closeForGame = true;
        SaveBounds();
        Hide();
        Application.Current.Shutdown();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closeForGame) return;
        var app = LauncherApp.I;
        if (app.Launch.State is LaunchState.Preparing or LaunchState.Downloading or LaunchState.Starting)
        {
            if (!MessageDialog.Show(this, "正在启动", "游戏仍在准备启动，现在退出会中断启动\n确定要退出吗？",
                    "退出", "继续等待", danger: true))
            {
                e.Cancel = true;
                return;
            }
            app.Launch.Cancel();
        }
        else if (app.Launch.IsRunning)
        {
            if (!MessageDialog.Show(this, "游戏正在运行", "关闭启动器不会结束 Minecraft 进程，游戏会继续运行\n确定关闭启动器吗？",
                    "关闭启动器", "取消"))
            {
                e.Cancel = true;
                return;
            }
        }
        SaveBounds();
    }

    private void SaveBounds()
    {
        try
        {
            var s = LauncherApp.I.Settings;
            var work = SystemParameters.WorkArea;
            var saveWidth = _isMaximized ? _restoreBounds.Width : Width;
            var saveHeight = _isMaximized ? _restoreBounds.Height : Height;
            s.WindowWidth = (int)Math.Max(MinWidth, Math.Min(saveWidth, work.Width));
            s.WindowHeight = (int)Math.Max(MinHeight, Math.Min(saveHeight, work.Height));
            s.Maximized = _isMaximized;
            LauncherApp.I.Save();
        }
        catch { }
    }

    private CancellationTokenSource? _dropCts;
    private bool _dropInstalling;

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_dropInstalling || !e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        var supported = files is not null && files.Any(f =>
            f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || ArchiveHelper.IsSupported(f) || IsBedrockPackage(f));
        e.Effects = supported ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private static bool IsBedrockPackage(string path)
        => path.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase)
           || path.EndsWith(".mcaddon", StringComparison.OrdinalIgnoreCase)
           || path.EndsWith(".mcworld", StringComparison.OrdinalIgnoreCase);

    private static (string Kind, string Label) InspectDropFile(string path)
    {
        if (path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            return ("mod", "Mod");
        if (IsBedrockPackage(path))
            return ("bedrock", "基岩版包");
        if (!ArchiveHelper.IsSupported(path))
            return ("unknown", "");

        try
        {
            var entries = ArchiveHelper.ListEntries(path);
            if (entries.Count == 0) return ("unknown", "");

            bool HasFile(string name) => entries.Any(e =>
                string.Equals(e, name, StringComparison.OrdinalIgnoreCase) ||
                e.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase));
            bool HasShaders() => entries.Any(e =>
                e.StartsWith("shaders/", StringComparison.OrdinalIgnoreCase) ||
                e.Contains("/shaders/", StringComparison.OrdinalIgnoreCase));

            if (HasFile("manifest.json") || HasFile("modrinth.index.json")) return ("modpack", "整合包");
            if (HasFile("level.dat")) return ("save", "存档");
            if (HasFile("pack.mcmeta")) return ("resourcepack", "资源包");
            if (HasShaders()) return ("shader", "光影");
        }
        catch (Exception ex) { Log.Warn("识别拖入文件失败：" + ex.Message); }
        return ("unknown", "");
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_dropInstalling || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files is null) return;

        var items = files.Where(File.Exists)
            .Select(f => (Path: f, Kind: InspectDropFile(f)))
            .ToList();
        var recognized = items.Where(x => x.Kind.Kind != "unknown").ToList();
        var bedrock = recognized.Where(x => x.Kind.Kind == "bedrock").ToList();
        recognized = recognized.Where(x => x.Kind.Kind != "bedrock").ToList();

        if (bedrock.Count > 0)
        {
            MessageDialog.Show(this, "这是基岩版的东西",
                "拖进来的有：\n" + string.Join("\n", bedrock.Select(x => Path.GetFileName(x.Path))) +
                "\n\n这些是基岩版（手机/主机版）的资源包或存档，Java 版 Minecraft 装不了。", "知道了", info: true);
        }

        if (recognized.Count == 0) return;

        VersionInfo? target = null;
        if (_pages.TryGetValue("launch", out var page) && page is LaunchPage launch)
            target = launch.SelectedVersion;
        target ??= LauncherApp.I.CurrentVersion;

        var needTarget = recognized.Any(x => x.Kind.Kind is not ("modpack" or "bedrock"));
        if (needTarget && target is null)
        {
            MessageDialog.Show(this, "先选个版本", "主页先挑一个版本，不然不知道装到哪儿。", "知道了", info: true);
            return;
        }

        var summary = string.Join("\n", recognized
            .GroupBy(x => x.Kind.Label)
            .Select(g => $"{g.Key} × {g.Count()}"));
        var where = target is null ? "" : $"\n\n装到实例「{target.DisplayName}」里。";
        if (!MessageDialog.Show(this, "拖了点东西进来",
                summary + where + "\n\n开装吗？", "装吧", "算了"))
            return;

        _dropInstalling = true;
        _dropCts = new CancellationTokenSource();
        try
        {
            var small = recognized.Where(x => x.Kind.Kind != "modpack").ToList();
            foreach (var item in small)
                InstallDroppedSmallFile(item.Path, item.Kind.Kind, target!);
            if (small.Count > 0)
                LauncherApp.I.Notify("装好了", $"{small.Count} 个文件都丢进实例「{target!.DisplayName}」了。");

            foreach (var item in recognized.Where(x => x.Kind.Kind == "modpack"))
                await InstallDroppedModpackAsync(item.Path);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "拖入文件安装失败");
            MessageDialog.Show(this, "装失败了", ex.Message, "知道了", info: true, danger: true);
        }
        finally
        {
            _dropInstalling = false;
            _dropCts?.Dispose();
            _dropCts = null;
            DropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void InstallDroppedSmallFile(string path, string kind, VersionInfo target)
    {
        var app = LauncherApp.I;
        var instance = InstanceStore.Load(target.Id);
        var gameDir = app.Versions.GetGameDir(target.Id, instance, app.Settings.VersionIsolation);
        var fileName = Path.GetFileName(path);

        switch (kind)
        {
            case "mod":
            {
                var dir = Path.Combine(gameDir, "mods");
                Directory.CreateDirectory(dir);
                File.Copy(path, Path.Combine(dir, fileName), true);
                break;
            }
            case "resourcepack":
            {
                var dir = Path.Combine(gameDir, "resourcepacks");
                Directory.CreateDirectory(dir);
                var prefix = ArchiveHelper.FindFilePrefix(path, "pack.mcmeta");
                if ((prefix is null || prefix.Length == 0) &&
                    !path.EndsWith(".rar", StringComparison.OrdinalIgnoreCase))
                    File.Copy(path, Path.Combine(dir, fileName), true);
                else
                    ArchiveHelper.ExtractUnderPrefix(path, Path.Combine(dir, Path.GetFileNameWithoutExtension(path)), prefix ?? "");
                break;
            }
            case "shader":
            {
                var dir = Path.Combine(gameDir, "shaderpacks");
                Directory.CreateDirectory(dir);
                var prefix = ArchiveHelper.FindShadersPrefix(path);
                if ((prefix is null || prefix.Length == 0) &&
                    !path.EndsWith(".rar", StringComparison.OrdinalIgnoreCase))
                    File.Copy(path, Path.Combine(dir, fileName), true);
                else
                    ArchiveHelper.ExtractUnderPrefix(path, Path.Combine(dir, Path.GetFileNameWithoutExtension(path)), prefix ?? "");
                break;
            }
            case "save":
            {
                var dir = Path.Combine(gameDir, "saves");
                Directory.CreateDirectory(dir);
                var prefix = ArchiveHelper.FindFilePrefix(path, "level.dat") ?? "";
                var folderName = prefix.Length > 0
                    ? prefix.TrimEnd('/').Split('/')[^1]
                    : Path.GetFileNameWithoutExtension(path);
                ArchiveHelper.ExtractUnderPrefix(path, Path.Combine(dir, folderName), prefix);
                break;
            }
        }

        Log.Info($"拖入安装：{kind} {fileName} -> {target.Id}");
        LauncherApp.I.ReloadVersions();
    }

    private async Task InstallDroppedModpackAsync(string archive)
    {
        var name = Path.GetFileNameWithoutExtension(archive);
        using var task = TaskCenter.Begin("安装整合包 " + name, _dropCts);
        DropOverlay.Visibility = Visibility.Visible;
        DropProgress.IsIndeterminate = true;
        DropProgress.Value = 0;
        DropStatusText.Text = "正在识别整合包格式…";
        DropCancelButton.IsEnabled = true;

        var progress = new Progress<DownloadProgress>(p =>
        {
            task.Report(p);
            DropStatusText.Text = string.IsNullOrWhiteSpace(p.Detail) ? p.Stage : $"{p.Stage} · {p.Detail}";
            if (p.Fraction is double fraction)
            {
                DropProgress.IsIndeterminate = false;
                DropProgress.Value = fraction * 100;
            }
            else
            {
                DropProgress.IsIndeterminate = true;
            }
        });

        try
        {
            var result = await LocalModpackService.InstallAsync(archive, name, progress, _dropCts!.Token);
            LauncherApp.I.ReloadVersions();
            task.Done();
            NavigateToVersions(result.Id);
            MessageDialog.Show(this, "整合包安装完成",
                $"「{result.Name}」已安装\n\n共处理 {result.Files} 个文件，版本已自动创建", "知道了", info: true);
        }
        catch (OperationCanceledException)
        {
            task.Cancelled();
            MessageDialog.Show(this, "已取消", "整合包安装已取消，已下载的文件会保留", "知道了", info: true);
        }
        catch (Exception ex)
        {
            task.Fail(ex.Message);
            Log.Error(ex, "拖入整合包安装失败");
            MessageDialog.Show(this, "整合包安装失败", ex.Message, "关闭", info: true, danger: true);
        }
    }
    private void InstallDroppedMods(List<string> mods)
    {
        VersionInfo? target = null;
        if (_pages.TryGetValue("launch", out var page) && page is LaunchPage launch)
            target = launch.SelectedVersion;
        target ??= LauncherApp.I.CurrentVersion;
        if (target is null)
        {
            MessageDialog.Show(this, "安装 Mod", "现在没有可用版本，先装个 Minecraft", "知道了");
            return;
        }

        var dir = LauncherApp.I.Versions.GetModsDir(target.Id, InstanceStore.Load(target.Id),
            LauncherApp.I.Settings.VersionIsolation);
        Directory.CreateDirectory(dir);
        var conflicts = mods.Where(f => File.Exists(Path.Combine(dir, Path.GetFileName(f)))).ToList();
        var message = $"将把 {mods.Count} 个 Mod 安装到实例「{target.DisplayName}」";
        if (conflicts.Count > 0) message += $"\n\n其中 {conflicts.Count} 个文件已存在，将继续并覆盖";
        if (!MessageDialog.Show(this, "安装 Mod", message + "\n\n继续吗？", "安装", "取消")) return;

        try
        {
            foreach (var file in mods)
                File.Copy(file, Path.Combine(dir, Path.GetFileName(file)), true);
            LauncherApp.I.Notify("Mod 已安装", $"{mods.Count} 个文件 → {target.DisplayName}");
            if (_pages.TryGetValue("versions", out var vp) && vp is VersionsPage versions)
                versions.RefreshState();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "拖入 Mod 安装失败");
            MessageDialog.Show(this, "安装 Mod 失败", ex.Message, "关闭", danger: true);
        }
    }

    private void DropCancel_Click(object sender, RoutedEventArgs e)
    {
        try { _dropCts?.Cancel(); } catch { }
        DropStatusText.Text = "正在取消…";
        DropCancelButton.IsEnabled = false;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5 && _currentPage == "versions")
        {
            LauncherApp.I.ReloadVersions();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter && _currentPage == "launch")
        {
            if (Keyboard.FocusedElement is TextBox or ComboBox) return;
            if (_pages.TryGetValue("launch", out var page))
            {
                if (page is LaunchPage lp)
                {
                    _ = lp.LaunchSelectedAsync(lp.SelectedVersion);
                    e.Handled = true;
                }
                else if (page is ModernHomePage mp)
                {
                    mp.LaunchSelected();
                    e.Handled = true;
                }
            }
        }
        if (e.Key == Key.Escape) OpacityPopup.IsOpen = false;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T matched) return matched;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
