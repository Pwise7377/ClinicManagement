using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ClinicManagement.App.Services.Dashboard;

/// <summary>
/// Builds a clean management report FlowDocument for printing / Microsoft Print to PDF export
/// of the Admin Dashboard overview (DSH-01..DSH-06, NFR-08).
/// Uses Be Vietnam Pro and pure proportional Star table columns.
/// </summary>
public static class DashboardPrintDocumentBuilder
{
    private static readonly CultureInfo ViCulture = new("vi-VN");

    private static readonly FontFamily FallbackFont =
        new("pack://application:,,,/ClinicManagement.App;component/Assets/Fonts/#Be Vietnam Pro, Segoe UI");

    private static FontFamily ResolveFont() =>
        Application.Current?.TryFindResource("Clinic.Font.Family") as FontFamily ?? FallbackFont;

    private static readonly Brush BrandBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x58, 0x9E));
    private static readonly Brush InkBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x1C, 0x30));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly Brush EmeraldBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x6C, 0x4C));
    private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly Brush HeaderFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xF4, 0xFF));
    private static readonly Brush ZebraFill = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));

    public static FlowDocument Build(DashboardSnapshot snapshot, string preparedBy)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var doc = new FlowDocument
        {
            FontFamily = ResolveFont(),
            FontSize = 11,
            Foreground = InkBrush,
            PagePadding = new Thickness(38),
            ColumnWidth = double.PositiveInfinity,
            PageWidth = 793.7,
            Background = Brushes.White
        };

        // 1. Clinic Header
        var header = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
        header.Inlines.Add(new Run("PHÒNG KHÁM ĐA KHOA NGOẠI TRÚ MEDCLINIC\n")
        {
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush
        });
        header.Inlines.Add(new Run("Địa chỉ: Khu phố 6, P. Linh Trung, TP. Thủ Đức, TP.HCM  •  Hotline: 1900 6868")
        {
            FontSize = 10,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(header);

        // 2. Report Title
        var title = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 14) };
        title.Inlines.Add(new Run("BÁO CÁO TỔNG QUAN HOẠT ĐỘNG & DOANH THU PHÒNG KHÁM\n")
        {
            FontSize = 15.5,
            FontWeight = FontWeights.Bold,
            Foreground = InkBrush
        });
        title.Inlines.Add(new Run($"Kỳ báo cáo: {snapshot.PeriodDisplayLabel}   •   Xuất lúc: {snapshot.GeneratedAt:dd/MM/yyyy HH:mm}")
        {
            FontSize = 10.5,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(title);

        // 3. Executive KPI Summary Table (4 equal columns)
        var kpi = snapshot.Kpis;
        var kpiTable = CreateStyledTable([25, 25, 25, 25]);
        var kpiGroup = new TableRowGroup();
        kpiTable.RowGroups.Add(kpiGroup);

        var kpiHead = new TableRow { Background = HeaderFill };
        kpiHead.Cells.Add(CreateHeaderCell("Lượt khám hôm nay", TextAlignment.Center));
        kpiHead.Cells.Add(CreateHeaderCell("Doanh thu hôm nay", TextAlignment.Center));
        kpiHead.Cells.Add(CreateHeaderCell($"Lịch hẹn ({kpi.UpcomingHorizonDays} ngày tới)", TextAlignment.Center));
        kpiHead.Cells.Add(CreateHeaderCell("Tổng doanh thu kỳ", TextAlignment.Center));
        kpiGroup.Rows.Add(kpiHead);

        var kpiVal = new TableRow { Background = Brushes.White };
        kpiVal.Cells.Add(CreateKpiCell($"{kpi.TodayVisitsTotal} lượt", $"Hoàn tất: {kpi.TodayVisitsCompleted} • Đang chờ: {kpi.TodayVisitsInProgress}"));
        kpiVal.Cells.Add(CreateKpiCell($"{kpi.TodayRevenue:N0} đ", $"Phí: {kpi.TodayConsultationFee:N0} • DV: {kpi.TodayServiceRevenue:N0}"));
        kpiVal.Cells.Add(CreateKpiCell($"{kpi.UpcomingAppointmentsCount} hẹn", $"Gồm {kpi.UpcomingFollowUpCount} lịch tái khám"));
        kpiVal.Cells.Add(CreateKpiCell($"{kpi.PeriodTotalRevenue:N0} đ", $"{kpi.PeriodTotalVisits:N0} lượt khám trong kỳ"));
        kpiGroup.Rows.Add(kpiVal);
        doc.Blocks.Add(kpiTable);

        // 4. Specialty & Revenue Breakdown Section
        doc.Blocks.Add(CreateSectionHeading("1. Phân bố lượt khám & doanh thu theo chuyên khoa"));
        var specTable = CreateStyledTable([10, 34, 18, 22, 16]);
        var specGroup = new TableRowGroup();
        specTable.RowGroups.Add(specGroup);

        var specHead = new TableRow { Background = HeaderFill };
        specHead.Cells.Add(CreateHeaderCell("STT", TextAlignment.Center));
        specHead.Cells.Add(CreateHeaderCell("Chuyên khoa", TextAlignment.Left));
        specHead.Cells.Add(CreateHeaderCell("Số lượt khám", TextAlignment.Right));
        specHead.Cells.Add(CreateHeaderCell("Doanh thu (đ)", TextAlignment.Right));
        specHead.Cells.Add(CreateHeaderCell("Tỷ trọng", TextAlignment.Right));
        specGroup.Rows.Add(specHead);

        for (var i = 0; i < snapshot.SpecialtyStats.Count; i++)
        {
            var s = snapshot.SpecialtyStats[i];
            var row = new TableRow { Background = i % 2 == 1 ? ZebraFill : Brushes.White };
            row.Cells.Add(CreateBodyCell((i + 1).ToString(ViCulture), TextAlignment.Center, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell(s.SpecialtyName, TextAlignment.Left, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell($"{s.VisitCount:N0} lượt", TextAlignment.Right, FontWeights.Normal));
            row.Cells.Add(CreateBodyCell($"{s.Revenue:N0} đ", TextAlignment.Right, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell($"{s.SharePercent:0.0}%", TextAlignment.Right, FontWeights.Normal));
            specGroup.Rows.Add(row);
        }
        doc.Blocks.Add(specTable);

        // 5. Doctor Performance Section (DSH-04)
        doc.Blocks.Add(CreateSectionHeading("2. Thống kê hiệu suất theo bác sĩ"));
        var docTable = CreateStyledTable([8, 28, 22, 14, 18, 10]);
        var docGroup = new TableRowGroup();
        docTable.RowGroups.Add(docGroup);

        var docHead = new TableRow { Background = HeaderFill };
        docHead.Cells.Add(CreateHeaderCell("STT", TextAlignment.Center));
        docHead.Cells.Add(CreateHeaderCell("Bác sĩ", TextAlignment.Left));
        docHead.Cells.Add(CreateHeaderCell("Chuyên khoa", TextAlignment.Left));
        docHead.Cells.Add(CreateHeaderCell("Lượt khám", TextAlignment.Right));
        docHead.Cells.Add(CreateHeaderCell("Doanh thu (đ)", TextAlignment.Right));
        docHead.Cells.Add(CreateHeaderCell("Hoàn tất", TextAlignment.Right));
        docGroup.Rows.Add(docHead);

        for (var i = 0; i < snapshot.DoctorStats.Count; i++)
        {
            var d = snapshot.DoctorStats[i];
            var rate = d.TotalScheduledAppointments > 0
                ? (double)d.CompletedAppointments / d.TotalScheduledAppointments * 100.0
                : 100.0;
            var row = new TableRow { Background = i % 2 == 1 ? ZebraFill : Brushes.White };
            row.Cells.Add(CreateBodyCell((i + 1).ToString(ViCulture), TextAlignment.Center, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell(d.DoctorName, TextAlignment.Left, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell(d.SpecialtyName, TextAlignment.Left, FontWeights.Normal));
            row.Cells.Add(CreateBodyCell($"{d.VisitCount:N0}", TextAlignment.Right, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell($"{d.Revenue:N0} đ", TextAlignment.Right, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell($"{rate:0}%", TextAlignment.Right, FontWeights.SemiBold, EmeraldBrush));
            docGroup.Rows.Add(row);
        }
        doc.Blocks.Add(docTable);

        // 6. Top Medicines Section (DSH-06)
        doc.Blocks.Add(CreateSectionHeading("3. Top thuốc được kê nhiều nhất"));
        var medTable = CreateStyledTable([8, 32, 24, 18, 18]);
        var medGroup = new TableRowGroup();
        medTable.RowGroups.Add(medGroup);

        var medHead = new TableRow { Background = HeaderFill };
        medHead.Cells.Add(CreateHeaderCell("Top", TextAlignment.Center));
        medHead.Cells.Add(CreateHeaderCell("Tên thuốc", TextAlignment.Left));
        medHead.Cells.Add(CreateHeaderCell("Hoạt chất", TextAlignment.Left));
        medHead.Cells.Add(CreateHeaderCell("SL đã kê", TextAlignment.Right));
        medHead.Cells.Add(CreateHeaderCell("Số đơn thuốc", TextAlignment.Right));
        medGroup.Rows.Add(medHead);

        for (var i = 0; i < snapshot.TopMedicines.Count; i++)
        {
            var m = snapshot.TopMedicines[i];
            var row = new TableRow { Background = i % 2 == 1 ? ZebraFill : Brushes.White };
            row.Cells.Add(CreateBodyCell($"#{m.Rank}", TextAlignment.Center, FontWeights.Bold, BrandBrush));
            row.Cells.Add(CreateBodyCell(m.MedicineName, TextAlignment.Left, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell(m.ActiveIngredient, TextAlignment.Left, FontWeights.Normal));
            row.Cells.Add(CreateBodyCell($"{m.TotalQuantityPrescribed:N0} {m.Unit}", TextAlignment.Right, FontWeights.SemiBold));
            row.Cells.Add(CreateBodyCell($"{m.PrescriptionCount:N0} đơn", TextAlignment.Right, FontWeights.Normal));
            medGroup.Rows.Add(row);
        }
        doc.Blocks.Add(medTable);

        // 7. Signature Footer
        var sigPara = new Paragraph { Margin = new Thickness(0, 14, 0, 0), TextAlignment = TextAlignment.Right };
        sigPara.Inlines.Add(new Run($"TP.HCM, ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}\n")
        {
            FontSize = 10,
            FontStyle = FontStyles.Italic,
            Foreground = MutedBrush
        });
        sigPara.Inlines.Add(new Run("Người lập báo cáo\n\n") { FontWeight = FontWeights.Bold });
        sigPara.Inlines.Add(new Run(string.IsNullOrWhiteSpace(preparedBy) ? "Quản trị viên hệ thống" : preparedBy)
        {
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush
        });
        doc.Blocks.Add(sigPara);

        return doc;
    }

    private static Paragraph CreateSectionHeading(string text) => new(new Run(text))
    {
        FontSize = 12,
        FontWeight = FontWeights.Bold,
        Foreground = BrandBrush,
        Margin = new Thickness(0, 10, 0, 5)
    };

    private static Table CreateStyledTable(double[] starWidths)
    {
        var table = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 0, 0, 8),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0.75)
        };
        foreach (var w in starWidths)
        {
            table.Columns.Add(new TableColumn { Width = new GridLength(w, GridUnitType.Star) });
        }
        return table;
    }

    private static TableCell CreateHeaderCell(string text, TextAlignment alignment) => new(new Paragraph(new Run(text))
    {
        Margin = new Thickness(0),
        TextAlignment = alignment,
        FontWeight = FontWeights.Bold,
        FontSize = 10,
        Foreground = BrandBrush
    })
    {
        Padding = new Thickness(7, 6, 7, 6),
        BorderBrush = BorderBrush,
        BorderThickness = new Thickness(0, 0, 0.5, 0.75)
    };

    private static TableCell CreateKpiCell(string mainValue, string subText)
    {
        var para = new Paragraph { Margin = new Thickness(0), TextAlignment = TextAlignment.Center };
        para.Inlines.Add(new Run(mainValue + "\n") { FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = BrandBrush });
        para.Inlines.Add(new Run(subText) { FontSize = 9, Foreground = MutedBrush });
        return new TableCell(para)
        {
            Padding = new Thickness(6, 7, 6, 7),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0.5, 0.5)
        };
    }

    private static TableCell CreateBodyCell(string text, TextAlignment alignment, FontWeight weight, Brush? foreground = null) =>
        new(new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            TextAlignment = alignment,
            FontWeight = weight,
            Foreground = foreground ?? InkBrush
        })
        {
            Padding = new Thickness(7, 5, 7, 5),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0.5, 0.5)
        };
}
