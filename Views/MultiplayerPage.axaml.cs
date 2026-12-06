using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class MultiplayerPage : UserControl
{
    private readonly List<string> _log = new();
    private CancellationTokenSource? _cts;

    public MultiplayerPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Load();
        Unloaded += (_, _) => Detach();
    }

    private MinecraftServerService Server => LauncherApp.I.Server;

    private void Load()
    {
        var settings = LauncherApp.I.Settings;
        PortBox.Text = settings.ServerPort.ToString();
        MemoryBox.Text = settings.ServerMemoryMb.ToString();

        IReadOnlyList<VersionInfo> versions = LauncherApp.I.Initialized
            ? LauncherApp.I.Versions.Versions
            : Array.Empty<VersionInfo>();
        VersionBox.ItemsSource = versions
            .Select(v => new ServerTarget(v))
            .ToList();
        VersionBox.SelectedIndex = versions.Count > 0 ? 0 : -1;

        Detach();
        Server.LogReceived += OnLog;
        Server.Ready += OnReady;
        StatusText.Text = Server.IsRunning ? "服务器已经在跑。" : "还没开服。";
    }

    private void Detach()
    {
        try
        {
            Server.LogReceived -= OnLog;
            Server.Ready -= OnReady;
        }
        catch { }
    }

    private void OnLog(string line) => Dispatcher.UIThread.Post(() => Append(line));

    private void OnReady() => Dispatcher.UIThread.Post(() =>
    {
        StatusText.Text = $"开好了 · 本地 {Server.LocalAddress ?? "?"}" +
                          (string.IsNullOrEmpty(Server.PublicAddress) ? "" : $" · 公网 {Server.PublicAddress}");
    });

    private void Append(string line)
    {
        _log.Add(line);
        if (_log.Count > 400) _log.RemoveRange(0, _log.Count - 400);
        LogText.Text = string.Join(Environment.NewLine, _log);
    }

    private async void Start_Click(object? sender, RoutedEventArgs e)
    {
        if (VersionBox.SelectedItem is not ServerTarget target)
        {
            StatusText.Text = "先挑个实例。";
            return;
        }

        if (!int.TryParse(PortBox.Text?.Trim(), out var port) || port is < 1 or > 65535)
        {
            StatusText.Text = "端口得是 1-65535。";
            return;
        }

        if (!int.TryParse(MemoryBox.Text?.Trim(), out var memory) || memory < 1024)
        {
            StatusText.Text = "内存至少 1024 MB。";
            return;
        }

        var eula = EulaCheck.IsChecked == true;
        if (!eula)
        {
            StatusText.Text = "得先同意 EULA 才能开服。";
            return;
        }

        StartButton.IsEnabled = false;
        StatusText.Text = "正在准备服务端…";
        _log.Clear();
        LogText.Text = "";
        _cts = new CancellationTokenSource();

        try
        {
            var task = TaskCenter.Begin($"开服 {target.Version.Id}");
            var progress = new Progress<DownloadProgress>(p =>
            {
                task.Report(p);
                Dispatcher.UIThread.Post(() => StatusText.Text = p.Stage + (string.IsNullOrEmpty(p.Detail) ? "" : " · " + p.Detail));
            });

            await LauncherApp.I.Server.StartAsync(target.Version, memory, port, true,
                WhitelistCheck.IsChecked == true, progress, _cts.Token);
            task.Done();

            var settings = LauncherApp.I.Settings;
            settings.ServerPort = port;
            settings.ServerMemoryMb = memory;
            LauncherApp.I.Save();

            StopButton.IsEnabled = true;
            StatusText.Text = $"开好了 · 本地 {Server.LocalAddress ?? "?"}";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "取消了。";
        }
        catch (Exception ex)
        {
            StatusText.Text = "开服失败：" + ex.Message;
            Log.Error(ex, "开服失败");
        }
        finally
        {
            StartButton.IsEnabled = true;
        }
    }

    private async void Stop_Click(object? sender, RoutedEventArgs e)
    {
        StopButton.IsEnabled = false;
        StatusText.Text = "正在关…";
        try
        {
            _cts?.Cancel();
            await Server.StopAsync();
            StatusText.Text = "关掉了。";
        }
        catch (Exception ex)
        {
            StatusText.Text = "关服失败：" + ex.Message;
        }
        finally
        {
            StopButton.IsEnabled = false;
            StartButton.IsEnabled = true;
        }
    }

    private async void Map_Click(object? sender, RoutedEventArgs e)
    {
        if (!int.TryParse(PortBox.Text?.Trim(), out var port) || port is < 1 or > 65535)
        {
            StatusText.Text = "端口不对。";
            return;
        }

        StatusText.Text = "正在找路由器要端口…";
        try
        {
            var (publicAddress, localAddress, status) = await LauncherApp.I.Upnp.MapAsync(port, CancellationToken.None);
            StatusText.Text = status +
                              (string.IsNullOrEmpty(publicAddress) ? "" : "\n公网 " + publicAddress) +
                              (string.IsNullOrEmpty(localAddress) ? "" : "\n本地 " + localAddress);
        }
        catch (Exception ex)
        {
            StatusText.Text = "映射失败：" + ex.Message;
        }
    }

    private sealed class ServerTarget
    {
        public ServerTarget(VersionInfo version) => Version = version;
        public VersionInfo Version { get; }
        public override string ToString()
            => $"{Version.Id} · {Version.MinecraftVersion} · {Version.LoaderBadge}";
    }
}
