# Vermilune Minecraft Launcher-Legacy

> ## 新版在这喵 → **[Vermilune Aurora](https://github.com/ScarletSnow123/Vermilune-Aurora)**
>
> 这是原来的 WPF 实现，已转为参考版本（Legacy）。

## 构建

需要 .NET 10 SDK 和 Windows。

```powershell
dotnet build Vermilune.csproj -c Release
```

## 打包单文件 exe

```powershell
.\build-exe.ps1                     # 输出到 ..\exe\Vermilune Legacy.exe
.\build-exe.ps1 -OutDir D:\somewhere
```

默认产物约 4 MB，依赖 .NET 10 桌面运行时。

## 运行

- 启动时找 `--data-dir`、exe 同级的 `launcher.json` 或 `Vermilune/launcher.json`，以及往上三层；
- 都没有才在 exe 同级创建 `Vermilune/` 数据目录。

## 许可

见 [LICENSE](LICENSE)、[NOTICE](NOTICE) 和 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。
