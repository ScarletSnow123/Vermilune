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

    private async void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var id = _selected.Id;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var confirmed = await Dialogs.MessageDialog.ShowAsync(owner, "删除实例",
            $"确定要删除「{id}」吗？\n实例目录会移到回收站，存档与 Mod 会一起删除。",
            "删除", "取消", danger: true);
        if (!confirmed) return;

        var (ok, error) = LauncherApp.I.Versions.Delete(id);
        StatusText.Text = ok ? $"已删除 {id}（进了回收站）" : "删除失败：" + error;
        if (ok) _selected = null;
        Reload();
    }

    private async void Rename_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var oldId = _selected.Id;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var newId = await Dialogs.InputDialog.ShowAsync(owner, "重命名实例",
            $"把「{oldId}」改成新名字（只允许字母、数字与 . _ -）：", oldId,
            validate: value =>
            {
                if (string.IsNullOrWhiteSpace(value)) return "名字不能为空";
                if (!VersionService.IsValidName(value)) return "名字里有不允许的字符";
                if (value == oldId) return "新名字和原来一样";
                if (LauncherApp.I.Versions.VersionExists(value)) return "已经有同名实例了";
                return null;
            });
        if (string.IsNullOrEmpty(newId)) return;

        var (ok, error) = LauncherApp.I.Versions.Rename(oldId, newId);
        StatusText.Text = ok ? $"已重命名为 {newId}" : "重命名失败：" + error;
        Reload();
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        Reload();
        StatusText.Text = $"已刷新，共 {_all.Count} 个实例";
    }
}
