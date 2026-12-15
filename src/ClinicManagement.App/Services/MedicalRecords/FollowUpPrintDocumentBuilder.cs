using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ClinicManagement.App.Services.Settings;

namespace ClinicManagement.App.Services.MedicalRecords;

/// <summary>
/// Builds a clean WPF FlowDocument for printing / PDF export of the doctor's follow-up appointment slip (REC-05, NFR-08).
/// Uses pure proportional Star widths and resolves Clinic.Font.Family (Be Vietnam Pro).
/// </summary>
public static class FollowUpPrintDocumentBuilder
{
    private static readonly FontFamily FallbackFont =
        new("pack://application:,,,/ClinicManagement.App;component/Assets/Fonts/#Be Vietnam Pro, Segoe UI");

    private static FontFamily ResolveFont() =>
        Application.Current?.TryFindResource("Clinic.Font.Family") as FontFamily ?? FallbackFont;

    private static readonly Brush BrandBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x58, 0x9E));
    private static readonly Brush InkBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x1C, 0x30));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly Brush HighlightFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xF4, 0xFF));

    public static FlowDocument Build(
        ExaminationSessionDetail session,
        string diagnosis,
        string note,
        DateOnly followUpDate)
    {
        ArgumentNullException.ThrowIfNull(session);

        var doc = new FlowDocument
        {
            FontFamily = ResolveFont(),
            FontSize = 12,
            Foreground = InkBrush,
            PagePadding = new Thickness(44),
            ColumnWidth = double.PositiveInfinity,
            PageWidth = ClinicPrintProfile.DefaultPageWidth,
            Background = Brushes.White
        };

        var header = new Paragraph { Margin = new Thickness(0, 0, 0, 12) };
        header.Inlines.Add(new Run($"{ClinicPrintProfile.ClinicName}\n")
        {
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush
        });
        header.Inlines.Add(new Run(ClinicPrintProfile.HeaderAddressLine)
        {
            FontSize = 11,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(header);

        var title = new Paragraph
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 6, 0, 16)
        };
        title.Inlines.Add(new Run("PHIẾU HẸN TÁI KHÁM\n")
        {
            FontSize = 17,
            FontWeight = FontWeights.Bold,
            Foreground = InkBrush
        });
        title.Inlines.Add(new Run($"Mã lịch hẹn: {session.AppointmentCode}   •   Ngày khám: {session.AppointmentStartTime:dd/MM/yyyy}")
        {
            FontSize = 11,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(title);

        var infoTable = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 0, 0, 14),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0.75)
        };
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(32, GridUnitType.Star) });
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(68, GridUnitType.Star) });
        var group = new TableRowGroup();
        infoTable.RowGroups.Add(group);

        group.Rows.Add(CreateKeyValueRow("Họ và tên bệnh nhân", $"{session.PatientName} ({session.PatientCode})", highlight: false));
        group.Rows.Add(CreateKeyValueRow("Tuổi / Giới tính", $"{session.PatientAge} tuổi ({session.PatientDateOfBirth:dd/MM/yyyy}) — {session.PatientGender}", highlight: false));
        group.Rows.Add(CreateKeyValueRow("Số điện thoại", session.PatientPhone, highlight: false));
        group.Rows.Add(CreateKeyValueRow("Chuyên khoa / Bác sĩ", $"{session.DoctorName} — {session.SpecialtyName}", highlight: false));
        group.Rows.Add(CreateKeyValueRow("Chẩn đoán chính", string.IsNullOrWhiteSpace(diagnosis) ? "—" : diagnosis.Trim(), highlight: false));
        group.Rows.Add(CreateKeyValueRow("Ngày hẹn tái khám dự kiến", $"{followUpDate:dd/MM/yyyy} (mang theo phiếu này & đơn thuốc cũ khi đến khám)", highlight: true));
        group.Rows.Add(CreateKeyValueRow("Lời dặn của bác sĩ", string.IsNullOrWhiteSpace(note) ? "Tuân thủ đơn thuốc và chế độ sinh hoạt đã tư vấn." : note.Trim(), highlight: false));

        doc.Blocks.Add(infoTable);

        var signatureTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 20, 0, 0) };
        signatureTable.Columns.Add(new TableColumn { Width = new GridLength(50, GridUnitType.Star) });
        signatureTable.Columns.Add(new TableColumn { Width = new GridLength(50, GridUnitType.Star) });
        var sigGroup = new TableRowGroup();
        signatureTable.RowGroups.Add(sigGroup);

        var sigRow = new TableRow();
        var leftPara = new Paragraph { Margin = new Thickness(0), TextAlignment = TextAlignment.Center };
        leftPara.Inlines.Add(new Run("Người bệnh / Người nhà\n") { FontWeight = FontWeights.Bold });
        leftPara.Inlines.Add(new Run("(Ký, ghi rõ họ tên)") { FontSize = 10.5, Foreground = MutedBrush });
        sigRow.Cells.Add(new TableCell(leftPara) { Padding = new Thickness(8) });

        var rightPara = new Paragraph { Margin = new Thickness(0), TextAlignment = TextAlignment.Center };
        rightPara.Inlines.Add(new Run($"TP.HCM, ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}\n") { FontSize = 10.5, FontStyle = FontStyles.Italic, Foreground = MutedBrush });
        rightPara.Inlines.Add(new Run("Bác sĩ khám bệnh\n\n\n") { FontWeight = FontWeights.Bold });
        rightPara.Inlines.Add(new Run(session.DoctorName) { FontWeight = FontWeights.SemiBold, Foreground = BrandBrush });
        sigRow.Cells.Add(new TableCell(rightPara) { Padding = new Thickness(8) });

        sigGroup.Rows.Add(sigRow);
        doc.Blocks.Add(signatureTable);

        return doc;
    }

    private static TableRow CreateKeyValueRow(string label, string value, bool highlight)
    {
        var row = new TableRow { Background = highlight ? HighlightFill : Brushes.White };
        var labelPara = new Paragraph(new Run(label))
        {
            Margin = new Thickness(0),
            FontWeight = FontWeights.SemiBold,
            Foreground = MutedBrush
        };
        var valuePara = new Paragraph(new Run(value))
        {
            Margin = new Thickness(0),
            FontWeight = highlight ? FontWeights.Bold : FontWeights.Normal,
            Foreground = highlight ? BrandBrush : InkBrush
        };

        row.Cells.Add(new TableCell(labelPara)
        {
            Padding = new Thickness(10, 7, 10, 7),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0.5, 0.5)
        });
        row.Cells.Add(new TableCell(valuePara)
        {
            Padding = new Thickness(10, 7, 10, 7),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 0.5)
        });
        return row;
    }
}
