using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ClinicManagement.App.Controls;

/// <summary>
/// Popup có StaysOpen="False": click lại vào nút (hoặc ô) đã mở popup thì chỉ đóng, không mở lại.
/// Mặc định WPF đóng popup lúc nhấn chuột rồi chuyển cú nhấn cho nút bên dưới, nên nút tưởng popup đang đóng và mở lại.
/// Gắn <c>controls:PopupToggle.Trigger</c> vào Popup; riêng DatePicker được áp dụng tự động.
/// </summary>
public static class PopupToggle
{
    public static readonly DependencyProperty TriggerProperty = DependencyProperty.RegisterAttached(
        "Trigger",
        typeof(UIElement),
        typeof(PopupToggle));

    // Chạy khi XAML dùng Trigger lần đầu (thanh tiêu đề của cửa sổ chính), sau đó có hiệu lực cho mọi Popup.
    static PopupToggle() => EventManager.RegisterClassHandler(
        typeof(Popup),
        UIElement.PreviewMouseLeftButtonDownEvent,
        new MouseButtonEventHandler(OnPopupMouseDown));

    public static UIElement? GetTrigger(Popup popup) => (UIElement?)popup.GetValue(TriggerProperty);

    public static void SetTrigger(Popup popup, UIElement? value) => popup.SetValue(TriggerProperty, value);

    // Popup đang mở giữ chuột nên nhận mọi cú nhấn, kể cả ở ngoài, trước khi nút bên dưới nhận được.
    private static void OnPopupMouseDown(object sender, MouseButtonEventArgs e)
    {
        var popup = (Popup)sender;
        if (!popup.IsOpen || popup.StaysOpen || FindTrigger(popup) is not { } trigger
            || !IsOver(trigger, e) || (popup.Child is { } child && IsOver(child, e)))
        {
            return;
        }

        e.Handled = true;
        popup.SetCurrentValue(Popup.IsOpenProperty, false);
        IgnoreNextMouseUp(trigger);
    }

    private static UIElement? FindTrigger(Popup popup) =>
        GetTrigger(popup)
        ?? (popup.TemplatedParent is DatePicker picker ? picker.Template.FindName("PART_Button", picker) as UIElement : null);

    private static bool IsOver(UIElement element, MouseEventArgs e) =>
        element.InputHitTest(e.GetPosition(element)) is not null;

    // Ô tìm kiếm mở danh sách lúc nhả chuột, nên phải bỏ qua cả lần nhả của cú nhấn vừa đóng popup.
    private static void IgnoreNextMouseUp(UIElement trigger)
    {
        trigger.PreviewMouseLeftButtonUp += OnMouseUp;
        trigger.PreviewMouseLeftButtonDown += OnNewPress;

        void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Detach();
        }

        // Chuột đã được nhả ở chỗ khác: cú nhấn mới phải hoạt động bình thường.
        void OnNewPress(object sender, MouseButtonEventArgs e) => Detach();

        void Detach()
        {
            trigger.PreviewMouseLeftButtonUp -= OnMouseUp;
            trigger.PreviewMouseLeftButtonDown -= OnNewPress;
        }
    }
}
