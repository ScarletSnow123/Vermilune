using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class DownloadPage : UserControl
{
    private List<RemoteVersion> _manifest = new();
    private RemoteVersion? _selected;
    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _loadedManifest;
    private bool _ready;
    private readonly List<ResourceProject> _community = new();

    public DownloadPage()
    {
        InitializeComponent();
        TaskList.ItemsSource = TaskCenter.Tasks;
        TaskCenter.Changed += OnChanged;
        Loaded += (_, _) =>
        {
            FillTargets();
            _ = EnsureManifestAsync();
        };
        Unloaded += (_, _) => TaskCenter.Changed -= OnChanged;
        _ready = true;
    }

    public void ShowCommunityTab() => CommunityTab.IsChecked = true;

    private void OnChanged() => Dispatcher.UIThread.Post(Refresh);

    private void Refresh()
    {
        var tasks = TaskCenter.Tasks;
        var running = tasks.Count(t => t.IsRunning);
        var done = tasks.Count(t => t.State == DownloadTaskState.Done);
        SummaryText.Text = $"{tasks.Count} 个任务 · 进行中 {running} · 完成 {done}" +
                           (DownloadGate.IsPaused ? " · 已暂停" : "");
    }

    private async Task EnsureManifestAsync()
    {
        if (_loadedManifest) return;
        _loadedManifest = true;
        await LoadManifestAsync();
    }

    private async Task LoadManifestAsync()
    {
        ManifestText.Text = "正在拉版本清单…";
        try
        {
            _manifest = await LauncherApp.I.Downloads.GetVersionManifestAsync(false, CancellationToken.None);
            var installed = LauncherApp.I.Versions.Versions
                .Select(v => v.MinecraftVersion)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var remote in _manifest) remote.Installed = installed.Contains(remote.Id);
            ApplyFilter();
        }
        catch (Exception ex)
        {
            ManifestText.Text = "版本清单没拉到：" + ex.Message;
        }
    }

    private void Search_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_ready) ApplyFilter();
    }

    private void Type_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_ready) ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (SearchBox is null || VersionList is null) return;
        var keyword = SearchBox.Text?.Trim() ?? "";
        var type = (TypeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        var items = _manifest
            .Where(v => type == "all" || v.Type == type)
            .Where(v => keyword.Length == 0 || v.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .Take(300)
            .ToList();

        VersionList.ItemsSource = items;
        CountText.Text = $"{items.Count} 个";
        ManifestText.Text = $"共 {_manifest.Count} 个版本 · 已装 {_manifest.Count(v => v.Installed)} 个";
        if (items.Count > 0 && (_selected is null || !items.Contains(_selected)))
            VersionList.SelectedIndex = 0;
    }

    private void Version_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _selected = VersionList.SelectedItem as RemoteVersion;
        if (_selected is null)
        {
            SelectedTitle.Text = "没选版本";
            SelectedSub.Text = "左边挑一个";
            InstallButton.IsEnabled = false;
            return;
        }

        SelectedTitle.Text = $"Minecraft {_selected.Id}";
        SelectedSub.Text = $"{_selected.DisplayType} · {_selected.ReleaseDateText}" +
                           (_selected.Installed ? " · 已经装过" : "");
        InstallButton.IsEnabled = !_busy;
    }

    private async void Install_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null || _busy) return;
        var remote = _selected;
        var app = LauncherApp.I;

        _busy = true;
        InstallButton.IsEnabled = false;
        InstallBar.IsVisible = true;
        InstallBar.Value = 0;
        _cts = new CancellationTokenSource();
        var task = TaskCenter.Begin($"安装 Minecraft {remote.Id}");
        var progress = new Progress<DownloadProgress>(p =>
        {
            task.Report(p);
            Dispatcher.UIThread.Post(() =>
            {
                InstallBar.Value = p.Fraction * 100;
                StatusText.Text = p.Stage + (string.IsNullOrEmpty(p.Detail) ? "" : " · " + p.Detail);
            });
        });

        try
        {
            var loader = LoaderBox.SelectedIndex;
            if (loader > 0)
            {
                StatusText.Text = "先把原版装上…";
                await app.Downloads.EnsureVanillaAsync(remote.Id, app.MinecraftDir, progress, _cts.Token);

                string installed;
                switch (loader)
                {
                    case 1:
                        StatusText.Text = "加 Fabric Loader…";
                        installed = await app.Downloads.InstallFabricAsync(remote.Id, null, app.MinecraftDir, progress, _cts.Token);
                        break;
                    case 2:
                    {
                        StatusText.Text = "找 Forge 版本…";
                        var forge = await app.Forge.GetVersionsAsync(remote.Id, _cts.Token);
                        var pick = forge.FirstOrDefault(v => v.Recommended) ?? forge.FirstOrDefault();
                        if (pick is null) throw new InvalidOperationException("这个版本没有可用的 Forge");
                        await app.EnsureJavaAsync();
                        var java = app.Java.All.OrderByDescending(j => j.Major).FirstOrDefault();
                        if (java is null) throw new InvalidOperationException("没有可用的 Java，先装一个");
                        installed = await app.Forge.InstallAsync(remote.Id, pick.ForgeVersion, app.MinecraftDir, java.Path, progress, _cts.Token);
                        break;
                    }
                    case 3:
                    {
                        StatusText.Text = "找 Quilt 版本…";
                        var quilt = await app.Quilt.GetVersionsAsync(remote.Id, _cts.Token);
                        var pick = quilt.FirstOrDefault(v => v.Latest) ?? quilt.FirstOrDefault();
                        if (pick is null) throw new InvalidOperationException("这个版本没有可用的 Quilt");
                        await app.EnsureJavaAsync();
                        var java = app.Java.All.OrderByDescending(j => j.Major).FirstOrDefault();
                        if (java is null) throw new InvalidOperationException("没有可用的 Java，先装一个");
                        installed = await app.Quilt.InstallAsync(remote.Id, pick.ForgeVersion, app.MinecraftDir, java.Path, progress, _cts.Token);
                        break;
                    }
                    default:
                        throw new InvalidOperationException("未知的加载器");
                }

                task.Done();
                app.Versions.Refresh();
                StatusText.Text = $"装好了：{installed}";
            }
            else
            {
                await app.Downloads.InstallVanillaAsync(remote, app.MinecraftDir, progress, _cts.Token);
                task.Done();
                app.Versions.Refresh();
                StatusText.Text = $"装好了：Minecraft {remote.Id}";
            }

            remote.Installed = true;
            ApplyFilter();
        }
        catch (OperationCanceledException)
        {
            task.Cancelled();
            StatusText.Text = "取消了，没装成。";
        }
        catch (Exception ex)
        {
            task.Cancel();
            StatusText.Text = "装失败了：" + ex.Message;
            Log.Error(ex, "下载页安装失败");
        }
        finally
        {
            _busy = false;
            InstallBar.IsVisible = false;
            InstallButton.IsEnabled = _selected is not null;
            _cts?.Dispose();
            _cts = null;
            Refresh();
        }
    }

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        _loadedManifest = false;
        await LoadManifestAsync();
    }

    private void Tab_Checked(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag }) return;
        VersionPanel.IsVisible = tag == "mc";
        CommunityPanel.IsVisible = tag == "community";
        InstallerPanel.IsVisible = tag == "installer";
        if (tag == "community" && _community.Count == 0 && _ready) _ = CommunitySearchAsync();
    }

    private void GoVersions_Click(object? sender, RoutedEventArgs e)
        => (TopLevel.GetTopLevel(this) as MainWindow)?.ShowPage("versions");

    private async void OpenWizard_Click(object? sender, RoutedEventArgs e)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        var installed = await Dialogs.InstallDialog.ShowAsync(owner);
        if (installed)
        {
            LauncherApp.I.Versions.Refresh();
            _loadedManifest = false;
            await LoadManifestAsync();
        }
    }

    private void FillTargets()
    {
        var versions = LauncherApp.I.Versions.Versions;
        TargetBox.ItemsSource = versions.Select(v => v.Id).ToList();
        if (versions.Count > 0) TargetBox.SelectedIndex = 0;
    }

    private async void CommunitySearch_Click(object? sender, RoutedEventArgs e) => await CommunitySearchAsync();

    private async Task CommunitySearchAsync()
    {
        var query = CommunitySearchBox.Text?.Trim() ?? "";
        var type = (CommunityTypeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "modpack";
        var resourceType = type switch
        {
            "resourcepack" => ResourceType.ResourcePack,
            "shader" => ResourceType.Shader,
            _ => ResourceType.Modpack
        };

        CommunityStatus.Text = "找着呢…";
        try
        {
            var results = await LauncherApp.I.Modrinth.SearchAsync(
                resourceType, query, null, null, 0, CancellationToken.None);
            _community.Clear();
            _community.AddRange(results);
            CommunityList.ItemsSource = null;
            CommunityList.ItemsSource = _community;
            CommunityCountText.Text = $"{_community.Count} 个";
            CommunityStatus.Text = _community.Count == 0 ? "啥也没找到，换个词试试。" : "挑一个，右边点装。";
            if (_community.Count > 0) CommunityList.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            CommunityStatus.Text = "搜索翻车了：" + ex.Message;
            Log.Error(ex, "社区资源搜索失败");
        }
    }

    private void Community_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        => CommunityInstallButton.IsEnabled = CommunityList.SelectedItem is ResourceProject && !_busy;

    private async void CommunityInstall_Click(object? sender, RoutedEventArgs e)
    {
        if (CommunityList.SelectedItem is not ResourceProject project || _busy) return;

        var app = LauncherApp.I;
        var type = project.Type;
        var target = type == ResourceType.Modpack
            ? null
            : app.Versions.Versions.FirstOrDefault(v => v.Id == TargetBox.SelectedItem as string);

        if (type != ResourceType.Modpack && target is null)
        {
            CommunityStatus.Text = "先选个实例再装。";
            return;
        }

        _busy = true;
        CommunityInstallButton.IsEnabled = false;
        var task = TaskCenter.Begin($"安装 {project.DisplayTitle}");
        var progress = new Progress<DownloadProgress>(p =>
        {
            task.Report(p);
            Dispatcher.UIThread.Post(() => CommunityStatus.Text = p.Stage +
                (string.IsNullOrEmpty(p.Detail) ? "" : " · " + p.Detail));
        });

        try
        {
            CommunityStatus.Text = "找文件…";
            var files = await app.Modrinth.GetFilesAsync(project, target?.MinecraftVersion, null, CancellationToken.None);
            var file = files.FirstOrDefault() ?? throw new InvalidOperationException("这个项目没有可下载的文件。");

            var result = type == ResourceType.Modpack
                ? await app.Modrinth.InstallModpackAsync(project, file, progress, CancellationToken.None)
                : await app.Modrinth.InstallResourceAsync(project, file, target!, type, progress, CancellationToken.None);

            task.Done();
            CommunityStatus.Text = $"装好了：{result.Name}" + (result.Files > 0 ? $" · {result.Files} 个文件" : "");
            if (type == ResourceType.Modpack)
            {
                app.Versions.Refresh();
                FillTargets();
            }
        }
        catch (Exception ex)
        {
            task.Cancel();
            CommunityStatus.Text = "装失败了：" + ex.Message;
            Log.Error(ex, "社区资源安装失败");
        }
        finally
        {
            _busy = false;
            CommunityInstallButton.IsEnabled = CommunityList.SelectedItem is ResourceProject;
        }
    }

    private async void ImportPack_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var owner = TopLevel.GetTopLevel(this);
            if (owner is null) return;
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选整合包",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("整合包") { Patterns = new[] { "*.zip", "*.mrpack" } }
                }
            });
            var file = files.FirstOrDefault();
            var path = file?.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;

            var task = TaskCenter.Begin("导入整合包 " + Path.GetFileName(path));
            var progress = new Progress<DownloadProgress>(p =>
            {
                task.Report(p);
                Dispatcher.UIThread.Post(() => StatusText.Text = p.Stage +
                    (string.IsNullOrEmpty(p.Detail) ? "" : " · " + p.Detail));
            });

            var result = await LocalModpackService.InstallAsync(path, Path.GetFileNameWithoutExtension(path),
                progress, CancellationToken.None);
            task.Done();
            LauncherApp.I.Versions.Refresh();
            FillTargets();
            StatusText.Text = $"整合包装好了：{result.Name}" + (result.Files > 0 ? $" · {result.Files} 个文件" : "");
            _loadedManifest = false;
            await LoadManifestAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "导入整合包失败：" + ex.Message;
            Log.Error(ex, "导入整合包失败");
        }
    }

    private void CancelTask_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: DownloadTaskItem item })
        {
            item.Cancel();
            StatusText.Text = "停了：" + item.Title;
        }
    }

    private void ToggleGate_Click(object? sender, RoutedEventArgs e)
    {
        DownloadGate.Toggle();
        StatusText.Text = DownloadGate.IsPaused ? "全暂停了" : "继续跑了";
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
        StatusText.Text = $"停了 {count} 个任务";
    }

    private void Clear_Click(object? sender, RoutedEventArgs e)
    {
        var finished = TaskCenter.Tasks.Where(t => !t.IsRunning).ToList();
        foreach (var task in finished) TaskCenter.Tasks.Remove(task);
        StatusText.Text = $"清掉了 {finished.Count} 个已经完事的";
        Refresh();
    }
}
