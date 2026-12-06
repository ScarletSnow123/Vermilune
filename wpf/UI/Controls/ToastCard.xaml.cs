using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Vermilune.UI.Controls;

/// <summary>右上角矩形通知：卡片下方带一条走完即自动关闭的倒计时滑条。</summary>
public partial class ToastCard : UserControl
{
    private readonly DispatcherTimer _timer;
    private bool _dismissing;

    public event Action<ToastCard>? Closed;

    public ToastCard(string title, string message, TimeSpan duration, string animationMode)
    {
        InitializeComponent();
        var hasTitle = !string.IsNullOrWhiteSpace(title);
        TitleText.Text = hasTitle ? title : message;
        TitleText.Visibility = hasTitle ? Visibility.Visible : Visibility.Collapsed;
        MessageText.Text = hasTitle ? message : "";
        MessageText.Visibility = hasTitle && !string.IsNullOrWhiteSpace(message) ? Visibility.Visible : Visibility.Collapsed;

        _timer = new DispatcherTimer { Interval = duration };
        _timer.Tick += (_, _) => Dismiss();
        Loaded += (_, _) => Start(duration, animationMode);
        MouseLeftButtonUp += (_, _) => Dismiss();
    }

    private void Start(TimeSpan duration, string mode)
    {
        var fancy = mode == "fancy";
        if (mode != "off")
        {
            var enter = TimeSpan.FromMilliseconds(fancy ? 260 : 160);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, enter) { EasingFunction = ease });
            var move = new TranslateTransform(fancy ? 34 : 18, 0);
            RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(fancy ? 34 : 18, 0, enter) { EasingFunction = ease });
        }

        // 倒计时滑条：宽度线性收缩到 0，时间和自动关闭时间一致。
        BarScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, duration));
        _timer.Start();
    }

    private void Dismiss()
    {
        if (_dismissing) return;
        _dismissing = true;
        _timer.Stop();
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        fade.Completed += (_, _) => Closed?.Invoke(this);
        BeginAnimation(OpacityProperty, fade);
    }
}
