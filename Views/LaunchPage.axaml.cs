using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class LaunchPage : UserControl, INotifyPropertyChanged
{
    private bool _loaded;
    private VersionInfo? _selected;
    private string _instanceTitle = "未选择实例";
    private string _instanceSub = "选择一个版本后即可启动";
    private string _meta = "";
    private string _accountName = "Player";
    private string _accountSub = "离线账号";
    private string _accountInitial = "P";
    private string _status = "";
    private string _javaLabel = "";
    private DispatcherTimer? _javaTimer;

    public LaunchPage()
    {
        InitializeComponent();
        DataContext = this;
        Loaded += async (_, _) => await LoadAsync();
    }

    public ObservableCollection<VersionInfo> Versions { get; } = new();

    public VersionInfo? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            OnPropertyChanged();
            UpdateInfo();
            if (value is not null && LauncherApp.I.Initialized)
            {
                LauncherApp.I.Settings.LastVersion = value.Id;
                LauncherApp.I.SaveDebounced();
            }
        }
    }

    public string InstanceTitle { get => _instanceTitle; private set => Set(ref _instanceTitle, value); }
    public string InstanceSub { get => _instanceSub; private set => Set(ref _instanceSub, value); }
    public string Meta { get => _meta; private set => Set(ref _meta, value); }
    public string AccountName { get => _accountName; private set => Set(ref _accountName, value); }
    public string AccountSub { get => _accountSub; private set => Set(ref _accountSub, value); }
    public string AccountInitial { get => _accountInitial; private set => Set(ref _accountInitial, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string JavaLabel { get => _javaLabel; private set => Set(ref _javaLabel, value); }

    private async Task LoadAsync()
    {
        if (_loaded) return;
        _loaded = true;

        var app = LauncherApp.I;
        try
        {
            Status = "正在读取实例…";
            if (!app.Initialized) await app.InitializeAsync();
        }
        catch (Exception ex)
        {
            Status = "初始化失败：" + ex.Message;
            return;
        }

        Versions.Clear();
        foreach (var version in app.Versions.Versions) Versions.Add(version);
        Selected = Versions.FirstOrDefault(v => v.Id == app.Settings.LastVersion) ?? Versions.FirstOrDefault();

        AccountName = string.IsNullOrWhiteSpace(app.Settings.Account.Name) ? "Player" : app.Settings.Account.Name;
        AccountSub = app.Settings.Account.Type switch
        {
            "microsoft" => "Microsoft 正版",
            "yggdrasil" => "外置登录",
            "nide" => "统一通行证",
            _ => "离线账号"
        };
        AccountInitial = AccountName.Length > 0 ? AccountName[..1].ToUpperInvariant() : "P";

        app.Launch.ProgressChanged += OnProgress;
        Status = Versions.Count == 0 ? "还没有安装任何版本" : "就绪";

        StartJavaPolling();
    }

    private void UpdateInfo()
    {
        if (_selected is null)
        {
            InstanceTitle = "未选择实例";
            InstanceSub = "选择一个版本后即可启动";
            Meta = "";
            return;
        }

        var version = _selected;
        InstanceTitle = string.IsNullOrWhiteSpace(version.DisplayName) ? version.Id : version.DisplayName;
        InstanceSub = version.SubLine;
        var memory = LauncherApp.I.Initialized ? LauncherApp.I.Settings.MemoryMb : 0;
        Meta = $"{version.MinecraftVersion} · {version.LoaderName} · {version.ModCount} 个 Mod" +
               (memory > 0 ? $" · 分配 {memory} MB" : "");
    }

    private void StartJavaPolling()
    {
        _javaTimer?.Stop();
        _javaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        var ticks = 0;
        _javaTimer.Tick += (_, _) =>
        {
            ticks++;
            var javas = LauncherApp.I.Java.All;
            if (javas.Count > 0 || ticks > 8 || !LauncherApp.I.JavaScanning)
            {
                _javaTimer?.Stop();
            }
            JavaLabel = javas.Count > 0
                ? $"Java {javas.Max(j => j.Major)} × {javas.Count}"
                : (LauncherApp.I.JavaScanning ? "扫描 Java…" : "未找到 Java");
        };
        _javaTimer.Start();
    }

    private void OnProgress(LaunchProgress progress)
        => Dispatcher.UIThread.Post(() => Status = string.IsNullOrEmpty(progress.Stage) ? progress.State.ToString() : progress.Stage);

    private async void SwitchSkin_Click(object? sender, RoutedEventArgs e)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        var changed = await Dialogs.SkinDialog.ShowAsync(owner);
        if (changed) Status = "已应用皮肤：" + LauncherApp.I.Skins.ActiveSkinName;
    }

    private async void SwitchCape_Click(object? sender, RoutedEventArgs e)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        var account = LauncherApp.I.Settings.Account;
        if (string.IsNullOrWhiteSpace(account.CapeUrl))
        {
            await Dialogs.MessageDialog.InfoAsync(owner, "没有披风",
                "当前账号没有可用的披风。Microsoft 账号的披风会随登录同步，离线账号没有披风。");
            return;
        }

        var enable = !account.CapeEnabled;
        account.CapeEnabled = enable;
        LauncherApp.I.Save();
        Status = enable ? "已启用披风" : "已关闭披风";
    }

    private async void Launch_Click(object? sender, RoutedEventArgs e)
    {
        var app = LauncherApp.I;
        if (_selected is null)
        {
            Status = "没有可启动的实例";
            return;
        }

        var version = _selected;
        Status = "正在检查运行环境…";
        try
        {
            await app.EnsureJavaAsync();
            var java = app.Java.All.FirstOrDefault(j => j.Major >= version.JavaMajor && version.JavaMajor > 0)
                       ?? app.Java.All.FirstOrDefault();
            if (java is null)
            {
                Status = "没有找到可用的 Java";
                return;
            }

            var resolved = app.Versions.Resolve(version.Id);
            if (resolved is null)
            {
                Status = "版本文件不完整，无法解析";
                return;
            }

            var instance = app.Versions.GetInstance(version.Id);
            var gameDir = app.Versions.GetGameDir(version.Id, instance, app.Settings.VersionIsolation);
            Directory.CreateDirectory(gameDir);

            var memory = instance.MemoryMb ?? app.Settings.MemoryMb;
            var options = new LaunchOptions
            {
                Version = version,
                Resolved = resolved,
                Instance = instance,
                Account = app.Settings.Account,
                MinecraftDir = app.MinecraftDir,
                GameDir = gameDir,
                NativesDir = app.Versions.GetNativesDir(version.Id),
                JavaPath = java.Path,
                MemoryMb = memory,
                Width = instance.Width > 0 ? instance.Width : 854,
                Height = instance.Height > 0 ? instance.Height : 480,
                Fullscreen = instance.Fullscreen,
                OptimizeJvm = instance.OptimizeJvm ?? app.Settings.OptimizeJvm,
                ExtraJvmArgs = instance.JvmArgs,
                ExtraGameArgs = instance.GameArgs,
                GameWindowTitle = app.Settings.GameWindowTitle,
                CustomInfo = app.Settings.CustomInfo,
                ProcessPriority = app.Settings.ProcessPriority,
                IpProtocol = app.Settings.IpProtocol,
                LauncherName = "Vermilune",
                LauncherVersion = UpdateService.CurrentVersion
            };

            await app.Launch.LaunchAsync(options, CancellationToken.None);
            app.Settings.LastVersion = version.Id;
            app.Save();
            Status = "游戏已启动";
        }
        catch (Exception ex)
        {
            Status = "启动失败：" + ex.Message;
            Log.Error(ex, "Avalonia 启动失败");
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }
}
