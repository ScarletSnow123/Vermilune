# Vermilune

一个使用 **.NET 10 + WPF** 编写的 Windows Minecraft 启动器

> UI 正在用 Avalonia 重写，见 [Vermilune-Launcher-Ava](https://github.com/ScarletSnow123/Vermilune-Launcher-Ava)。两个版本并行维护、功能保持一致。

<p align="center">
  <img src="screenshots/launch-ring.png" width="72%" alt="Vermilune 主页" />
</p>

## 截图

<p align="center">
  <img src="screenshots/versions-dark.png" width="49%" alt="版本管理 深色" />
  <img src="screenshots/versions-light.png" width="49%" alt="版本管理 浅色" />
</p>
<p align="center">
  <img src="screenshots/more-dark.png" width="49%" alt="更多 深色" />
  <img src="screenshots/more-light.png" width="49%" alt="更多 浅色" />
</p>

## 环境要求

- Windows 10 / 11 x64
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- 联网用于版本清单、资源下载与 Microsoft 登录

## 构建

```bash
git clone <repo-url>
cd Vermilune

dotnet build Vermilune.csproj -c Release

dotnet publish Vermilune.csproj -c Release -r win-x64 \
  --self-contained false \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:DebugType=none \
  -o publish
```

## Avalonia 重写版

本仓库是项目的 **WPF 参考实现**（稳定版）。UI 正在用 Avalonia 重写，两个版本并行开发：

| | 本仓库（WPF） | [Vermilune-Launcher-Ava](https://github.com/ScarletSnow123/Vermilune-Launcher-Ava) |
|---|---|---|
| 角色 | 参考实现、稳定版 | 重写版、开发中 |
| 版本线 | `1.3.x` | `1.3.x-ava` |
| 渲染 | WPF，动画约 60Hz | Avalonia（Skia/GPU），跟随刷新率 |
| 状态 | 功能完整 | 外壳与主题已可用，页面与 Core 移植中 |

**迁移规则**

1. WPF 版是参考实现：新功能先在这里落地，再同步到 Avalonia 版；
2. 每次功能更新两边都要有对应实现，不允许只更新一边；
3. 版本号一一对应：WPF `1.3.x` ↔ Avalonia `1.3.x-ava`；
4. 只有 UI 技术栈差异（动画实现、控件行为）可以不同，功能与交互结果必须一致。

功能对照表（每个功能在两个版本中的进度）维护在 [Avalonia 仓库的 README](https://github.com/ScarletSnow123/Vermilune-Launcher-Ava#功能对照表)，发版前按表核对。

WPF 版会继续维护，直到 Avalonia 版功能对齐后才切换主线。

## 数据目录

程序首次运行后会在 exe 同级创建 `Vermilune` 文件夹：

```
Vermilune/
├─ launcher.json        # 设置
├─ logs/                # 日志
├─ Pictures/            # 自定义背景
├─ Skins/               # 本地皮肤库
│  └─ models.json       # Steve / Alex 模型记录
└─ cache/               # 资源与图标缓存
```

## 项目结构

```
Core/                   # 版本、下载、启动、账号、皮肤、Mod 分析
UI/Pages/               # 启动页、下载页、版本页、设置页等
UI/Controls/            # 3D 皮肤预览、异步图片等控件
UI/Dialogs/             # 登录、皮肤、披风、提示弹窗
Assets/                 # 图标与主页插图
```

## 说明

- 本项目不是 PCL 官方项目，与 PCL 作者无隶属关系。
- Minecraft 客户端、资源与 Mod 的版权归 Mojang Studios 及对应作者所有。

## 鸣谢

- [龙腾猫跃](https://meloong.com/)：PCL 作者。本项目部分代码参考了 [Plain Craft Launcher](https://github.com/Meloong-Git/PCL)。
- [SkinPilot](https://github.com/TsukaStore/SkinPilot)：3D 皮肤的模型尺寸、贴图盒、六面 UV 与内外层膨胀量参考其 `src/preview/skinGeometry.ts`。
- 主页 Satori 插图版权归原作者所有，仅用于界面展示。

## 许可

本项目原创代码采用 [MIT License](LICENSE)。

参考 PCL 的实现与 `Assets` 中的第三方素材不在 MIT 授权范围内，详见 [NOTICE](NOTICE)。PCL 使用《PCL 分发有限许可》，并非标准开源许可证；涉及相关部分时请阅读并遵守 [PCL 的许可要求](https://github.com/Meloong-Git/PCL/blob/master/LICENCE)。

