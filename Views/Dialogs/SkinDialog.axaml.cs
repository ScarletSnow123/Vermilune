using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views.Dialogs;

public partial class SkinDialog : Window
{
    private readonly ObservableCollection<SkinEntry> _skins = new();

    public SkinDialog()
    {
        InitializeComponent();
        SkinList.ItemsSource = _skins;
        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        Opened += (_, _) => ReloadSkins();
    }

    public static async Task<bool> ShowAsync(Window? owner)
    {
        if (owner is null) return false;
        var dialog = new SkinDialog();
        return await dialog.ShowDialog<bool>(owner);
    }

    private void ReloadSkins()
    {
        _skins.Clear();
        try
        {
            foreach (var name in LauncherApp.I.Skins.ListSkins())
            {
                var path = Path.Combine(LauncherApp.I.Skins.SkinDir, name);
                if (!File.Exists(path)) continue;
                _skins.Add(new SkinEntry(Path.GetFileName(name), path, new Bitmap(path)));
            }
        }
        catch (Exception ex)
        {
            InfoText.Text = "读取皮肤失败：" + ex.Message;
        }

        var active = LauncherApp.I.Settings.SkinPath;
        var index = _skins.ToList().FindIndex(s => string.Equals(s.Path, active, StringComparison.OrdinalIgnoreCase));
        SkinList.SelectedIndex = index >= 0 ? index : (_skins.Count > 0 ? 0 : -1);
        CountText.Text = $"{_skins.Count} 个本地皮肤";
        PreviewHint.IsVisible = true;
        if (_skins.Count == 0)
        {
            EmptyHint.IsVisible = true;
            InfoText.Text = "这儿显示的是账号皮肤";
            ApplyButton.IsEnabled = false;
            _ = LoadAccountPreviewAsync();
        }
        else
        {
            EmptyHint.IsVisible = false;
        }
    }

    private async Task LoadAccountPreviewAsync()
    {
        try
        {
            var skin = await LauncherApp.I.Skins.LoadSkinAsync();
            if (skin is null) return;
            PreviewDoll.Skin = skin;
            PreviewDoll.Slim = LauncherApp.I.Skins.IsSlim;
            PreviewHint.IsVisible = false;
        }
        catch (Exception ex) { Log.Warn("读账号皮肤失败：" + ex.Message); }
    }

    private void Skin_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (SkinList.SelectedItem is not SkinEntry entry) return;
        PreviewDoll.Skin = entry.Bitmap;
        var slim = LauncherApp.I.Skins.GetSlim(entry.Path);
        PreviewDoll.Slim = slim;
        SlimBox.SelectedIndex = slim ? 1 : 0;
        NameText.Text = Path.GetFileNameWithoutExtension(entry.Name);
        PreviewHint.Text = "预览";
        InfoText.Text = entry.Name;
        ApplyButton.IsEnabled = true;
    }

    private void Slim_Changed(object? sender, SelectionChangedEventArgs e)
        => PreviewDoll.Slim = SlimBox.SelectedIndex == 1;

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择皮肤图片",
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("PNG") { Patterns = new[] { "*.png" } } }
            });
            var file = files.FirstOrDefault();
            if (file is null) return;

            var path = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;

            if (!SkinService.ValidateSkin(path, out var error))
            {
                InfoText.Text = "无法导入：" + error;
                return;
            }

            var imported = LauncherApp.I.Skins.ImportSkin(path);
            if (imported is null)
            {
                InfoText.Text = "没导进来，再试一次？";
                return;
            }
            ReloadSkins();
            InfoText.Text = "放进来了：" + Path.GetFileName(imported);
        }
        catch (Exception ex) { InfoText.Text = "导入失败：" + ex.Message; }
    }

    private void AccountSkin_Click(object? sender, RoutedEventArgs e)
    {
        LauncherApp.I.Skins.UseAccountSkin();
        LauncherApp.I.Save();
        Close(true);
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        if (SkinList.SelectedItem is not SkinEntry entry)
        {
            InfoText.Text = "先选一张皮肤。";
            return;
        }

        LauncherApp.I.Skins.UseSkin(entry.Path, SlimBox.SelectedIndex == 1);
        LauncherApp.I.Save();
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    private sealed record SkinEntry(string Name, string Path, Bitmap Bitmap);
}
