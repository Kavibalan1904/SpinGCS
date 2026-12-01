using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SpinGCS.App.ViewModels.Pages;

namespace SpinGCS.App.Helpers;

/// <summary>
/// Attached behavior enabling smooth drag-and-drop positioning of <see cref="ProbeOverlayViewModel"/>
/// widgets inside a Canvas when layout editing is enabled.
/// </summary>
public static class OverlayDragHelper
{
    public static readonly DependencyProperty IsDraggableProperty =
        DependencyProperty.RegisterAttached(
            "IsDraggable",
            typeof(bool),
            typeof(OverlayDragHelper),
            new PropertyMetadata(false, OnIsDraggableChanged));

    public static bool GetIsDraggable(DependencyObject obj) => (bool)obj.GetValue(IsDraggableProperty);
    public static void SetIsDraggable(DependencyObject obj, bool value) => obj.SetValue(IsDraggableProperty, value);

    public static readonly DependencyProperty IsTargetDraggableProperty =
        DependencyProperty.RegisterAttached(
            "IsTargetDraggable",
            typeof(bool),
            typeof(OverlayDragHelper),
            new PropertyMetadata(false, OnIsTargetDraggableChanged));

    public static bool GetIsTargetDraggable(DependencyObject obj) => (bool)obj.GetValue(IsTargetDraggableProperty);
    public static void SetIsTargetDraggable(DependencyObject obj, bool value) => obj.SetValue(IsTargetDraggableProperty, value);

    private static bool _isDraggingTarget;

    private static void OnIsTargetDraggableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        if ((bool)e.NewValue)
        {
            element.MouseLeftButtonDown += OnTargetMouseDown;
            element.MouseMove += OnTargetMouseMove;
            element.MouseLeftButtonUp += OnTargetMouseUp;
        }
        else
        {
            element.MouseLeftButtonDown -= OnTargetMouseDown;
            element.MouseMove -= OnTargetMouseMove;
            element.MouseLeftButtonUp -= OnTargetMouseUp;
        }
    }

    private static void OnTargetMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not ProbeOverlayViewModel vm) return;
        var canvas = FindParentCanvas(element);
        if (canvas == null) return;
        _dragStartPoint = e.GetPosition(canvas);
        _startXPercent = vm.TargetXPercent;
        _startYPercent = vm.TargetYPercent;
        _isDraggingTarget = true;
        element.CaptureMouse();
        e.Handled = true;
    }

    private static void OnTargetMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingTarget || sender is not FrameworkElement element || element.DataContext is not ProbeOverlayViewModel vm) return;
        var canvas = FindParentCanvas(element);
        if (canvas == null || canvas.ActualWidth <= 1 || canvas.ActualHeight <= 1) return;
        Point current = e.GetPosition(canvas);
        double dx = current.X - _dragStartPoint.X;
        double dy = current.Y - _dragStartPoint.Y;
        vm.TargetXPercent = Math.Clamp(_startXPercent + (dx / canvas.ActualWidth), 0.01, 0.99);
        vm.TargetYPercent = Math.Clamp(_startYPercent + (dy / canvas.ActualHeight), 0.01, 0.99);
        vm.UpdatePixelPosition(canvas.ActualWidth, canvas.ActualHeight);
    }

    private static void OnTargetMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingTarget || sender is not FrameworkElement element) return;
        _isDraggingTarget = false;
        element.ReleaseMouseCapture();
        e.Handled = true;
    }

    public static readonly DependencyProperty TrackCanvasSizeProperty =
        DependencyProperty.RegisterAttached(
            "TrackCanvasSize",
            typeof(bool),
            typeof(OverlayDragHelper),
            new PropertyMetadata(false, OnTrackCanvasSizeChanged));

    public static bool GetTrackCanvasSize(DependencyObject obj) => (bool)obj.GetValue(TrackCanvasSizeProperty);
    public static void SetTrackCanvasSize(DependencyObject obj, bool value) => obj.SetValue(TrackCanvasSizeProperty, value);

    private static void OnTrackCanvasSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        if ((bool)e.NewValue)
        {
            element.Loaded += OnCanvasSizeUpdated;
            element.SizeChanged += OnCanvasSizeUpdated;
        }
        else
        {
            element.Loaded -= OnCanvasSizeUpdated;
            element.SizeChanged -= OnCanvasSizeUpdated;
        }
    }

    private static void OnCanvasSizeUpdated(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            var vm = element.DataContext as MeasureViewModel
                ?? (element.DataContext as VisualGaugeViewModel)?.Measure;
            vm?.UpdateDrawingCanvasSize(element.ActualWidth, element.ActualHeight);
        }
    }

    private static Point _dragStartPoint;
    private static double _startXPercent;
    private static double _startYPercent;
    private static bool _isDragging;

    private static void OnIsDraggableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;

        if ((bool)e.NewValue)
        {
            element.MouseLeftButtonDown += OnMouseLeftButtonDown;
            element.MouseMove += OnMouseMove;
            element.MouseLeftButtonUp += OnMouseLeftButtonUp;
        }
        else
        {
            element.MouseLeftButtonDown -= OnMouseLeftButtonDown;
            element.MouseMove -= OnMouseMove;
            element.MouseLeftButtonUp -= OnMouseLeftButtonUp;
        }
    }

    private static Canvas? FindParentCanvas(DependencyObject child)
    {
        DependencyObject? current = VisualTreeHelper.GetParent(child);
        while (current != null)
        {
            if (current is Canvas canvas) return canvas;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private static void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        if (element.DataContext is not ProbeOverlayViewModel vm) return;

        // Don't hijack clicks on buttons or combo boxes inside the overlay
        if (e.OriginalSource is DependencyObject src)
        {
            DependencyObject? cur = src;
            while (cur != null && cur != element)
            {
                if (cur is System.Windows.Controls.Primitives.ButtonBase || cur is ComboBox)
                    return;
                cur = VisualTreeHelper.GetParent(cur);
            }
        }

        var canvas = FindParentCanvas(element);
        if (canvas == null) return;

        _dragStartPoint = e.GetPosition(canvas);
        _startXPercent = vm.XPercent;
        _startYPercent = vm.YPercent;
        _isDragging = true;
        element.CaptureMouse();
        e.Handled = true;
    }

    private static void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging || sender is not FrameworkElement element) return;
        if (element.DataContext is not ProbeOverlayViewModel vm) return;

        var canvas = FindParentCanvas(element);
        if (canvas == null || canvas.ActualWidth <= 1 || canvas.ActualHeight <= 1) return;

        Point current = e.GetPosition(canvas);
        double dx = current.X - _dragStartPoint.X;
        double dy = current.Y - _dragStartPoint.Y;

        double maxX = Math.Max(0.05, (canvas.ActualWidth - element.ActualWidth) / canvas.ActualWidth);
        double maxY = Math.Max(0.05, (canvas.ActualHeight - element.ActualHeight) / canvas.ActualHeight);

        vm.XPercent = Math.Clamp(_startXPercent + (dx / canvas.ActualWidth), 0.0, maxX);
        vm.YPercent = Math.Clamp(_startYPercent + (dy / canvas.ActualHeight), 0.0, maxY);
        vm.UpdatePixelPosition(canvas.ActualWidth, canvas.ActualHeight);
    }

    private static void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging || sender is not FrameworkElement element) return;
        _isDragging = false;
        element.ReleaseMouseCapture();
        e.Handled = true;
    }
}
