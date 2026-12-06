using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class SettingsPage : UserControl
{
    private bool _loading;
    private bool _ready;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadSettings();
    }

    private AppSettings Settings => LauncherApp.I.Settings;

    private void LoadSettings()
    {
        _loading = true;
        try
        {
            var radios = this.GetLogicalDescendants().OfType<RadioButton>().ToList();

            foreach (var tab in radios.Where(r => r.Tag is "classic" or "modern"))
                tab.IsChecked = string.Equals((string)tab.Tag!, Settings.HomeLayout, StringComparison.OrdinalIgnoreCase);

            foreach (var mode in radios.Where(r => r.Tag is "off" or "smooth" or "fancy"))
                mode.IsChecked = string.Equals((string)mode.Tag!, Settings.AnimationMode, StringComparison.OrdinalIgnoreCase);

            foreach (var wall in radios.Where(r => r.Tag is "15" or "30" or "60"))
                wall.IsChecked = (string)wall.Tag! == Settings.WallpaperFrameRate.ToString();

            foreach (var source in radios.Where(r => r.Tag is "auto" or "official" or "bmclapi"))
                source.IsChecked = string.Equals((string)source.Tag!, Settings.DownloadSource, StringComparison.OrdinalIgnoreCase);

            EffectsSwitch.IsChecked = Settings.EnableVisualEffects;
            PerformanceSwitch.IsChecked = Settings.PerformanceMode;
            IsolationSwitch.IsChecked = Settings.VersionIsolation;

            MemorySlider.Value = Math.Clamp(Settings.MemoryMb, (int)MemorySlider.Minimum, (int)MemorySlider.Maximum);
            MemoryText.Text = $"{Settings.MemoryMb} MB";
            DataDirText.Text = AppPaths.DataDir;

            var accent = global::Avalonia.Media.Color.TryParse(Settings.Accent, out var c) ? c : global::Avalonia.Media.Color.Parse("#8FD6B4");
            RedSlider.Value = accent.R;
            GreenSlider.Value = accent.G;
            BlueSlider.Value = accent.B;
            UpdateColorPreview();

            FontBox.ItemsSource = FontService.Presets.Select(p => p.Name).ToList();
            FontBox.SelectedIndex = FontService.IndexOf(Settings.UiFont);
        }
        finally
        {
            _loading = false;
            _ready = true;
        }
    }

    private void Save()
    {
        if (_loading) return;
        LauncherApp.I.Save();
    }

    private void Tab_Checked(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag }) return;
        PanelAppearance.IsVisible = tag == "appearance";
        PanelLaunch.IsVisible = tag == "launch";
        PanelDownload.IsVisible = tag == "download";
        PanelData.IsVisible = tag == "data";
        PanelAdvanced.IsVisible = tag == "advanced";
    }

    private void HomeLayout_Checked(object? sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        Settings.HomeLayout = tag;
        Save();
    }

    private void Color_Changed(object? sender, RangeBaseValueChangedEventArgs e) => UpdateColorPreview();

    private void UpdateColorPreview()
    {
        var r = (byte)Math.Clamp(RedSlider.Value, 0, 255);
        var g = (byte)Math.Clamp(GreenSlider.Value, 0, 255);
        var b = (byte)Math.Clamp(BlueSlider.Value, 0, 255);
        RedText.Text = r.ToString();
        GreenText.Text = g.ToString();
        BlueText.Text = b.ToString();
        var hex = $"#{r:X2}{g:X2}{b:X2}";
        ColorPreview.Background = new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.FromRgb(r, g, b));
        if (!_loading) HexBox.Text = hex;
    }

    private void ApplyColor_Click(object? sender, RoutedEventArgs e)
    {
        string hex;
        if (global::Avalonia.Media.Color.TryParse(HexBox.Text?.Trim(), out var typed))
            hex = $"#{typed.R:X2}{typed.G:X2}{typed.B:X2}";
        else
        {
            var r = (byte)Math.Clamp(RedSlider.Value, 0, 255);
            var g = (byte)Math.Clamp(GreenSlider.Value, 0, 255);
            var b = (byte)Math.Clamp(BlueSlider.Value, 0, 255);
            hex = $"#{r:X2}{g:X2}{b:X2}";
        }

        Settings.Accent = hex;
        AccentService.Apply(hex);
        HexBox.Text = hex;
        Save();
        LauncherApp.I.Notify("颜色", "换好了：" + hex);
    }

    private void Font_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_ready || FontBox.SelectedIndex < 0) return;
        var preset = FontService.Presets[FontBox.SelectedIndex];
        Settings.UiFont = preset.Family;
        FontService.Apply(preset.Family);
        Save();
    }

    private void AnimationMode_Checked(object? sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        Settings.AnimationMode = tag;
        Save();
    }

    private void WallFps_Checked(object? sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        Settings.WallpaperFrameRate = int.Parse(tag);
        Save();
    }

    private void Source_Checked(object? sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        Settings.DownloadSource = tag;
        HttpService.Source = tag;
        Save();
    }

    private void Effects_Toggled(object? sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.EnableVisualEffects = EffectsSwitch.IsChecked == true;
        Save();
    }

    private void Performance_Toggled(object? sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.PerformanceMode = PerformanceSwitch.IsChecked == true;
        Save();
    }

    private void Isolation_Toggled(object? sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.VersionIsolation = IsolationSwitch.IsChecked == true;
        Save();
    }

    private void Memory_Changed(object? sender, RangeBaseValueChangedEventArgs e)
    {
        var value = (int)Math.Round(e.NewValue);
        MemoryText.Text = $"{value} MB";
        if (!_ready || _loading) return;
        Settings.MemoryMb = value;
        Save();
    }

    private void Accent_Click(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: string hex }) return;
        Settings.Accent = hex;
        AccentService.Apply(hex);
        Save();
    }

    private void OpenDataDir_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            Process.Start(new ProcessStartInfo { FileName = AppPaths.DataDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn("打开数据目录失败：" + ex.Message);
        }
    }
}
