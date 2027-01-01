using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MROToolkit.Desktop;

public static class MiuixSwitchMotion
{
    // Miuix Switch uses a 20 DIP thumb within a 28 DIP track.
    private const double NormalScale = 20.0 / 28;
    private const double HoverScale = NormalScale * 1.127;
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(700);
    private static readonly IEasingFunction PositionSpring = CreateSpring(0.6, 2 * Math.PI / 0.346);
    private static readonly IEasingFunction ScaleSpring = CreateSpring(0.6, Math.Sqrt(987));
    private static readonly IEasingFunction TrackSpring = CreateSpring(0.99, Math.Sqrt(438.6));

    private static IEasingFunction CreateSpring(double damping, double frequency)
    {
        SpringEase easing = new(damping, frequency) { EasingMode = EasingMode.EaseIn };
        easing.Freeze();
        return easing;
    }

    // Miuix folmeSpring damping/response mapped to a WPF damped oscillator.
    private sealed class SpringEase : EasingFunctionBase
    {
        private readonly double _damping;
        private readonly double _frequency;

        internal SpringEase(double damping, double frequency)
        {
            _damping = damping;
            _frequency = frequency;
        }

        protected override Freezable CreateInstanceCore() => new SpringEase(_damping, _frequency);

        protected override double EaseInCore(double normalizedTime) =>
            Response(normalizedTime * Duration.TotalSeconds) / Response(Duration.TotalSeconds);

