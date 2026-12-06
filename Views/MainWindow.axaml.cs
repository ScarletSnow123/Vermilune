using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Vermilune.Avalonia.Views;

public partial class MainWindow : Window
{
    private LaunchPage? _launchPage;
    private ThemePreviewPage? _previewPage;
    private SettingsPage? _settingsPage;
    private VersionsPage? _versionsPage;
    private DownloadPage? _downloadPage;
    private MultiplayerPage? _multiplayerPage;
    private SyncPage? _syncPage;
    private ErrorPage? _errorPage;
    private MorePage? _morePage;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        ShowPage("launch");
    }

    /// <summary>调试：截一张安装对话框的图。</summary>
    private async Task ShotInstallAsync()
    {
        var dialog = new Dialogs.InstallDialog();
        _ = dialog.ShowDialog<bool>(this);
        await Task.Delay(4000);
        try
        {
            var scaling = RenderScaling;
            var w = (int)Math.Round(dialog.ClientSize.Width * scaling);
            var h = (int)Math.Round(dialog.ClientSize.Height * scaling);
            var bmp = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scaling, 96 * scaling));
            bmp.Render(dialog);
            bmp.Save(Path.Combine(Path.GetTempPath(), "ava-install.png"));
        }
        catch (Exception ex) { Console.WriteLine("install shot failed: " + ex.Message); }
        dialog.Close(false);
        Close();
    }

    /// <summary>调试：截一张皮肤选择对话框的图。</summary>
    private async Task ShotSkinAsync()
    {
        var dialog = new Dialogs.SkinDialog();
        _ = dialog.ShowDialog<bool>(this);
        await Task.Delay(900);
        try
        {
            var scaling = RenderScaling;
            var w = (int)Math.Round(dialog.ClientSize.Width * scaling);
            var h = (int)Math.Round(dialog.ClientSize.Height * scaling);
            var bmp = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scaling, 96 * scaling));
            bmp.Render(dialog);
            bmp.Save(Path.Combine(Path.GetTempPath(), "ava-skin.png"));
        }
        catch (Exception ex) { Console.WriteLine("skin shot failed: " + ex.Message); }
        dialog.Close(false);
        Close();
    }

    /// <summary>调试：截一张对话框的图。</summary>
    private async Task ShotDialogAsync()
    {
        var dialog = new Dialogs.MessageDialog();
        dialog.TitleText.Text = "删除实例";
        dialog.BodyText.Text = "确定要删除「YSMMM」吗？\n实例目录会移到回收站，存档与 Mod 会一起删除。";
        dialog.OkButton.Content = "删除";
        dialog.OkButton.Classes.Add("danger");
        dialog.CancelButton.Content = "取消";
        _ = dialog.ShowDialog<bool?>(this);
        await Task.Delay(700);
        try
        {
            var scaling = RenderScaling;
            var w = (int)Math.Round(dialog.ClientSize.Width * scaling);
            var h = (int)Math.Round(dialog.ClientSize.Height * scaling);
            var bmp = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scaling, 96 * scaling));
            bmp.Render(dialog);
            bmp.Save(Path.Combine(Path.GetTempPath(), "ava-dialog.png"));
        }
        catch (Exception ex) { Console.WriteLine("dialog shot failed: " + ex.Message); }
        dialog.Close(false);
        Close();
    }

    /// <summary>切换页面。没移植完成的页面暂时落在主题预览页上。</summary>
    private void ShowPage(string key)
    {
        PageHost.Content = key switch
        {
            "launch" => _launchPage ??= new LaunchPage(),
            "settings" => _settingsPage ??= new SettingsPage(),
            "versions" => _versionsPage ??= new VersionsPage(),
            "download" => _downloadPage ??= new DownloadPage(),
            "multiplayer" => _multiplayerPage ??= new MultiplayerPage(),
            "sync" => _syncPage ??= new SyncPage(),
            "error" => _errorPage ??= new ErrorPage(),
            "more" => _morePage ??= new MorePage(),
            _ => _previewPage ??= new ThemePreviewPage()
        };
    }

    private void Nav_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key }) ShowPage(key);
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        var args = Environment.GetCommandLineArgs();
        var pageIndex = Array.IndexOf(args, "--page");
        if (pageIndex >= 0 && pageIndex + 1 < args.Length) ShowPage(args[pageIndex + 1]);
        if (args.Contains("--shot-dialog"))
        {
            _ = ShotDialogAsync();
            return;
        }
        if (args.Contains("--shot-install"))
        {
            _ = ShotInstallAsync();
            return;
        }
        if (args.Contains("--shot-skin"))
        {
            _ = ShotSkinAsync();
            return;
        }
        if (!args.Any(a => a.StartsWith("--shot", StringComparison.OrdinalIgnoreCase))) return;
        if (args.Contains("--shot-open") && this.FindControl<Border>("NavRail") is { } rail)
        {
            rail.Classes.Add("open");
            Dispatcher.UIThread.Post(() => Console.WriteLine($"rail width = {rail.Bounds.Width}"), DispatcherPriority.Background);
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                var scaling = RenderScaling;
                var w = (int)Math.Round(ClientSize.Width * scaling);
                var h = (int)Math.Round(ClientSize.Height * scaling);
                var bmp = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scaling, 96 * scaling));
                bmp.Render(this);
                var path = Path.Combine(Path.GetTempPath(), "ava-shot.png");
                bmp.Save(path);
                Console.WriteLine("shot " + path);
            }
            catch (Exception ex)
            {
                Console.WriteLine("shot failed: " + ex);
            }
            Close();
        };
        timer.Start();
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Button) return;
        BeginMoveDrag(e);
    }

    private void Rail_PointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control rail) rail.Classes.Add("open");
    }

    private void Rail_PointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Control rail) rail.Classes.Remove("open");
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object? sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
