using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ClinicManagement.App.Services.Settings;

namespace ClinicManagement.App.Services.Billing;

/// <summary>
/// Builds a clean WPF FlowDocument for clinic invoice printing & Microsoft Print to PDF export (INV-08, NFR-08).
/// </summary>
public static class InvoicePrintDocumentBuilder
{
    private static readonly FontFamily FallbackInvoiceFont =
        new("pack://application:,,,/ClinicManagement.App;component/Assets/Fonts/#Be Vietnam Pro, Segoe UI");

    private static FontFamily ResolveInvoiceFont() =>
        Application.Current?.TryFindResource("Clinic.Font.Family") as FontFamily ?? FallbackInvoiceFont;

    private static readonly Brush BrandBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x58, 0x9E));
    private static readonly Brush InkBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x1C, 0x30));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly Brush HeaderFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xF4, 0xFF));
    private static readonly Brush GreenBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x6C, 0x4C));

    public static FlowDocument Build(InvoiceDetail invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var doc = new FlowDocument
        {
            FontFamily = ResolveInvoiceFont(),
            FontSize = 12,
            Foreground = InkBrush,
            PagePadding = new Thickness(44),
            ColumnWidth = double.PositiveInfinity,
            PageWidth = ClinicPrintProfile.DefaultPageWidth,
            Background = Brushes.White
        };

        // 1. Clinic Header
        var headerParagraph = new Paragraph { Margin = new Thickness(0, 0, 0, 12) };
        headerParagraph.Inlines.Add(new Run($"{ClinicPrintProfile.ClinicName}\n")
        {
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush
        });
        headerParagraph.Inlines.Add(new Run(ClinicPrintProfile.HeaderAddressLine)
        {
            FontSize = 11,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(headerParagraph);

        // 2. Document Title
        var titleParagraph = new Paragraph
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 14)
        };
        titleParagraph.Inlines.Add(new Run("HÓA ĐƠN THANH TOÁN DỊCH VỤ KHÁM CHỮA BỆNH\n")
        {
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Foreground = InkBrush
        });
        titleParagraph.Inlines.Add(new Run(
            $"Mã hóa đơn: {invoice.InvoiceCode}   •   Ngày lập: {invoice.CreatedAt:dd/MM/yyyy HH:mm}   •   Trạng thái: {InvoiceStatuses.ToVietnamese(invoice.Status).ToUpperInvariant()}")
        {
            FontSize = 11,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(titleParagraph);

        // 3. Patient Administrative Summary (BR-13 compliant: no clinical diagnosis/symptoms)
        var infoTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 14) };
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var infoGroup = new TableRowGroup();
        infoTable.RowGroups.Add(infoGroup);

        var insuranceText = string.IsNullOrWhiteSpace(invoice.InsuranceCardNumber)
            ? "Không có"
            : $"{invoice.InsuranceCardNumber} ({invoice.InsuranceCoveragePercent:0.#}% - {(invoice.IsInsuranceValidAtVisit ? "Còn hạn" : "Hết hạn")})";

        infoGroup.Rows.Add(CreateInfoRow(
            $"Họ và tên: {invoice.PatientName} ({invoice.PatientCode})",
            $"Tuổi / Giới tính: {invoice.PatientAge} tuổi - {invoice.PatientGender}"));
        infoGroup.Rows.Add(CreateInfoRow(
            $"Số điện thoại: {invoice.PatientPhone}",
            $"Hạng khách hàng: {invoice.PatientTierName}"));
        infoGroup.Rows.Add(CreateInfoRow(
            $"Bác sĩ phụ trách: {invoice.DoctorName} ({invoice.SpecialtyName})",
            $"Thẻ BHYT: {insuranceText}"));
        doc.Blocks.Add(infoTable);

        // 4. Itemized Table
        var itemsTable = new Table
        {
            CellSpacing = 0,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0.75),
            Margin = new Thickness(0, 0, 0, 14)
        };
        // Use pure proportional Star widths across all columns so WPF FlowDocument TableLayout
        // never collapses the description column when mixing Pixel and Star lengths.
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(6, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(34, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(11, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(6, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(11, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(12, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(8, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(12, GridUnitType.Star) });

        var headerGroup = new TableRowGroup();
        var headerRow = new TableRow { Background = HeaderFill };
        headerRow.Cells.Add(CreateCell("STT", FontWeights.Bold, TextAlignment.Center));
        headerRow.Cells.Add(CreateCell("Danh mục dịch vụ / thuốc", FontWeights.Bold, TextAlignment.Left));
        headerRow.Cells.Add(CreateCell("Loại", FontWeights.Bold, TextAlignment.Center));
        headerRow.Cells.Add(CreateCell("SL", FontWeights.Bold, TextAlignment.Center));
        headerRow.Cells.Add(CreateCell("Đơn giá", FontWeights.Bold, TextAlignment.Right));
        headerRow.Cells.Add(CreateCell("Thành tiền", FontWeights.Bold, TextAlignment.Right));
        headerRow.Cells.Add(CreateCell("BHYT", FontWeights.Bold, TextAlignment.Center));
        headerRow.Cells.Add(CreateCell("BN trả", FontWeights.Bold, TextAlignment.Right));
        headerGroup.Rows.Add(headerRow);
        itemsTable.RowGroups.Add(headerGroup);

        var bodyGroup = new TableRowGroup();
        foreach (var item in invoice.LineItems)
        {
            var row = new TableRow();
            row.Cells.Add(CreateCell(item.LineNumber.ToString(), FontWeights.Normal, TextAlignment.Center));
            row.Cells.Add(CreateCell(item.ItemName, FontWeights.Normal, TextAlignment.Left));
            row.Cells.Add(CreateCell(item.Category, FontWeights.Normal, TextAlignment.Center));
            row.Cells.Add(CreateCell(item.Quantity.ToString(), FontWeights.Normal, TextAlignment.Center));
            row.Cells.Add(CreateCell($"{item.UnitPrice:N0}", FontWeights.Normal, TextAlignment.Right));
            row.Cells.Add(CreateCell($"{item.LineTotal:N0}", FontWeights.Normal, TextAlignment.Right));
            row.Cells.Add(CreateCell(item.InsuranceCoveragePercent > 0 ? $"{item.InsuranceCoveragePercent:0.#}%" : "0%", FontWeights.Normal, TextAlignment.Center));
            row.Cells.Add(CreateCell($"{item.PatientAmount:N0}", FontWeights.SemiBold, TextAlignment.Right));
            bodyGroup.Rows.Add(row);
        }

        itemsTable.RowGroups.Add(bodyGroup);
        doc.Blocks.Add(itemsTable);

        // 5. Totals Summary Table
        var totalsTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 16) };
        totalsTable.Columns.Add(new TableColumn { Width = new GridLength(1.6, GridUnitType.Star) });
        totalsTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var totalsGroup = new TableRowGroup();
        totalsTable.RowGroups.Add(totalsGroup);

        totalsGroup.Rows.Add(CreateTotalRow("Tổng chi phí phát sinh:", $"{invoice.GrossTotal:N0} đ", FontWeights.SemiBold, InkBrush));
        totalsGroup.Rows.Add(CreateTotalRow("Quỹ BHYT chi trả:", invoice.InsuranceAmount > 0 ? $"- {invoice.InsuranceAmount:N0} đ" : "0 đ", FontWeights.SemiBold, GreenBrush));
        totalsGroup.Rows.Add(CreateTotalRow($"Ưu đãi hạng ({invoice.PatientTierName}):", invoice.TierDiscount > 0 ? $"- {invoice.TierDiscount:N0} đ" : "0 đ", FontWeights.SemiBold, BrandBrush));

        if (invoice.ManualDiscountStatus == ManualDiscountStatuses.Approved && invoice.ManualDiscount > 0)
        {
            totalsGroup.Rows.Add(CreateTotalRow($"Giảm giá thủ công ({invoice.ManualDiscountReason}):", $"- {invoice.ManualDiscount:N0} đ", FontWeights.SemiBold, GreenBrush));
        }

        var grandRow = CreateTotalRow("TỔNG TIỀN BỆNH NHÂN PHẢI TRẢ:", $"{invoice.PatientPay:N0} đ", FontWeights.Bold, BrandBrush, 14);
        grandRow.Background = HeaderFill;
        totalsGroup.Rows.Add(grandRow);

        var paymentNote = invoice.Status == InvoiceStatuses.Paid
            ? $"Phương thức: {invoice.PaymentMethod}  •  Thanh toán lúc: {invoice.PaidAt:dd/MM/yyyy HH:mm}"
            : "Trạng thái: Chưa thanh toán";
        totalsGroup.Rows.Add(CreateTotalRow("Thông tin thanh toán:", paymentNote, FontWeights.Normal, MutedBrush, 11));
        doc.Blocks.Add(totalsTable);

        // 6. Signature Block
        var sigTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 20, 0, 0) };
        sigTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        sigTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var sigGroup = new TableRowGroup();
        var sigRow = new TableRow();
        sigRow.Cells.Add(CreateSignatureCell("BỆNH NHÂN / NGƯỜI NỘP TIỀN", "(Ký, ghi rõ họ tên)", invoice.PatientName));
        sigRow.Cells.Add(CreateSignatureCell("THU NGÂN / NGƯỜI LẬP PHIẾU", "(Ký, ghi rõ họ tên)", invoice.CashierName));
        sigGroup.Rows.Add(sigRow);
        sigTable.RowGroups.Add(sigGroup);
        doc.Blocks.Add(sigTable);

        return doc;
    }

    private static TableRow CreateInfoRow(string leftText, string rightText)
    {
        var row = new TableRow();
        row.Cells.Add(new TableCell(new Paragraph(new Run(leftText)) { Margin = new Thickness(2, 2, 8, 2) }));
        row.Cells.Add(new TableCell(new Paragraph(new Run(rightText)) { Margin = new Thickness(8, 2, 2, 2) }));
        return row;
    }

    private static TableCell CreateCell(string text, FontWeight weight, TextAlignment alignment) =>
        new(new Paragraph(new Run(text))
        {
            FontSize = 11.5,
            FontWeight = weight,
            TextAlignment = alignment,
            Margin = new Thickness(0)
        })
        {
            Padding = new Thickness(6, 5, 6, 5),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0.5)
        };

    private static TableRow CreateTotalRow(string label, string value, FontWeight weight, Brush valueBrush, double fontSize = 12)
    {
        var row = new TableRow();
        row.Cells.Add(new TableCell(new Paragraph(new Run(label))
        {
            FontWeight = weight,
            FontSize = fontSize,
            TextAlignment = TextAlignment.Right,
            Margin = new Thickness(6, 4, 12, 4)
        }));
        row.Cells.Add(new TableCell(new Paragraph(new Run(value))
        {
            FontWeight = weight,
            FontSize = fontSize,
            Foreground = valueBrush,
            TextAlignment = TextAlignment.Right,
            Margin = new Thickness(6, 4, 8, 4)
        }));
        return row;
    }

    private static TableCell CreateSignatureCell(string title, string hint, string name)
    {
        var p = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(4) };
        p.Inlines.Add(new Run($"{title}\n") { FontWeight = FontWeights.Bold, FontSize = 11 });
        p.Inlines.Add(new Run($"{hint}\n\n\n\n") { FontStyle = FontStyles.Italic, FontSize = 10, Foreground = MutedBrush });
        p.Inlines.Add(new Run(name) { FontWeight = FontWeights.SemiBold, FontSize = 11 });
        return new TableCell(p);
    }
}
