using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Vermilune.Core;

namespace Vermilune.Avalonia.Views;

public partial class ErrorPage : UserControl
{
    private const int MaxFindings = 8;

    // 和 Themes/Palette.axaml 的语义色保持一致：Critical 红、Warning 黄、Info 灰
    private static readonly IBrush CriticalBrush = new SolidColorBrush(Color.Parse("#EB6B6B"));
    private static readonly IBrush WarningBrush = new SolidColorBrush(Color.Parse("#F0C86A"));
    private static readonly IBrush InfoBrush = new SolidColorBrush(Color.Parse("#66757E"));
    private static readonly IBrush TitleBrush = new SolidColorBrush(Color.Parse("#E6EDF0"));
    private static readonly IBrush SubBrush = new SolidColorBrush(Color.Parse("#9AA8B0"));

    private readonly List<FileInfo> _reports = new();
    private CancellationTokenSource? _analysisCts;
    private int _analysisGeneration;

    public ErrorPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
        Unloaded += (_, _) => CancelAnalysis();
    }

    private void Reload()
    {
        CancelAnalysis();
        _reports.Clear();
        try
        {
            var dir = AppPaths.CrashDir;
            if (Directory.Exists(dir))
                _reports.AddRange(new DirectoryInfo(dir)
                    .GetFiles("*", SearchOption.AllDirectories)
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(50));
        }
        catch (Exception ex)
        {
            ReportTitle.Text = "读报告失败了";
            ReportBody.Text = ex.Message;
            ResetAnalysis("报告都没读出来，先别分析了。");
            return;
        }

        ReportList.ItemsSource = _reports.Select(f => f.Name).ToList();
        ReportTitle.Text = _reports.Count == 0 ? "没崩过，挺好" : $"最近崩了 {_reports.Count} 次";
        ReportBody.Text = _reports.Count == 0 ? "崩了就会有报告，能直接看。" : "左边点一份。";
        ResetAnalysis(_reports.Count == 0 ? "没崩过，没什么好分析的。" : "左边点一份，帮你看看哪里炸了。");
    }

    private async void Report_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var index = ReportList.SelectedIndex;
        if (index < 0 || index >= _reports.Count) return;
        var file = _reports[index];
        ReportTitle.Text = file.Name;
        try
        {
            var text = File.ReadAllText(file.FullName);
            ReportBody.Text = text.Length > 20000 ? text[..20000] + "\n…（已截断）" : text;
        }
        catch (Exception ex) { ReportBody.Text = "读取失败：" + ex.Message; }

        // 切报告就把上一次的活取消掉，只认最新一次的结果。
        CancelAnalysis();
        var cts = new CancellationTokenSource();
        _analysisCts = cts;
        var generation = ++_analysisGeneration;
        ResetAnalysis("正在看这份报告…");

        try
        {
            var result = await Task.Run(() => AnalyzeReport(file, cts.Token), cts.Token);
            if (cts.IsCancellationRequested || generation != _analysisGeneration) return;
            ShowAnalysis(result);
        }
        catch (OperationCanceledException)
        {
            // 换了一份，旧结果直接扔。
        }
        catch (Exception ex)
        {
            if (generation == _analysisGeneration)
            {
                AnalysisStatus.Text = "这份报告没法自动分析。";
                ToolTip.SetTip(AnalysisStatus, ex.Message);
            }
            Log.Warn("自动分析崩溃报告失败：" + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_analysisCts, cts)) _analysisCts = null;
            cts.Dispose();
        }
    }

    private void CancelAnalysis()
    {
        _analysisGeneration++;
        var cts = _analysisCts;
        _analysisCts = null;
        try { cts?.Cancel(); } catch { }
    }

    private void ResetAnalysis(string status)
    {
        AnalysisStatus.Text = status;
        ToolTip.SetTip(AnalysisStatus, null);
        AnalysisList.Children.Clear();
        AnalysisScroll.IsVisible = false;
        AnalysisMore.Text = "";
        AnalysisMore.IsVisible = false;
    }

    private void ShowAnalysis((CrashAnalysis? Analysis, string Source, string? Error) result)
    {
        AnalysisList.Children.Clear();
        AnalysisScroll.IsVisible = false;
        AnalysisMore.Text = "";
        AnalysisMore.IsVisible = false;
        ToolTip.SetTip(AnalysisStatus, null);

        if (result.Analysis is null)
        {
            AnalysisStatus.Text = "这份报告没法自动分析。";
            if (!string.IsNullOrWhiteSpace(result.Error)) ToolTip.SetTip(AnalysisStatus, result.Error);
            return;
        }

        var analysis = result.Analysis;
        var findings = analysis.Findings
            .OrderByDescending(f => f.Severity)
            .ToList();
        var source = string.IsNullOrWhiteSpace(result.Source) ? "报告原文" : result.Source;

        if (findings.Count == 0)
        {
            AnalysisStatus.Text = analysis.HasCrash
                ? "看着像崩了，但没抓到眼熟的毛病，自己翻原文吧。"
                : "这份报告里没看到眼熟的崩溃模式。";
            return;
        }

        var summary = Shorten(analysis.Summary, 36);
        AnalysisStatus.Text = string.IsNullOrWhiteSpace(summary)
            ? $"{source} · 抓到 {findings.Count} 条线索。"
            : $"{source} · 看着像「{summary}」的问题。";

        foreach (var finding in findings.Take(MaxFindings))
            AnalysisList.Children.Add(BuildFindingRow(finding));

        AnalysisScroll.IsVisible = true;
        var rest = findings.Count - MaxFindings;
        if (rest > 0)
        {
            AnalysisMore.Text = $"还有 {rest} 条没说，想看就翻下面的原文。";
            AnalysisMore.IsVisible = true;
        }
    }

    private Control BuildFindingRow(CrashFinding finding)
    {
        var (label, brush) = finding.Severity switch
        {
            ModIssueSeverity.Critical => ("严重", CriticalBrush),
            ModIssueSeverity.Warning => ("警告", WarningBrush),
            _ => ("提示", InfoBrush)
        };

        var header = new DockPanel { LastChildFill = true };
        var severity = new TextBlock
        {
            Text = label,
            Foreground = brush,
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 8, 0)
        };
        DockPanel.SetDock(severity, Dock.Left);
        header.Children.Add(severity);

        var title = new TextBlock
        {
            Text = finding.Title,
            Foreground = TitleBrush,
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        header.Children.Add(title);

        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(header);

        var suggestion = FirstLine(finding.Suggestion);
        if (suggestion.Length > 0)
        {
            var line = new TextBlock
            {
                Text = "建议：" + Shorten(suggestion, 140),
                Foreground = SubBrush,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap
            };
            ToolTip.SetTip(line, finding.Suggestion);
            stack.Children.Add(line);
        }

        return new Border
        {
            BorderBrush = brush,
            BorderThickness = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(9, 0, 0, 0),
            Child = stack
        };
    }

    private static (CrashAnalysis? Analysis, string Source, string? Error) AnalyzeReport(FileInfo file, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        IReadOnlyList<VersionInfo> versions = LauncherApp.I.Initialized
            ? LauncherApp.I.Versions.Versions
            : Array.Empty<VersionInfo>();

        var owner = FindOwningInstance(file, versions);
        var context = owner ?? FindRecentInstance(versions);
        ct.ThrowIfCancellationRequested();

        // 报告就在实例的 crash-reports 里，而且是最新一份：交给分析器连日志和 Mod 一起看。
        if (owner is not null)
        {
            try
            {
                var gameDir = GetGameDirSafe(owner);
                var latest = CrashAnalyzer.FindLatestCrashReport(gameDir, DateTime.UnixEpoch);
                if (!string.IsNullOrEmpty(latest) && SamePath(latest, file.FullName))
                {
                    var analysis = CrashAnalyzer.Analyze(owner.Id, gameDir, owner.Loader, owner.MinecraftVersion,
                        includeMods: true, sinceUtc: file.LastWriteTimeUtc);
                    return (analysis, owner.DisplayName, null);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("按实例分析崩溃报告失败：" + ex.Message);
            }
        }

        ct.ThrowIfCancellationRequested();
        // 数据目录里的副本、或者不是最新那份：只拿这份原文分析，别让分析器去读别的报告。
        return AnalyzeTextOnly(file, context, owner is null ? "" : owner.DisplayName, ct);
    }

    /// <summary>分析器只认 &lt;gameDir&gt;/crash-reports 里的 crash-*.txt，先摆一份只有原文的临时目录。</summary>
    private static (CrashAnalysis? Analysis, string Source, string? Error) AnalyzeTextOnly(FileInfo file, VersionInfo? context,
        string source, CancellationToken ct)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "Vermilune", "crash-analysis-" + Guid.NewGuid().ToString("N"));
        try
        {
            var crashDir = Path.Combine(tempRoot, "crash-reports");
            Directory.CreateDirectory(crashDir);
            File.Copy(file.FullName, Path.Combine(crashDir, "crash-selected.txt"), true);
            ct.ThrowIfCancellationRequested();

            var analysis = CrashAnalyzer.Analyze(
                context?.Id ?? "manual",
                tempRoot,
                context?.Loader ?? LoaderKind.Unknown,
                context?.MinecraftVersion ?? "",
                includeMods: false);
            return (analysis, source, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return (null, "", ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
    }

    private static VersionInfo? FindOwningInstance(FileInfo file, IReadOnlyList<VersionInfo> versions)
    {
        if (versions.Count == 0) return null;
        var full = Path.GetFullPath(file.FullName);

        // 1) 报告直接躺在某个实例的 crash-reports 里
        foreach (var version in versions)
        {
            var gameDir = GetGameDirSafe(version);
            if (string.IsNullOrEmpty(gameDir)) continue;
            try
            {
                var crashDir = Path.GetFullPath(Path.Combine(gameDir, "crash-reports"));
                if (full.StartsWith(crashDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return version;
            }
            catch { }
        }

        // 2) 数据目录 reports 下面可能按实例分过文件夹，目录名对得上也算
        try
        {
            var reportsRoot = Path.GetFullPath(AppPaths.CrashDir);
            if (full.StartsWith(reportsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var relative = Path.GetRelativePath(reportsRoot, full);
                var segments = Path.GetDirectoryName(relative)?
                    .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
                foreach (var version in versions)
                {
                    if (segments.Any(segment => string.Equals(segment, version.Id, StringComparison.OrdinalIgnoreCase)))
                        return version;
                }
            }
        }
        catch { }

        return null;
    }

    /// <summary>推断不出报告所属实例时，拿最近启动 / 最近改过的实例当参考，至少把加载器和 MC 版本对上。</summary>
    private static VersionInfo? FindRecentInstance(IReadOnlyList<VersionInfo> versions)
    {
        if (versions.Count == 0) return null;
        try
        {
            var lastGameDir = LauncherApp.I.Launch.LastGameDir;
            if (!string.IsNullOrEmpty(lastGameDir))
            {
                foreach (var version in versions)
                {
                    var gameDir = GetGameDirSafe(version);
                    if (!string.IsNullOrEmpty(gameDir) && SamePath(gameDir, lastGameDir)) return version;
                }
            }

            var lastId = LauncherApp.I.Settings.LastVersion;
            var match = versions.FirstOrDefault(v => string.Equals(v.Id, lastId, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }
        catch { }
        return versions[0];
    }

    private static string GetGameDirSafe(VersionInfo version)
    {
        try
        {
            var instance = InstanceStore.Load(version.Id);
            return LauncherApp.I.Versions.GetGameDir(version.Id, instance, LauncherApp.I.Settings.VersionIsolation);
        }
        catch { return version.Folder; }
    }

    private static bool SamePath(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static string FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0) return trimmed;
        }
        return "";
    }

    private static string Shorten(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (line.Contains("  ", StringComparison.Ordinal)) line = line.Replace("  ", " ");
        return line.Length > max ? line[..max] + "…" : line;
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null) await clipboard.SetTextAsync(ReportBody.Text ?? "");
            ReportTitle.Text = "已复制到剪贴板";
        }
        catch (Exception ex) { ReportBody.Text = "复制失败：" + ex.Message; }
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.CrashDir);
            Process.Start(new ProcessStartInfo { FileName = AppPaths.CrashDir, UseShellExecute = true });
        }
        catch (Exception ex) { ReportBody.Text = "打开目录失败：" + ex.Message; }
        Reload();
    }
}
