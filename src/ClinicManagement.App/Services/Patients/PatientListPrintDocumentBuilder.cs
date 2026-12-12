using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ClinicManagement.App.Services.Patients;

/// <summary>
/// Builds a clean WPF FlowDocument for printing / exporting the administrative patient list (NFR-08, BR-13).
/// Uses pure proportional Star widths so WPF FlowDocument TableLayout never collapses columns.
/// </summary>
public static class PatientListPrintDocumentBuilder
{
    private static readonly FontFamily FallbackFont =
        new("pack://application:,,,/ClinicManagement.App;component/Assets/Fonts/#Be Vietnam Pro, Segoe UI");

    private static FontFamily ResolveFont() =>
        Application.Current?.TryFindResource("Clinic.Font.Family") as FontFamily ?? FallbackFont;

    private static readonly Brush BrandBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x58, 0x9E));
    private static readonly Brush InkBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x1C, 0x30));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly Brush HeaderFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xF4, 0xFF));
    private static readonly Brush AltRowFill = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));

    public static FlowDocument Build(IReadOnlyList<PatientListItem> patients, string filterDescription)
    {
        ArgumentNullException.ThrowIfNull(patients);

        var doc = new FlowDocument
        {
            FontFamily = ResolveFont(),
            FontSize = 11.5,
            Foreground = InkBrush,
            PagePadding = new Thickness(38),
            ColumnWidth = double.PositiveInfinity,
            PageWidth = 793.7, // A4 width at 96 DPI
            Background = Brushes.White
        };

        var header = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
        header.Inlines.Add(new Run("PHÒNG KHÁM ĐA KHOA NGOẠI TRÚ MEDCLINIC\n")
        {
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = BrandBrush
        });
        header.Inlines.Add(new Run("Địa chỉ: Khu phố 6, P. Linh Trung, TP. Thủ Đức, TP.HCM  •  Hotline: 1900 6868")
        {
            FontSize = 10.5,
            Foreground = MutedBrush
        });
        doc.Blocks.Add(header);

        var title = new Paragraph
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 12)
        };
        title.Inlines.Add(new Run("DANH SÁCH HỒ SƠ HÀNH CHÍNH BỆNH NHÂN\n")
        {
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = InkBrush
        });
        title.Inlines.Add(new Run($"Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}   •   Số lượng: {patients.Count} hồ sơ")
        {
            FontSize = 10.5,
            Foreground = MutedBrush
        });
        if (!string.IsNullOrWhiteSpace(filterDescription))
        {
            title.Inlines.Add(new Run($"\nBộ lọc áp dụng: {filterDescription}")
            {
                FontSize = 10,
                FontStyle = FontStyles.Italic,
                Foreground = MutedBrush
            });
        }
        doc.Blocks.Add(title);

        // Pure proportional Star weights totaling 100* (never mix Pixel & Star in WPF FlowDocument Table).
        var table = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 0, 0, 14),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0.75)
        };

        double[] weights = [6, 11, 24, 12, 8, 15, 10, 14];
        foreach (var w in weights)
        {
            table.Columns.Add(new TableColumn { Width = new GridLength(w, GridUnitType.Star) });
        }

        var group = new TableRowGroup();
        table.RowGroups.Add(group);

        var headerRow = new TableRow { Background = HeaderFill };
        string[] headers = ["STT", "Mã BN", "Họ và tên", "Ngày sinh", "GT", "Số điện thoại", "Hạng", "Khám gần nhất"];
        TextAlignment[] alignments =
        [
            TextAlignment.Center,
            TextAlignment.Left,
            TextAlignment.Left,
            TextAlignment.Center,
            TextAlignment.Center,
            TextAlignment.Left,
            TextAlignment.Center,
            TextAlignment.Center
        ];

        for (var i = 0; i < headers.Length; i++)
        {
            headerRow.Cells.Add(CreateCell(headers[i], alignments[i], FontWeights.Bold, BrandBrush));
        }
        group.Rows.Add(headerRow);

        for (var i = 0; i < patients.Count; i++)
        {
            var p = patients[i];
            var row = new TableRow
            {
                Background = i % 2 == 1 ? AltRowFill : Brushes.White
            };

            var lastVisit = p.LastVisitDate.HasValue
                ? p.LastVisitDate.Value.ToString("dd/MM/yyyy")
                : "Chưa khám";

            row.Cells.Add(CreateCell((i + 1).ToString(), TextAlignment.Center, FontWeights.Normal, MutedBrush));
            row.Cells.Add(CreateCell(p.PatientCode, TextAlignment.Left, FontWeights.SemiBold, BrandBrush));
            row.Cells.Add(CreateCell(p.FullName, TextAlignment.Left, FontWeights.SemiBold, InkBrush));
            row.Cells.Add(CreateCell(p.DateOfBirth.ToString("dd/MM/yyyy"), TextAlignment.Center, FontWeights.Normal, InkBrush));
            row.Cells.Add(CreateCell(p.Gender, TextAlignment.Center, FontWeights.Normal, InkBrush));
            row.Cells.Add(CreateCell(p.Phone, TextAlignment.Left, FontWeights.Normal, InkBrush));
            row.Cells.Add(CreateCell(p.TierName, TextAlignment.Center, FontWeights.SemiBold, InkBrush));
            row.Cells.Add(CreateCell(lastVisit, TextAlignment.Center, FontWeights.Normal, MutedBrush));

            group.Rows.Add(row);
        }

        doc.Blocks.Add(table);

        var note = new Paragraph
        {
            Margin = new Thickness(0, 2, 0, 0),
            FontSize = 10,
            FontStyle = FontStyles.Italic,
            Foreground = MutedBrush
        };
        note.Inlines.Add(new Run("Lưu ý bảo mật (BR-13): Danh sách chỉ chứa thông tin hành chính phục vụ tiếp đón và điều phối, không bao gồm chẩn đoán hay chi tiết lâm sàng."));
        doc.Blocks.Add(note);

        return doc;
    }

    private static TableCell CreateCell(
        string text,
        TextAlignment alignment,
        FontWeight fontWeight,
        Brush foreground)
    {
        var paragraph = new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            TextAlignment = alignment,
            FontWeight = fontWeight,
            Foreground = foreground
        };

        return new TableCell(paragraph)
        {
            Padding = new Thickness(6, 5, 6, 5),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0.5, 0.5)
        };
    }
}
