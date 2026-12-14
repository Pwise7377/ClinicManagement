using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.Services.Settings;

namespace ClinicManagement.App.Services.Prescriptions;

/// <summary>
/// Builds a clinical-grade WPF FlowDocument for printing / Microsoft Print to PDF export
/// of the patient's prescription (RX-04, NFR-08).
/// Uses Be Vietnam Pro and pure proportional Star table columns so nothing wraps vertically.
/// </summary>
public static class PrescriptionPrintDocumentBuilder
{
    private static readonly CultureInfo ViCulture = new("vi-VN");

    private static readonly FontFamily FallbackFont =
        new("pack://application:,,,/ClinicManagement.App;component/Assets/Fonts/#Be Vietnam Pro, Segoe UI");

    private static FontFamily ResolveFont() =>
        Application.Current?.TryFindResource("Clinic.Font.Family") as FontFamily ?? FallbackFont;

    private static readonly Brush BrandBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x58, 0x9E));
    private static readonly Brush InkBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x1C, 0x30));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly Brush DangerBrush = new SolidColorBrush(Color.FromRgb(0xBA, 0x1A, 0x1A));
    private static readonly Brush EmeraldBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x6C, 0x4C));
    private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly Brush HeaderFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xF4, 0xFF));
    private static readonly Brush ZebraFill = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));

    public sealed record PrintablePrescriptionLine(
        int Index,
        string MedicineName,
        string ActiveIngredient,
        int Quantity,
        string Unit,
        decimal UnitPrice,
        bool IsInsuranceCovered,
        string Dosage);

    public static FlowDocument Build(
        ExaminationSessionDetail session,
        int? prescriptionId,
        string diagnosis,
        string doctorNote,
        DateOnly? followUpDate,
        IReadOnlyList<PrintablePrescriptionLine> lines)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(lines);

        var doc = new FlowDocument
        {
            FontFamily = ResolveFont(),
            FontSize = 11.5,
            Foreground = InkBrush,
            PagePadding = new Thickness(40),
            ColumnWidth = double.PositiveInfinity,
            PageWidth = ClinicPrintProfile.DefaultPageWidth,
            Background = Brushes.White
        };

        // 1. Clinic Header
        var header = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
        header.Inlines.Add(new Run($"{ClinicPrintProfile.ClinicName}\n")
        {
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush
        });
        header.Inlines.Add(new Run(ClinicPrintProfile.HeaderAddressLine)
        {
            FontSize = 10.5,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(header);

        // 2. Document Title
        var rxCode = prescriptionId.HasValue ? $"Đơn #{prescriptionId.Value}" : "Bản xem trước";
        var title = new Paragraph
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 14)
        };
        title.Inlines.Add(new Run("ĐƠN THUỐC NGOẠI TRÚ\n")
        {
            FontSize = 17,
            FontWeight = FontWeights.Bold,
            Foreground = InkBrush
        });
        title.Inlines.Add(new Run($"Mã đơn: {rxCode}   •   Mã lịch hẹn: {session.AppointmentCode}   •   Ngày kê: {DateTime.Now:dd/MM/yyyy HH:mm}")
        {
            FontSize = 10.5,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(title);

        // 3. Patient Administrative & Clinical Context Grid (2 columns)
        var infoTable = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 0, 0, 12),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0.75)
        };
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(52, GridUnitType.Star) });
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(48, GridUnitType.Star) });
        var infoGroup = new TableRowGroup();
        infoTable.RowGroups.Add(infoGroup);

        infoGroup.Rows.Add(CreatePairRow(
            "Họ và tên:", $"{session.PatientName} ({session.PatientCode})",
            "Tuổi / Giới:", $"{session.PatientAge} tuổi ({session.PatientDateOfBirth:dd/MM/yyyy}) — {session.PatientGender}"));

        var bhytDisplay = !string.IsNullOrWhiteSpace(session.InsuranceCardNumber)
            ? $"{session.InsuranceCardNumber} ({(session.IsInsuranceValid ? $"Hưởng {session.InsuranceCoveragePercent:0.#}%" : "Hết hạn")})"
            : "Không có thẻ BHYT";

        infoGroup.Rows.Add(CreatePairRow(
            "Số điện thoại:", session.PatientPhone,
            "Thẻ BHYT:", bhytDisplay));

        infoGroup.Rows.Add(CreateSingleSpanRow(
            "Địa chỉ:", session.PatientAddress,
            isBoldValue: false, valueBrush: InkBrush));

        infoGroup.Rows.Add(CreateSingleSpanRow(
            "Chẩn đoán:", string.IsNullOrWhiteSpace(diagnosis) ? "—" : diagnosis.Trim(),
            isBoldValue: true, valueBrush: BrandBrush));

        if (session.Allergies.Count > 0)
        {
            var allergyText = string.Join("; ", session.Allergies.Select(a =>
                string.IsNullOrWhiteSpace(a.Note) ? a.ActiveIngredient : $"{a.ActiveIngredient} ({a.Note})"));
            infoGroup.Rows.Add(CreateSingleSpanRow(
                "Tiền sử dị ứng:", allergyText,
                isBoldValue: true, valueBrush: DangerBrush));
        }

        doc.Blocks.Add(infoTable);

        // 4. Prescribed Medicines Table (Pure Star widths -> crisp alignment, zero vertical wrap)
        var rxTable = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 0, 0, 10),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0.75)
        };
        rxTable.Columns.Add(new TableColumn { Width = new GridLength(7, GridUnitType.Star) });
        rxTable.Columns.Add(new TableColumn { Width = new GridLength(33, GridUnitType.Star) });
        rxTable.Columns.Add(new TableColumn { Width = new GridLength(14, GridUnitType.Star) });
        rxTable.Columns.Add(new TableColumn { Width = new GridLength(32, GridUnitType.Star) });
        rxTable.Columns.Add(new TableColumn { Width = new GridLength(14, GridUnitType.Star) });

        var rxGroup = new TableRowGroup();
        rxTable.RowGroups.Add(rxGroup);

        var headerRow = new TableRow { Background = HeaderFill };
        headerRow.Cells.Add(CreateHeaderCell("STT", TextAlignment.Center));
        headerRow.Cells.Add(CreateHeaderCell("Tên thuốc & Hoạt chất", TextAlignment.Left));
        headerRow.Cells.Add(CreateHeaderCell("Số lượng", TextAlignment.Center));
        headerRow.Cells.Add(CreateHeaderCell("Liều dùng & Cách dùng", TextAlignment.Left));
        headerRow.Cells.Add(CreateHeaderCell("Thành tiền", TextAlignment.Right));
        rxGroup.Rows.Add(headerRow);

        decimal subtotal = 0m;
        decimal bhytEligible = 0m;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var lineTotal = line.Quantity * line.UnitPrice;
            subtotal += lineTotal;
            if (line.IsInsuranceCovered)
            {
                bhytEligible += lineTotal;
            }

            var row = new TableRow { Background = i % 2 == 1 ? ZebraFill : Brushes.White };

            row.Cells.Add(CreateBodyCell(line.Index.ToString(ViCulture), TextAlignment.Center, FontWeights.SemiBold));

            var medPara = new Paragraph { Margin = new Thickness(0) };
            medPara.Inlines.Add(new Run(line.MedicineName) { FontWeight = FontWeights.Bold, Foreground = InkBrush });
            if (line.IsInsuranceCovered)
            {
                medPara.Inlines.Add(new Run("  [BHYT]") { FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = EmeraldBrush });
            }
            if (!string.IsNullOrWhiteSpace(line.ActiveIngredient))
            {
                medPara.Inlines.Add(new Run($"\nHoạt chất: {line.ActiveIngredient}") { FontSize = 10, Foreground = MutedBrush });
            }
            row.Cells.Add(new TableCell(medPara)
            {
                Padding = new Thickness(8, 6, 8, 6),
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(0, 0, 0.5, 0.5)
            });

            row.Cells.Add(CreateBodyCell($"{line.Quantity} {line.Unit}", TextAlignment.Center, FontWeights.Bold));
            row.Cells.Add(CreateBodyCell(line.Dosage, TextAlignment.Left, FontWeights.Normal));
            row.Cells.Add(CreateBodyCell($"{lineTotal:N0} đ", TextAlignment.Right, FontWeights.SemiBold));

            rxGroup.Rows.Add(row);
        }

        doc.Blocks.Add(rxTable);

        // 5. Financial Estimate & Doctor Advice
        var summaryPara = new Paragraph { Margin = new Thickness(0, 2, 0, 8), TextAlignment = TextAlignment.Right };
        summaryPara.Inlines.Add(new Run($"Tổng số khoản: {lines.Count} thuốc   •   Tạm tính tiền thuốc: ")
        {
            FontSize = 11,
            Foreground = MutedBrush
        });
        summaryPara.Inlines.Add(new Run($"{subtotal:N0} đ")
        {
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush
        });
        if (bhytEligible > 0 && session.IsInsuranceValid && session.InsuranceCoveragePercent.HasValue)
        {
            var estCoverage = Math.Round(bhytEligible * (session.InsuranceCoveragePercent.Value / 100m), 0);
            summaryPara.Inlines.Add(new Run($"\n(Trong đó thuốc thuộc danh mục BHYT: {bhytEligible:N0} đ — dự kiến BHYT hỗ trợ: {estCoverage:N0} đ)")
            {
                FontSize = 10,
                FontStyle = FontStyles.Italic,
                Foreground = EmeraldBrush
            });
        }
        doc.Blocks.Add(summaryPara);

        var advicePara = new Paragraph { Margin = new Thickness(0, 4, 0, 12) };
        advicePara.Inlines.Add(new Run("Lời dặn của bác sĩ: ") { FontWeight = FontWeights.Bold, Foreground = InkBrush });
        advicePara.Inlines.Add(new Run(string.IsNullOrWhiteSpace(doctorNote)
            ? "Uống thuốc đúng liều, đúng giờ theo hướng dẫn. Mang theo đơn thuốc này khi tái khám."
            : doctorNote.Trim()));
        if (followUpDate.HasValue)
        {
            advicePara.Inlines.Add(new Run($"\nHẹn tái khám dự kiến: {followUpDate.Value:dd/MM/yyyy}")
            {
                FontWeight = FontWeights.Bold,
                Foreground = BrandBrush
            });
        }
        doc.Blocks.Add(advicePara);

        // 6. Signature Block
        var sigTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 14, 0, 0) };
        sigTable.Columns.Add(new TableColumn { Width = new GridLength(50, GridUnitType.Star) });
        sigTable.Columns.Add(new TableColumn { Width = new GridLength(50, GridUnitType.Star) });
        var sigGroup = new TableRowGroup();
        sigTable.RowGroups.Add(sigGroup);

        var sigRow = new TableRow();
        var leftPara = new Paragraph { Margin = new Thickness(0), TextAlignment = TextAlignment.Center };
        leftPara.Inlines.Add(new Run("Lưu ý dành cho người bệnh\n") { FontWeight = FontWeights.Bold, FontSize = 10.5 });
        leftPara.Inlines.Add(new Run("Đơn thuốc có giá trị mua/lĩnh thuốc tại nhà thuốc phòng khám.\nVui lòng thanh toán tại quầy Lễ tân – Thu ngân.")
        {
            FontSize = 9.5,
            FontStyle = FontStyles.Italic,
            Foreground = MutedBrush
        });
        sigRow.Cells.Add(new TableCell(leftPara) { Padding = new Thickness(8) });

        var rightPara = new Paragraph { Margin = new Thickness(0), TextAlignment = TextAlignment.Center };
        rightPara.Inlines.Add(new Run($"TP.HCM, ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}\n")
        {
            FontSize = 10,
            FontStyle = FontStyles.Italic,
            Foreground = MutedBrush
        });
        rightPara.Inlines.Add(new Run("Bác sĩ khám bệnh\n\n\n") { FontWeight = FontWeights.Bold });
        rightPara.Inlines.Add(new Run($"{session.DoctorName}\n") { FontWeight = FontWeights.Bold, Foreground = BrandBrush });
        rightPara.Inlines.Add(new Run($"Chuyên khoa {session.SpecialtyName}") { FontSize = 10, Foreground = MutedBrush });
        sigRow.Cells.Add(new TableCell(rightPara) { Padding = new Thickness(8) });

        sigGroup.Rows.Add(sigRow);
        doc.Blocks.Add(sigTable);

        return doc;
    }

    private static TableRow CreatePairRow(string label1, string val1, string label2, string val2)
    {
        var row = new TableRow();
        row.Cells.Add(CreateInlineLabelValueCell(label1, val1, false, InkBrush, hasRightBorder: true));
        row.Cells.Add(CreateInlineLabelValueCell(label2, val2, false, InkBrush, hasRightBorder: false));
        return row;
    }

    private static TableRow CreateSingleSpanRow(string label, string val, bool isBoldValue, Brush valueBrush)
    {
        var row = new TableRow();
        var cell = CreateInlineLabelValueCell(label, val, isBoldValue, valueBrush, hasRightBorder: false);
        cell.ColumnSpan = 2;
        row.Cells.Add(cell);
        return row;
    }

    private static TableCell CreateInlineLabelValueCell(string label, string val, bool isBoldValue, Brush valueBrush, bool hasRightBorder)
    {
        var para = new Paragraph { Margin = new Thickness(0) };
        para.Inlines.Add(new Run(label + " ") { FontWeight = FontWeights.SemiBold, Foreground = MutedBrush });
        para.Inlines.Add(new Run(val) { FontWeight = isBoldValue ? FontWeights.Bold : FontWeights.Normal, Foreground = valueBrush });

        return new TableCell(para)
        {
            Padding = new Thickness(9, 5, 9, 5),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, hasRightBorder ? 0.5 : 0, 0.5)
        };
    }

    private static TableCell CreateHeaderCell(string text, TextAlignment alignment)
    {
        var para = new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            TextAlignment = alignment,
            FontWeight = FontWeights.Bold,
            FontSize = 10.5,
            Foreground = BrandBrush
        };
        return new TableCell(para)
        {
            Padding = new Thickness(8, 7, 8, 7),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0.5, 0.75)
        };
    }

    private static TableCell CreateBodyCell(string text, TextAlignment alignment, FontWeight weight)
    {
        var para = new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            TextAlignment = alignment,
            FontWeight = weight,
            Foreground = InkBrush
        };
        return new TableCell(para)
        {
            Padding = new Thickness(8, 6, 8, 6),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0.5, 0.5)
        };
    }
}
