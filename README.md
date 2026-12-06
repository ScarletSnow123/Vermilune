# Vermilune · Avalonia

Vermilune 启动器的 **Avalonia 重写版**，和 WPF 版并行开发、功能对齐。

- 稳定版 / 参考实现：[Vermilune-Launcher](https://github.com/ScarletSnow123/Vermilune-Launcher)
- 本仓库：[Vermilune-Launcher-Ava](https://github.com/ScarletSnow123/Vermilune-Launcher-Ava)
- 版本号带 `-ava` 后缀的是重写版，别跟 WPF 版装混

## 为什么重写

WPF 的动画时钟锁在约 60Hz，自定义无边框窗口还得走分层窗口（软件合成），想要的流畅度和视觉密度做不出来。Avalonia 走 Skia/GPU 渲染、跟着显示器刷新率走，C# 和 XAML 的既有能力也都还在，所以拿它重写。

## 现在能干什么

- 无边框窗口，左边导航栏悬停才展开，右边一列刻度导轨标着页码；J/K 翻页，数字键直达。
- 配色、字体、控件样式归在一套主题里，换强调色、关动画随时生效。
- 启动页读的是真实数据——本机实例、账号、内存设置，旁边是皮肤渲染的小人；微软账号走设备码登录，皮肤和披风跟着账号走。
- 设置分外观、启动、下载、数据、高级五块，能改的都真会写进去。
- 版本页管实例：重命名、复制、删除，进实例设置调内存和隔离；MODS、资源包、存档、光影分栏看，能从 Modrinth 搜了直接装。
- 下载页是统一的任务中心，装版本、装资源都排进去，能暂停也能取消；安装向导支持原版，也带 Fabric / Forge / Quilt。
- 联机页能就地开服，顺手找路由器要 UPnP 端口映射，服务器日志实时刷。
- 同步页把按键、游戏设置、语言、资源包、Xaero / JourneyMap 地图、光影从一个实例搬到别的实例。
- 报错页列崩溃报告，能看正文、复制内容；更多页有版本信息、诊断包、更新检查和调试面板。
- 壁纸能放 GIF / 动态 WebP（SkiaSharp 逐帧解）和 HTML / Web 页面（离屏 WebView2 抓帧，实现在 `WebHost/`），也会读 Wallpaper Engine 的当前壁纸。

## 还差什么

- 壁纸引擎的 3D 场景（scene）还没真跑起来，现在只拿包里的预览图顶替，有动图就播动图，本质还是 2D。
- 实例之间的数据同步是整份拷贝，没有增量也没有断点续传，断了从头来，没变的文件也会被重写。
- 还没有多语言，界面文案都直接写在 XAML 和代码里。

## 构建与运行

```bash
dotnet build Vermilune.Avalonia.csproj -c Release
dotnet run --project Vermilune.Avalonia.csproj
```

## 功能同步约定

WPF 版是参考实现，新功能先在那边落地，再搬到 Avalonia 这边；两边版本号一一对应，Avalonia 版带 `-ava` 后缀。除了动画实现、控件行为这类 UI 技术栈差异，功能与交互要保持一致。

## 许可

原创代码采用 [MIT License](LICENSE)。第三方素材与参考实现的授权见主仓库的 NOTICE。
