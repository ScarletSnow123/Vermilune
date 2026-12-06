using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class SyncPage : UserControl
{
    public SyncPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Load();
    }

    private void Load()
    {
        var versions = LauncherApp.I.Initialized ? LauncherApp.I.Versions.Versions.ToList() : new();
        SourceBox.ItemsSource = versions.Select(v => v.DisplayName).ToList();
        if (versions.Count > 0)
        {
            var index = versions.FindIndex(v => v.Id == LauncherApp.I.Settings.SyncSourceVersionId);
            SourceBox.SelectedIndex = index >= 0 ? index : 0;
        }
        StatusText.Text = versions.Count < 2 ? "至少需要两个实例才能同步。" : $"共 {versions.Count} 个实例。";
    }

    private async void Run_Click(object? sender, RoutedEventArgs e)
    {
        var app = LauncherApp.I;
        if (!app.Initialized || SourceBox.SelectedIndex < 0)
        {
            StatusText.Text = "还没有可用的实例。";
            return;
        }

        var versions = app.Versions.Versions.ToList();
        var source = versions[SourceBox.SelectedIndex];
        var targets = versions.Where(v => v.Id != source.Id).ToList();
        if (targets.Count == 0)
        {
            StatusText.Text = "至少要有一个目标实例。";
            return;
        }

        var scope = GameSettingsScope.None;
        if (KeybindsCheck.IsChecked == true) scope |= GameSettingsScope.Keybinds;
        if (GameCheck.IsChecked == true) scope |= GameSettingsScope.Game;
        if (LanguageCheck.IsChecked == true) scope |= GameSettingsScope.Language;
        if (ResourcePacksCheck.IsChecked == true) scope |= GameSettingsScope.ResourcePacks;

        var selection = new DataSyncSelection(scope, XaeroCheck.IsChecked == true,
            JourneyMapCheck.IsChecked == true, ShaderCheck.IsChecked == true, Array.Empty<string>());

        try
        {
            StatusText.Text = "正在同步…";
            var result = await Task.Run(() => GameDataSyncService.Apply(source, targets, selection));
            StatusText.Text = $"完成：{result.TargetsChanged} 个实例、{result.FilesCopied} 个文件" +
                              (result.Errors.Count > 0 ? $"，{result.Errors.Count} 个错误" : "。");
        }
        catch (Exception ex)
        {
            StatusText.Text = "同步失败：" + ex.Message;
            Log.Error(ex, "同步失败");
        }
    }
}
