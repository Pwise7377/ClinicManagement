using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace ClinicManagement.App.Controls;

public sealed class ShortcutHelpItem
{
    public string KeyGesture { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public partial class ShortcutHelpButton : UserControl
{
    public static readonly DependencyProperty HeaderTitleProperty = DependencyProperty.Register(
        nameof(HeaderTitle),
        typeof(string),
        typeof(ShortcutHelpButton),
        new PropertyMetadata("Phím tắt nhanh"));

    public static readonly DependencyProperty PopupHorizontalOffsetProperty = DependencyProperty.Register(
        nameof(PopupHorizontalOffset),
        typeof(double),
        typeof(ShortcutHelpButton),
        new PropertyMetadata(-252.0));

    public static readonly DependencyProperty ShortcutsProperty = DependencyProperty.Register(
        nameof(Shortcuts),
        typeof(ObservableCollection<ShortcutHelpItem>),
        typeof(ShortcutHelpButton),
        new PropertyMetadata(null));

    public ShortcutHelpButton()
    {
        Shortcuts = [];
        InitializeComponent();
    }

    public string HeaderTitle
    {
        get => (string)GetValue(HeaderTitleProperty);
        set => SetValue(HeaderTitleProperty, value);
    }

    public double PopupHorizontalOffset
    {
        get => (double)GetValue(PopupHorizontalOffsetProperty);
        set => SetValue(PopupHorizontalOffsetProperty, value);
    }

    public ObservableCollection<ShortcutHelpItem> Shortcuts
    {
        get => (ObservableCollection<ShortcutHelpItem>)GetValue(ShortcutsProperty);
        set => SetValue(ShortcutsProperty, value);
    }

    public bool IsPopupOpen => HelpPopup.IsOpen;

    public void Toggle() => HelpPopup.IsOpen = !HelpPopup.IsOpen;

    public void Close() => HelpPopup.IsOpen = false;

    private void OnTriggerClicked(object sender, RoutedEventArgs e) => Toggle();
}
