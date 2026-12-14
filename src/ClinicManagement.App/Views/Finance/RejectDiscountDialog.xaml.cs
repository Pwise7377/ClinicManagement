using System.Windows;
using System.Windows.Input;
using ClinicManagement.App.Services.Finance;

namespace ClinicManagement.App.Views.Finance;

public partial class RejectDiscountDialog : Window
{
    public RejectDiscountDialog(DiscountApprovalItem item)
    {
        InitializeComponent();
        var viCulture = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        InvoiceSubtitleText.Text = $"{item.InvoiceCode} · {item.PatientName} · Đề xuất giảm {string.Format(viCulture, "{0:N0} đ", item.ProposedManualDiscount)}";
    }

    public string RejectReason { get; private set; } = string.Empty;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 36);
        ReasonTextBox.Focus();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        var text = ReasonTextBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            ErrorText.Text = "Vui lòng nhập lý do từ chối để lễ tân nắm thông tin phản hồi.";
            ErrorText.Visibility = Visibility.Visible;
            ReasonTextBox.Focus();
            return;
        }

        RejectReason = text;
        DialogResult = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }
}
