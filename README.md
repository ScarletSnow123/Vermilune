# Vermilune Legacy

> ## 🚀 新版在这里 → **[Vermilune Aurora](https://github.com/ScarletSnow123/Vermilune-Launcher-Aurora)**
>
> 这是原来的 WPF 实现，已转为参考版本（Legacy）。
> 日常使用、新功能、后续更新都在 Avalonia 重写版 **Aurora** 里：
> **https://github.com/ScarletSnow123/Vermilune-Launcher-Aurora**
>
> 两个版本功能保持一致；旧版（本仓库）版本号是 `1.3.13`，新版 Aurora 是 `v1.0.1`。新功能会在两边同步。

Vermilune 启动器的 WPF 实现：无边框窗口、自定义导航栏、实例管理、Mod / 资源包 / 存档 / 光影管理、
Modrinth 搜索安装、微软登录、一键开服、实例同步、壁纸（静态 / GIF / HTML / 壁纸引擎预览）等。

## 构建

需要 .NET 10 SDK 和 Windows。

```powershell
dotnet build Vermilune.csproj -c Release
```

## 打包单文件 exe

```powershell
.\build-exe.ps1                     # 输出到 ..\exe\Vermilune_legacy.exe
.\build-exe.ps1 -OutDir D:\somewhere
```

默认产物约 4 MB，依赖 .NET 10 桌面运行时。

## 运行

- 启动时找 `--data-dir`、exe 同级的 `launcher.json` 或 `Vermilune/launcher.json`，以及往上三层；
- 都没有才在 exe 同级创建 `Vermilune/` 数据目录。

## 许可

见 [LICENSE](LICENSE)、[NOTICE](NOTICE) 和 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。