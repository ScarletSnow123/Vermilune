using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class VersionsPage : UserControl
{
    private List<VersionInfo> _all = new();
    private VersionInfo? _selected;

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
            return;
        }

        TitleText.Text = string.IsNullOrWhiteSpace(version.DisplayName) ? version.Id : version.DisplayName;
        SubText.Text = version.SubLine;
        var java = version.JavaMajor > 0 ? $" · 建议 Java {version.JavaMajor}" : "";
        MetaText.Text = $"{version.Id} · {version.MinecraftVersion} · {version.LoaderName} · {version.ModCount} 个 Mod{java}\n" +
                        $"最后修改 {version.LastWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm}";
        ModsText.Text = version.ModCount > 0 ? $"{version.ModCount} 个 Mod" : "没有安装 Mod";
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

    private void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var newId = _selected.Id + "-copy";
        var index = 2;
        while (LauncherApp.I.Versions.VersionExists(newId)) newId = $"{_selected.Id}-copy{index++}";

        var (ok, error) = LauncherApp.I.Versions.Copy(_selected.Id, newId);
        StatusText.Text = ok ? $"已复制为 {newId}" : "复制失败：" + error;
        if (ok) Reload();
    }

    private void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var id = _selected.Id;
        var (ok, error) = LauncherApp.I.Versions.Delete(id);
        StatusText.Text = ok ? $"已删除 {id}（进了回收站）" : "删除失败：" + error;
        _selected = null;
        Reload();
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        Reload();
        StatusText.Text = $"已刷新，共 {_all.Count} 个实例";
    }
}
