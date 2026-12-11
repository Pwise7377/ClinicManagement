using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace ClinicManagement.App.Controls;

// Paint the foundation border over native chrome without taking ownership of the editor or popup.
public sealed class ComboBoxOutline : Adorner
{
    public static readonly DependencyProperty ShowOutlineProperty =
        DependencyProperty.RegisterAttached("ShowOutline", typeof(bool), typeof(ComboBoxOutline),
            new PropertyMetadata(false, OnVisibilityChanged));

    private static readonly DependencyProperty OutlineProperty =
        DependencyProperty.RegisterAttached("Outline", typeof(ComboBoxOutline), typeof(ComboBoxOutline));

    private readonly Border _border = new() { SnapsToDevicePixels = true };

    private ComboBoxOutline(ComboBox comboBox) : base(comboBox)
    {
        IsHitTestVisible = false;
        IsClipEnabled = true;
        Focusable = false;
        _border.SetBinding(Border.BorderBrushProperty, new Binding(nameof(Control.BorderBrush)) { Source = comboBox });
        _border.SetBinding(Border.BorderThicknessProperty, new Binding(nameof(Control.BorderThickness)) { Source = comboBox });
        AddVisualChild(_border);
    }

    public static bool GetShowOutline(ComboBox control) => (bool)control.GetValue(ShowOutlineProperty);
    public static void SetShowOutline(ComboBox control, bool value) => control.SetValue(ShowOutlineProperty, value);

    private static void OnVisibilityChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var control = (ComboBox)sender;
        if ((bool)args.NewValue)
        {
            control.Loaded += OnControlLoaded;
            control.Unloaded += OnControlUnloaded;
            control.IsVisibleChanged += OnControlIsVisibleChanged;
            SyncOutline(control);
        }
        else
        {
            control.Loaded -= OnControlLoaded;
            control.Unloaded -= OnControlUnloaded;
            control.IsVisibleChanged -= OnControlIsVisibleChanged;
            Detach(control);
        }
    }

    private static void OnControlLoaded(object sender, RoutedEventArgs e) =>
        SyncOutline((ComboBox)sender);

    private static void OnControlUnloaded(object sender, RoutedEventArgs e) =>
        Detach((ComboBox)sender);

    private static void OnControlIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        SyncOutline((ComboBox)sender);

    private static void SyncOutline(ComboBox control)
    {
        if (control.IsLoaded && control.IsVisible)
        {
            Attach(control);
        }
        else
        {
            Detach(control);
        }
    }

    private static void Attach(ComboBox control)
    {
        if (control.GetValue(OutlineProperty) == null && AdornerLayer.GetAdornerLayer(control) is { } layer)
        {
            var outline = new ComboBoxOutline(control);
            layer.Add(outline);
            control.SetValue(OutlineProperty, outline);
        }
    }

    private static void Detach(ComboBox control)
    {
        if (control.GetValue(OutlineProperty) is ComboBoxOutline outline)
        {
            (VisualTreeHelper.GetParent(outline) as AdornerLayer)?.Remove(outline);
            control.ClearValue(OutlineProperty);
        }
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) =>
        index == 0 ? _border : throw new ArgumentOutOfRangeException(nameof(index));

    protected override Size ArrangeOverride(Size finalSize)
    {
        _border.Arrange(new Rect(finalSize));
        return finalSize;
    }
}
