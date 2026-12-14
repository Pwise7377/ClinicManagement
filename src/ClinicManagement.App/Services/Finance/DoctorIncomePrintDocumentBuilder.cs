using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ClinicManagement.App.Services.Settings;

namespace ClinicManagement.App.Services.Finance;

public static class DoctorIncomePrintDocumentBuilder
{
    private static readonly FontFamily ReportFont =
        new("pack://application:,,,/ClinicManagement.App;component/Assets/Fonts/#Be Vietnam Pro, Segoe UI");

    private static readonly SolidColorBrush BrandBrush = Freeze(Color.FromRgb(0x00, 0x58, 0x9E));
    private static readonly SolidColorBrush InkBrush = Freeze(Color.FromRgb(0x0B, 0x1C, 0x30));
    private static readonly SolidColorBrush MutedBrush = Freeze(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly SolidColorBrush HeaderBgBrush = Freeze(Color.FromRgb(0xEF, 0xF4, 0xFF));
    private static readonly SolidColorBrush BorderBrush = Freeze(Color.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly SolidColorBrush RowBorderBrush = Freeze(Color.FromRgb(0xE2, 0xE8, 0xF0));
    private static readonly SolidColorBrush EmeraldBrush = Freeze(Color.FromRgb(0x00, 0x6C, 0x4C));

    public static FlowDocument Build(DoctorIncomeReportSnapshot snapshot, string preparedBy)
    {
        var doc = new FlowDocument
        {
            FontFamily = ReportFont,
            FontSize = 11.5,
            Foreground = InkBrush,
            PageWidth = ClinicPrintProfile.DefaultPageWidth,
            PagePadding = new Thickness(42, 36, 42, 36),
            ColumnWidth = double.PositiveInfinity
        };

        // Header banner
        doc.Blocks.Add(new Paragraph(new Run(ClinicPrintProfile.ClinicName))
        {
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush,
            Margin = new Thickness(0, 0, 0, 2)
        });
        doc.Blocks.Add(new Paragraph(new Run(ClinicPrintProfile.HeaderAddressLine))
        {
            FontSize = 9.5,
            Foreground = MutedBrush,
            Margin = new Thickness(0, 0, 0, 6)
        });

        doc.Blocks.Add(new Paragraph(new Run($"BÁO CÁO THU NHẬP BÁC SĨ — {snapshot.MonthDisplay.ToUpperInvariant()}"))
        {
            FontSize = 17,
            FontWeight = FontWeights.Bold,
            Foreground = InkBrush,
            Margin = new Thickness(0, 0, 0, 4)
        });

        doc.Blocks.Add(new Paragraph(new Run(
            $"Công thức BR-17: Thu nhập tháng = Lương cứng + Tỷ lệ chia (%) × Doanh thu tính chia (hóa đơn đã thanh toán) · Người lập: {preparedBy} · Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}"))
        {
            FontSize = 10,
            Foreground = MutedBrush,
            Margin = new Thickness(0, 0, 0, 14)
        });

        // KPI summary strip (pure Star columns)
        var summaryTable = new Table
        {
            CellSpacing = 0,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 14)
        };
        for (var i = 0; i < 4; i++)
        {
            summaryTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        }

        var sumGroup = new TableRowGroup();
        var sumRow = new TableRow { Background = HeaderBgBrush };
        sumRow.Cells.Add(CreateSummaryCell("SỐ BÁC SĨ / HÓA ĐƠN", $"{snapshot.TotalDoctors} BS · {snapshot.TotalPaidInvoices} HĐ", InkBrush));
        sumRow.Cells.Add(CreateSummaryCell("TỔNG LƯƠNG CỨNG", snapshot.TotalBaseSalaryDisplay, InkBrush));
        sumRow.Cells.Add(CreateSummaryCell("TỔNG CHIA DOANH THU", snapshot.TotalCommissionDisplay, EmeraldBrush));
        sumRow.Cells.Add(CreateSummaryCell("TỔNG THU NHẬP CHI TRẢ", snapshot.GrandTotalIncomeDisplay, BrandBrush));
        sumGroup.Rows.Add(sumRow);
        summaryTable.RowGroups.Add(sumGroup);
        doc.Blocks.Add(summaryTable);

        // Main breakdown table (100% Star columns — prevents narrow column wrapping)
        var table = new Table
        {
            CellSpacing = 0,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 18)
        };

        double[] weights = [0.7, 2.2, 1.3, 0.7, 1.35, 1.45, 0.7, 1.3, 1.5];
        foreach (var w in weights)
        {
            table.Columns.Add(new TableColumn { Width = new GridLength(w, GridUnitType.Star) });
        }

        var group = new TableRowGroup();
        var headerRow = new TableRow { Background = HeaderBgBrush };
        string[] headers = ["MÃ", "HỌ TÊN BÁC SĨ", "CHUYÊN KHOA", "SỐ HĐ", "LƯƠNG CỨNG", "DT TÍNH CHIA", "TỶ LỆ", "CHIA DT", "TỔNG THU NHẬP"];
        for (var i = 0; i < headers.Length; i++)
        {
            var align = i >= 3 ? TextAlignment.Right : TextAlignment.Left;
            headerRow.Cells.Add(CreateHeaderCell(headers[i], align));
        }
        group.Rows.Add(headerRow);

        foreach (var item in snapshot.Doctors)
        {
            var row = new TableRow();
            row.Cells.Add(CreateBodyCell(item.DoctorCode, TextAlignment.Left, true, BrandBrush));
            row.Cells.Add(CreateBodyCell(item.DoctorName, TextAlignment.Left, true));
            row.Cells.Add(CreateBodyCell(item.SpecialtyName, TextAlignment.Left));
            row.Cells.Add(CreateBodyCell(item.PaidInvoiceCount.ToString(), TextAlignment.Right));
            row.Cells.Add(CreateBodyCell(item.BaseSalaryDisplay, TextAlignment.Right));
            row.Cells.Add(CreateBodyCell(item.ShareableRevenueDisplay, TextAlignment.Right));
            row.Cells.Add(CreateBodyCell(item.RevenueShareRateDisplay, TextAlignment.Right, true, EmeraldBrush));
            row.Cells.Add(CreateBodyCell(item.CommissionAmountDisplay, TextAlignment.Right, false, EmeraldBrush));
            row.Cells.Add(CreateBodyCell(item.TotalIncomeDisplay, TextAlignment.Right, true, BrandBrush));
            group.Rows.Add(row);
        }

        // Grand total row
        var totalRow = new TableRow { Background = HeaderBgBrush };
        var labelCell = CreateBodyCell("TỔNG CỘNG TOÀN PHÒNG KHÁM", TextAlignment.Left, true, BrandBrush);
        labelCell.ColumnSpan = 3;
        totalRow.Cells.Add(labelCell);
        totalRow.Cells.Add(CreateBodyCell(snapshot.TotalPaidInvoices.ToString(), TextAlignment.Right, true));
        totalRow.Cells.Add(CreateBodyCell(snapshot.TotalBaseSalaryDisplay, TextAlignment.Right, true));
        totalRow.Cells.Add(CreateBodyCell(snapshot.TotalShareableRevenueDisplay, TextAlignment.Right, true));
        totalRow.Cells.Add(CreateBodyCell("—", TextAlignment.Right, false, MutedBrush));
        totalRow.Cells.Add(CreateBodyCell(snapshot.TotalCommissionDisplay, TextAlignment.Right, true, EmeraldBrush));
        totalRow.Cells.Add(CreateBodyCell(snapshot.GrandTotalIncomeDisplay, TextAlignment.Right, true, BrandBrush));
        group.Rows.Add(totalRow);

        table.RowGroups.Add(group);
        doc.Blocks.Add(table);

        // Signature block (2 Star columns)
        var signTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 12, 0, 0) };
        signTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        signTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var signGroup = new TableRowGroup();
        var signRow = new TableRow();
        signRow.Cells.Add(CreateSignatureCell("NGƯỜI LẬP BÁO CÁO", preparedBy));
        signRow.Cells.Add(CreateSignatureCell("GIÁM ĐỐC / QUẢN TRỊ PHÒNG KHÁM", "(Ký, ghi rõ họ tên)"));
        signGroup.Rows.Add(signRow);
        signTable.RowGroups.Add(signGroup);
        doc.Blocks.Add(signTable);

        return doc;
    }

    private static TableCell CreateSummaryCell(string label, string value, Brush valueBrush)
    {
        var cell = new TableCell
        {
            Padding = new Thickness(10, 8, 10, 8),
            BorderBrush = RowBorderBrush,
            BorderThickness = new Thickness(0, 0, 1, 0)
        };
        cell.Blocks.Add(new Paragraph(new Run(label))
        {
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            Foreground = MutedBrush,
            Margin = new Thickness(0, 0, 0, 3)
        });
        cell.Blocks.Add(new Paragraph(new Run(value))
        {
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = valueBrush,
            Margin = new Thickness(0)
        });
        return cell;
    }

    private static TableCell CreateHeaderCell(string text, TextAlignment alignment) =>
        new(new Paragraph(new Run(text))
        {
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = MutedBrush,
            TextAlignment = alignment,
            Margin = new Thickness(0)
        })
        {
            Padding = new Thickness(6, 7, 6, 7),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };

    private static TableCell CreateBodyCell(string text, TextAlignment alignment, bool bold = false, Brush? brush = null) =>
        new(new Paragraph(new Run(text))
        {
            FontSize = 10,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = brush ?? InkBrush,
            TextAlignment = alignment,
            Margin = new Thickness(0)
        })
        {
            Padding = new Thickness(6, 6, 6, 6),
            BorderBrush = RowBorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };

    private static TableCell CreateSignatureCell(string title, string sub)
    {
        var cell = new TableCell { Padding = new Thickness(8, 4, 8, 4) };
        cell.Blocks.Add(new Paragraph(new Run(title))
        {
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 44)
        });
        cell.Blocks.Add(new Paragraph(new Run(sub))
        {
            FontSize = 10,
            Foreground = MutedBrush,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0)
        });
        return cell;
    }

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
