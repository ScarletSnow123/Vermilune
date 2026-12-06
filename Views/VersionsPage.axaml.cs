using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class VersionsPage : UserControl
{
    private sealed class ModRow
    {
        public ModRow(ModInfo info) => Info = info;
        public ModInfo Info { get; }
        public string Name => string.IsNullOrWhiteSpace(Info.Name) ? Info.FileName : Info.Name;
        public string Sub => string.IsNullOrWhiteSpace(Info.Version) ? Info.FileName : Info.Version;
        public string State => Info.Enabled ? "启用中" : "已禁用";
    }

    private List<VersionInfo> _all = new();
    private readonly System.Collections.ObjectModel.ObservableCollection<ModRow> _mods = new();
    private VersionInfo? _selected;
    private string _modsDir = "";

    public VersionsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
    }

    private void Reload()
    {
        var app = LauncherApp.I;
        if (app.Initialized) app.Versions.Refresh();
        _all = app.Initialized ? app.Versions.Versions.ToList() : new List<VersionInfo>();
        ApplyFilter(SearchBox.Text ?? "");
    }

    private void ApplyFilter(string keyword)
    {
        var items = string.IsNullOrWhiteSpace(keyword)
            ? _all
            : _all.Where(v => v.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                              || v.DisplayName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                              || v.MinecraftVersion.Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToList();

        VersionList.ItemsSource = items;
        CountText.Text = $"{items.Count} / {_all.Count} 个实例";
        if (items.Count > 0 && (_selected is null || !items.Contains(_selected))) VersionList.SelectedIndex = 0;
        else if (items.Count == 0) ShowDetail(null);
    }

    private void Search_Changed(object? sender, TextChangedEventArgs e) => ApplyFilter(SearchBox.Text ?? "");

    private void List_SelectionChanged(object? sender, SelectionChangedEventArgs e) => ShowDetail(VersionList.SelectedItem as VersionInfo);

    private void ShowDetail(VersionInfo? version)
    {
        _selected = version;
        if (version is null)
        {
            TitleText.Text = "未选择实例";
            SubText.Text = "";
            MetaText.Text = "";
            ModsText.Text = "—";
            _mods.Clear();
            ModList.ItemsSource = _mods;
            ModStatus.Text = "";
            return;
        }

        TitleText.Text = string.IsNullOrWhiteSpace(version.DisplayName) ? version.Id : version.DisplayName;
        SubText.Text = version.SubLine;
        var java = version.JavaMajor > 0 ? $" · 建议 Java {version.JavaMajor}" : "";
        MetaText.Text = $"{version.Id} · {version.MinecraftVersion} · {version.LoaderName} · {version.ModCount} 个 Mod{java}\n" +
                        $"最后修改 {version.LastWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm}";
        LoadMods(version);
    }

    private void LoadMods(VersionInfo version)
    {
        try
        {
            var app = LauncherApp.I;
            var instance = app.Versions.GetInstance(version.Id);
            _modsDir = app.Versions.GetModsDir(version.Id, instance, app.Settings.VersionIsolation);
            Directory.CreateDirectory(_modsDir);
            var report = ModScanner.Scan(_modsDir, version.Loader, version.MinecraftVersion);

            _mods.Clear();
            foreach (var mod in report.Mods.Where(m => !m.Bundled)) _mods.Add(new ModRow(mod));
            ModList.ItemsSource = _mods;
            ModsText.Text = $"{report.EnabledCount} 启用 · {report.DisabledCount} 禁用";
            ModStatus.Text = report.Issues.Count > 0 ? $"扫出 {report.Issues.Count} 个问题" : "";
        }
        catch (Exception ex)
        {
            ModStatus.Text = "读 Mod 出错了：" + ex.Message;
        }
    }

    private void Mod_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ModList.SelectedItem is not ModRow row) return;
        var info = row.Info;
        var detail = string.IsNullOrWhiteSpace(info.Description) ? info.FileName : info.Description;
        ModStatus.Text = detail.Length > 160 ? detail[..160] + "…" : detail;
    }

    private void ToggleMod_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null || ModList.SelectedItem is not ModRow row)
        {
            ModStatus.Text = "先在列表里挑一个 Mod。";
            return;
        }

        var (ok, error, _) = ModScanner.Toggle(row.Info.FilePath, !row.Info.Enabled);
        if (!ok)
        {
            ModStatus.Text = "改不动：" + error;
            return;
        }

        var action = row.Info.Enabled ? "禁用" : "启用";
        var name = row.Name;
        LoadMods(_selected);
        ModStatus.Text = $"已经{action}：{name}";
    }

    private async void DeleteMod_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null || ModList.SelectedItem is not ModRow row) return;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var confirmed = await Dialogs.MessageDialog.ShowAsync(owner, "删 Mod",
            $"真把「{row.Name}」删了？删完得重新下。", "删", "算了", danger: true);
        if (!confirmed) return;

        var (deleted, error) = ModScanner.Delete(row.Info.FilePath);
        if (!deleted)
        {
            ModStatus.Text = "删不掉：" + error;
            return;
        }

        var name = row.Name;
        LoadMods(_selected);
        ModStatus.Text = "删掉了：" + name;
    }

    private void OpenModsDir_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (string.IsNullOrEmpty(_modsDir)) return;
            Directory.CreateDirectory(_modsDir);
            Process.Start(new ProcessStartInfo { FileName = _modsDir, UseShellExecute = true });
        }
        catch (Exception ex) { ModStatus.Text = "打开失败：" + ex.Message; }
    }

    private void OpenDir_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        try
        {
            var dir = LauncherApp.I.Versions.GetGameDir(_selected.Id);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch (Exception ex) { StatusText.Text = "打开目录失败：" + ex.Message; }
    }

    private async void InstanceSettings_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var saved = await Dialogs.InstanceSettingsDialog.ShowAsync(owner, _selected);
        if (saved) StatusText.Text = "实例设置存好了。";
    }

    private void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var newId = _selected.Id + "-copy";
        var index = 2;
        while (LauncherApp.I.Versions.VersionExists(newId)) newId = $"{_selected.Id}-copy{index++}";

        var (ok, error) = LauncherApp.I.Versions.Copy(_selected.Id, newId);
        StatusText.Text = ok ? $"复制好了：{newId}" : "复制失败：" + error;
        if (ok) Reload();
    }

    private async void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var id = _selected.Id;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var confirmed = await Dialogs.MessageDialog.ShowAsync(owner, "删实例",
            $"真要删「{id}」？会连同存档和 Mod 一起进回收站，删完别哭。",
            "删除", "取消", danger: true);
        if (!confirmed) return;

        var (ok, error) = LauncherApp.I.Versions.Delete(id);
        StatusText.Text = ok ? $"删掉了 {id}（在回收站里）" : "删除失败：" + error;
        if (ok) _selected = null;
        Reload();
    }

    private async void Rename_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var oldId = _selected.Id;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var newId = await Dialogs.InputDialog.ShowAsync(owner, "改个名",
            $"给「{oldId}」换个名字（只能用字母、数字和 . _ -）：", oldId,
            validate: value =>
            {
                if (string.IsNullOrWhiteSpace(value)) return "名字总得有一个吧";
                if (!VersionService.IsValidName(value)) return "有不能用的字符";
                if (value == oldId) return "这不没改吗";
                if (LauncherApp.I.Versions.VersionExists(value)) return "重名了，换一个";
                return null;
            });
        if (string.IsNullOrEmpty(newId)) return;

        var (ok, error) = LauncherApp.I.Versions.Rename(oldId, newId);
        StatusText.Text = ok ? $"改好了：{newId}" : "重命名失败：" + error;
        Reload();
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        Reload();
        StatusText.Text = $"刷新完了，一共 {_all.Count} 个";
    }
}
