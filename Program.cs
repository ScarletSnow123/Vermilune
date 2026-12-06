using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Vermilune.Core;

namespace Vermilune.Avalonia;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // 开发/调试：允许把数据目录指到别处（--data-dir <path> 或 VERMILUNE_DATA_DIR）
        var dataDir = args.SkipWhile(a => a != "--data-dir").Skip(1).FirstOrDefault()
                      ?? Environment.GetEnvironmentVariable("VERMILUNE_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(dataDir)) AppPaths.UseDataDir(Path.GetFullPath(dataDir));

        if (args.Contains("--server-test"))
        {
            ServerTest().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--modsearch-test"))
        {
            ModSearchTest().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--selftest"))
        {
            SelfTest();
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>真开一次服：起进程、等 Ready、再关掉。</summary>
    private static async Task ServerTest()
    {
        AppPaths.EnsureInitialized();
        await LauncherApp.I.InitializeAsync();
        await LauncherApp.I.EnsureJavaAsync();

        var version = LauncherApp.I.Versions.Versions
            .FirstOrDefault(v => v.Loader is LoaderKind.Vanilla or LoaderKind.Fabric);
        if (version is null) { Console.WriteLine("fail: 没有原版实例"); Environment.Exit(2); }

        Console.WriteLine($"using {version.Id} / java {LauncherApp.I.Java.All.Count} 个");
        var ready = new TaskCompletionSource<bool>();
        LauncherApp.I.Server.Ready += () => ready.TrySetResult(true);
        LauncherApp.I.Server.LogReceived += line =>
        {
            if (line.Contains("Done") || line.Contains("完成") || line.Contains("For help"))
                Console.WriteLine("LOG " + line);
        };

        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            await LauncherApp.I.Server.StartAsync(version, 1024, 25566, true, false, null, cts.Token);
            Console.WriteLine("started, waiting ready…");
            var done = await Task.WhenAny(ready.Task, Task.Delay(TimeSpan.FromSeconds(90)));
            Console.WriteLine($"ready={ready.Task.IsCompleted} running={LauncherApp.I.Server.IsRunning} " +
                              $"local={LauncherApp.I.Server.LocalAddress}");
            Console.WriteLine("port test: " + await LauncherApp.I.Server.TestLocalPortAsync());
            await LauncherApp.I.Server.StopAsync();
            Console.WriteLine("stopped, running=" + LauncherApp.I.Server.IsRunning);
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL " + ex.Message);
        }
        Environment.Exit(0);
    }

    private static async Task ModSearchTest()
    {
        AppPaths.EnsureInitialized();
        await LauncherApp.I.InitializeAsync();
        try
        {
            var results = await LauncherApp.I.Modrinth.SearchAsync(Vermilune.Core.ResourceType.Mod,
                "sodium", "1.21.1", "fabric", 0, System.Threading.CancellationToken.None);
            Console.WriteLine($"results={results.Count}");
            foreach (var r in results.Take(3))
            {
                var files = await LauncherApp.I.Modrinth.GetFilesAsync(r, "1.21.1", "fabric", System.Threading.CancellationToken.None);
                Console.WriteLine($"- {r.DisplayTitle} files={files.Count} first={files.FirstOrDefault()?.FileName}");
            }
        }
        catch (Exception ex) { Console.WriteLine("fail: " + ex.Message); }
        Environment.Exit(0);
    }

    /// <summary>无界面自检：确认移植过来的 Core 能在 Avalonia 宿主里跑起来。</summary>
    private static void SelfTest()
    {
        var failures = 0;
        void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(detail.Length > 0 ? " — " + detail : "")}");
            if (!ok) failures++;
        }

        AppPaths.EnsureInitialized();
        Check("数据目录", Directory.Exists(AppPaths.DataDir), AppPaths.DataDir);

        var settings = SettingsStore.Load();
        Check("设置读取", settings is not null, $"HomeLayout={settings.HomeLayout}, 内存={settings.MemoryMb}MB");

        AnimationFps.Initialize(settings.UiFrameRate);
        Check("动画帧率", AnimationFps.Ui is 30 or 60, $"{AnimationFps.Ui} fps");

        var skinDir = Path.Combine(AppPaths.DataDir, "Skins");
        var skin = Directory.Exists(skinDir)
            ? Directory.GetFiles(skinDir, "*.png").FirstOrDefault()
            : null;
        if (skin is not null)
        {
            // 皮肤校验要解码位图，得有图形平台；无界面自检时按跳过处理。
            if (global::Avalonia.Application.Current is null)
            {
                Console.WriteLine("skip 皮肤校验 — 没有图形平台");
            }
            else
            {
                var valid = SkinService.ValidateSkin(skin, out var error);
                Check("皮肤校验", valid, valid ? Path.GetFileName(skin) : error);
            }
        }
        Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
        Environment.Exit(failures == 0 ? 0 : 1);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
