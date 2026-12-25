using DynamicIsland.UI.Animations;
using DynamicIsland.UI.Converters;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DynamicIsland.UI.Controls;

public sealed partial class WaveformVisualizer : UserControl
{
    private CompositionAnimationEngine? _engine;

    public static readonly DependencyProperty IsPlayingProperty =
        DependencyProperty.Register(nameof(IsPlaying), typeof(bool), typeof(WaveformVisualizer),
            new PropertyMetadata(false, OnPropertyChanged));

    public static readonly DependencyProperty AccentHexProperty =
        DependencyProperty.Register(nameof(AccentHex), typeof(string), typeof(WaveformVisualizer),
            new PropertyMetadata("#FF4F9CFF", OnPropertyChanged));

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public string AccentHex
    {
        get => (string)GetValue(AccentHexProperty);
        set => SetValue(AccentHexProperty, value);
    }

    public WaveformVisualizer()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateAnimation();
    }

    public void AttachAnimationEngine(CompositionAnimationEngine engine)
    {
        _engine = engine;
        UpdateAnimation();
    }

    private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is WaveformVisualizer control)
        {
            control.UpdateColors();
            control.UpdateAnimation();
        }
    }

    private void UpdateColors()
    {
        if (HexToBrushConverter.TryParseHex(AccentHex, out var color))
        {
            var brush = new SolidColorBrush(color);
            Bar1.Background = brush;
            Bar2.Background = brush;
            Bar3.Background = brush;
            Bar4.Background = brush;
        }
    }

    private void UpdateAnimation()
    {
        if (_engine is null || !IsLoaded) return;
        _engine.AnimateWaveformBar(Bar1, 0, IsPlaying);
        _engine.AnimateWaveformBar(Bar2, 1, IsPlaying);
        _engine.AnimateWaveformBar(Bar3, 2, IsPlaying);
        _engine.AnimateWaveformBar(Bar4, 3, IsPlaying);
    }
}
