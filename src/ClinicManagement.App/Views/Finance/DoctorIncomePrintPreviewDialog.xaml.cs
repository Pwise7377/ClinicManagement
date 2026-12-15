using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ClinicManagement.App.Services.Finance;

namespace ClinicManagement.App.Views.Finance;

public partial class DoctorIncomePrintPreviewDialog : Window
{
    private readonly DoctorIncomeReportSnapshot _snapshot;
    private readonly string _preparedBy;

    public DoctorIncomePrintPreviewDialog(DoctorIncomeReportSnapshot snapshot, string preparedBy)
    {
        InitializeComponent();
        _snapshot = snapshot;
        _preparedBy = preparedBy;

        PreviewTitleText.Text = $"Xem trước báo cáo thu nhập bác sĩ — {snapshot.MonthDisplay}";
        DocumentViewer.Document = DoctorIncomePrintDocumentBuilder.Build(snapshot, preparedBy);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 36);
    }

    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        var printDialog = new PrintDialog();
        if (printDialog.ShowDialog() != true)
        {
            return;
        }

        var printDoc = DoctorIncomePrintDocumentBuilder.Build(_snapshot, _preparedBy);
        printDoc.PageWidth = printDialog.PrintableAreaWidth;
        printDoc.PageHeight = printDialog.PrintableAreaHeight;
        printDoc.ColumnWidth = double.PositiveInfinity;

        IDocumentPaginatorSource paginatorSource = printDoc;
        printDialog.PrintDocument(
            paginatorSource.DocumentPaginator,
            $"MedClinic_BaoCaoThuNhap_{_snapshot.Year}{_snapshot.Month:D2}");
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
