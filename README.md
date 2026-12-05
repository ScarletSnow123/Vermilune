# Vermilune · Avalonia

Vermilune 启动器的 **Avalonia UI 重写版**，与 WPF 版并行开发。

- 参考实现（稳定版）：[Vermilune-Launcher](https://github.com/ScarletSnow123/Vermilune-Launcher)（.NET 10 + WPF）
- 本仓库：.NET 10 + [Avalonia](https://avaloniaui.net/) 11.3，版本线 **`1.3.x-ava`**

## 为什么重写

WPF 的动画时钟被锁在约 60Hz，且自定义窗口需要分层窗口（软件合成），做不出想要的流畅度与视觉密度。Avalonia 走 Skia/GPU 渲染、跟随显示器刷新率，同时保留 C# 与 XAML 的既有能力

## 构建与运行

```bash
dotnet build Vermilune.Avalonia.csproj -c Release
dotnet run --project Vermilune.Avalonia.csproj
```

离屏截图（调试用）：

```bash
Vermilune.Avalonia.exe --shot
```

## 功能同步约定

两个版本**功能保持一致**，规则如下：

1. WPF 版是参考实现，新功能先在 WPF 版落地，再同步到本仓库；
2. 每次功能更新，两边都要有对应实现，不允许只更新一边；
3. 版本号一一对应：WPF `1.3.x` ↔ Avalonia `1.3.x-ava`；
4. 只有 UI 技术栈差异（动画实现、控件行为）可以不同，功能与交互结果必须一致。

## 许可

原创代码采用 [MIT License](LICENSE)。第三方素材与参考实现的授权见主仓库的 NOTICE。
