using System.Windows;
using System.Windows.Media.Animation;

namespace Vermilune.Core;

/// <summary>
/// 界面动画帧率。WPF 的动画时钟默认 60Hz，这里通过覆盖 <see cref="Timeline.DesiredFrameRateProperty"/>
/// 的默认值全局生效：120 只在高刷新率屏幕上有区别，30 可以明显省电。
/// 必须在任何动画对象创建之前调用，所以改了设置要重启启动器。
/// </summary>
public static class AnimationFps
{
    public static int Ui { get; private set; } = 60;
    private static bool _applied;

    public static void Initialize(int fps)
    {
        if (_applied) return;   // 元数据只能覆盖一次，改了设置要重启
        _applied = true;
        // WPF 动画上限就是 60：120 档已经下线，旧配置里残留的 120 按 60 处理
        Ui = fps == 30 ? 30 : 60;
        try
        {
            Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline),
                new FrameworkPropertyMetadata(Ui));
        }
        catch (Exception ex)
        {
            Log.Warn("设置界面动画帧率失败：" + ex.Message);
        }
    }

    /// <summary>动态壁纸每帧的最小间隔。</summary>
    public static TimeSpan WallpaperInterval(int fps)
    {
        var target = fps is 15 or 30 or 60 ? fps : 30;
        return TimeSpan.FromMilliseconds(1000.0 / target);
    }
}