        private double Response(double time)
        {
            double oscillation = _frequency * Math.Sqrt(1 - _damping * _damping);
            return 1 - Math.Exp(-_damping * _frequency * time)
                * (Math.Cos(oscillation * time) + _damping * _frequency / oscillation * Math.Sin(oscillation * time));
        }
    }
    private static readonly ConditionalWeakTable<CheckBox, SwitchState> States = new();

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(MiuixSwitchMotion),
        new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) =>
        (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) =>
        element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not CheckBox box)
        {
            return;
        }

        if (args.NewValue is true)
        {
            if (States.TryGetValue(box, out _))
            {
                return;
            }
            SwitchState state = new(box);
            States.Add(box, state);
            state.Attach();
            return;
        }

        if (States.TryGetValue(box, out SwitchState? existing))
        {
            existing.Detach();
            States.Remove(box);
        }
    }

    private sealed class SwitchState
    {
        private readonly CheckBox _box;
        private FrameworkElement? _knob;
        private FrameworkElement? _track;
        private ScaleTransform? _scale;
        private TranslateTransform? _translate;
        private double _travel;
        private UIElement? _onTrack;

        internal SwitchState(CheckBox box)
        {
            _box = box;
        }

        internal void Attach()
        {
            _box.Loaded += OnLoaded;
            _box.Unloaded += OnUnloaded;
            _box.MouseEnter += OnMouseStateChanged;
            _box.MouseLeave += OnMouseStateChanged;
            _box.MouseLeftButtonDown += OnMouseButtonStateChanged;
            _box.MouseLeftButtonUp += OnMouseButtonStateChanged;
            _box.LostMouseCapture += OnMouseStateChanged;
            _box.KeyDown += OnKeyStateChanged;
            _box.KeyUp += OnKeyStateChanged;
            _box.LostKeyboardFocus += OnLostKeyboardFocus;
            _box.Checked += OnCheckedChanged;
            _box.Unchecked += OnCheckedChanged;
            _box.Indeterminate += OnCheckedChanged;
            _box.IsEnabledChanged += OnEnabledChanged;
            if (_box.IsLoaded)
            {
                BindTemplateParts();
            }
        }

        internal void Detach()
        {
            _box.Loaded -= OnLoaded;
            _box.Unloaded -= OnUnloaded;
            _box.MouseEnter -= OnMouseStateChanged;
            _box.MouseLeave -= OnMouseStateChanged;
            _box.MouseLeftButtonDown -= OnMouseButtonStateChanged;
            _box.MouseLeftButtonUp -= OnMouseButtonStateChanged;
            _box.LostMouseCapture -= OnMouseStateChanged;
            _box.KeyDown -= OnKeyStateChanged;
            _box.KeyUp -= OnKeyStateChanged;
            _box.LostKeyboardFocus -= OnLostKeyboardFocus;
            _box.Checked -= OnCheckedChanged;
            _box.Unchecked -= OnCheckedChanged;
            _box.Indeterminate -= OnCheckedChanged;
            _box.IsEnabledChanged -= OnEnabledChanged;
            ClearTemplateParts();
        }

        private void OnLoaded(object sender, RoutedEventArgs e) => BindTemplateParts();

        private void OnUnloaded(object sender, RoutedEventArgs e) => ClearTemplateParts();

        private void BindTemplateParts()
        {
            _box.ApplyTemplate();
            _onTrack = _box.Template?.FindName("PART_OnTrack", _box) as UIElement;
            _track = _box.Template?.FindName("PART_Track", _box) as FrameworkElement;
            _knob = _box.Template?.FindName("PART_Knob", _box) as FrameworkElement;
            if (_track == null || _knob == null)
            {
                ClearTemplateParts();
                return;
            }

            double trackWidth = double.IsNaN(_track.Width) ? _track.ActualWidth : _track.Width;
            double knobWidth = double.IsNaN(_knob.Width) ? _knob.ActualWidth : _knob.Width;
            _travel = Math.Max(0, trackWidth - knobWidth);
            _knob.RenderTransformOrigin = new Point(0.5, 0.5);
            _scale = new ScaleTransform(NormalScale, NormalScale);
            _translate = new TranslateTransform(_box.IsChecked == true ? _travel : 0, 0);
            TransformGroup group = new();
            group.Children.Add(_scale);
            group.Children.Add(_translate);
            _knob.RenderTransform = group;
            Update(animate: false);
        }

        private void ClearTemplateParts()
        {
            _scale?.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scale?.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _translate?.BeginAnimation(TranslateTransform.XProperty, null);
            _onTrack?.BeginAnimation(UIElement.OpacityProperty, null);
            _onTrack = null;
            _track = null;
            _knob = null;
            _scale = null;
            _translate = null;
        }

        private void OnMouseStateChanged(object sender, MouseEventArgs e) => Update(animate: true);

        private void OnMouseButtonStateChanged(object sender, MouseButtonEventArgs e) => Update(animate: true);

        private void OnKeyStateChanged(object sender, KeyEventArgs e) => Update(animate: true);

        private void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => Update(animate: true);

        private void OnCheckedChanged(object sender, RoutedEventArgs e) => Update(animate: true);

        private void OnEnabledChanged(object sender, DependencyPropertyChangedEventArgs e) => Update(animate: true);

        private void Update(bool animate)
        {
            if (_scale == null || _translate == null)
            {
                return;
            }

            animate &= _box.IsVisible && SystemParameters.ClientAreaAnimation;
            double targetScale = _box.IsEnabled && (_box.IsPressed || _box.IsMouseOver)
                ? HoverScale : NormalScale;
            double targetX = _box.IsChecked == true ? _travel : 0;
            Animate(_scale, ScaleTransform.ScaleXProperty, targetScale, animate, ScaleSpring);
            Animate(_scale, ScaleTransform.ScaleYProperty, targetScale, animate, ScaleSpring);
            Animate(_translate, TranslateTransform.XProperty, targetX, animate, PositionSpring);
            if (_onTrack != null)
                Animate(_onTrack, UIElement.OpacityProperty, _box.IsChecked == true ? 1 : 0, animate, TrackSpring);
        }

        private static void Animate(IAnimatable transform, DependencyProperty property, double target, bool animate, IEasingFunction easing)
        {
            double current = (double)((DependencyObject)transform).GetValue(property);
            transform.BeginAnimation(property, null);
            ((DependencyObject)transform).SetValue(property, target);
            if (!animate || Math.Abs(current - target) < 0.001)
            {
                return;
            }

            DoubleAnimation animation = new(current, target, Duration)
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };
            transform.BeginAnimation(property, animation);
        }
    }
}
