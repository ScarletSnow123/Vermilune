# Vermilune 启动器

Minecraft 启动器，两套界面：

| 目录 | 版本 | 说明 |
|---|---|---|
| [`Vermilune_legacy/`](Vermilune_legacy/) | `v1.3.114514` | 原来的 WPF |
| [`Vermilune_Aurora/`](Vermilune_Aurora/) | `v1.3.114514-aurora` | Avalonia 重写版，代号 Aurora |

## 构建

两边都是 .NET 10 项目，可以分别构建，互不影响：

```powershell
# WPF 版
dotnet build Vermilune_legacy/Vermilune.csproj -c Release   # 输出 Vermilune_legacy.exe

# Avalonia 版
dotnet build Vermilune_Aurora/Vermilune.Avalonia.csproj -c Release   # 输出 Vermilune.exe
```

两个版本都可以打成一个单文件 exe（依赖 .NET 10 桌面运行时，体积小）：

```powershell
.\build-exe.ps1              # 默认输出到 ..\exe
.\build-exe.ps1 -OutDir D:\somewhere
```

产物：`Vermilune_Aurora.exe`（约 26 MB）和 `Vermilune_legacy.exe`（约 4 MB），都依赖 .NET 10 桌面运行时。想要不依赖运行时的便携版，可以给 `dotnet publish` 加 `--self-contained true -p:EnableCompressionInSingleFile=true`，Aurora 约 60 MB。

## 运行

- **旧版（Vermilune_legacy.exe）**：exe 放在任意目录，同级会生成/读取 `Vermilune/` 数据目录；
- **新版（Vermilune.exe）**：启动时依次找 `--data-dir`、`VERMILUNE_DATA_DIR`、exe 同级的 `launcher.json` 或 `Vermilune/launcher.json`，以及往上三层的同样位置；都没有才用 `Vermilune/` 子目录。把单独的 exe 丢进现有启动器目录或它的子目录都能直接读到现有配置。

数据目录里放 `launcher.json`、`instances/`、`cache/`、`logs/`、`reports/`，游戏本体默认找 exe 同级或上级的 `.minecraft`。

## 发布目录

把两个单文件 exe 放在同一个目录、旁边放 `Vermilune/` 数据目录即可：

```
exe/
├── Vermilune_Aurora.exe    新版（Aurora）
├── Vermilune_legacy.exe    旧版（WPF）
└── Vermilune/              数据目录（launcher.json、Skins、cache…）
```

两个 exe 都会优先用同级 `Vermilune/` 里的配置，往上三层也能找到。

## 版本与标签

- WPF 版：`v1.3.12` 这类标签；
- Aurora 版：`v1.3.12-aurora` 这类标签；
- 两边版本号一一对应，功能差异只在实现方式，不在功能表。

## 许可

见 [LICENSE](LICENSE)、[NOTICE](NOTICE) 和 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。
