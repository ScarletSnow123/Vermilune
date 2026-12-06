using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class MorePage : UserControl
{
    public MorePage()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    private void Refresh()
    {
        var info = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        VersionText.Text = $"v{info ?? UpdateService.CurrentVersion}（Avalonia 重写版）";
        RuntimeText.Text = $".NET {Environment.Version} · {Environment.OSVersion.VersionString}";
        DataText.Text = AppPaths.DataDir;
        ExeText.Text = AppPaths.ExeDir;
    }

    private void OpenData_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            Process.Start(new ProcessStartInfo { FileName = AppPaths.DataDir, UseShellExecute = true });
        }
        catch (Exception ex) { StatusText.Text = "打开失败：" + ex.Message; }
    }

    private void OpenRepo_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/ScarletSnow123/Vermilune-Launcher-Ava",
                UseShellExecute = true
            });
        }
        catch (Exception ex) { StatusText.Text = "打开失败：" + ex.Message; }
    }

    private async void ExportDiagnostics_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            StatusText.Text = "正在把诊断信息打包…";
            var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                $"vermilune-diag-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
            var (path, files) = await Task.Run(() => DiagnosticsService.ExportAsync(null, target));
            StatusText.Text = $"打包好了，{files} 个文件：{path}";
        }
        catch (Exception ex) { StatusText.Text = "导出失败：" + ex.Message; }
    }
}
