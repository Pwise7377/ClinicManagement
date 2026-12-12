using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ClinicManagement.App.Services.Dashboard;

namespace ClinicManagement.App.Views.Dashboard;

public partial class DashboardPrintPreviewDialog : Window
{
    private readonly DashboardSnapshot _snapshot;
    private readonly string _preparedBy;

    public DashboardPrintPreviewDialog(DashboardSnapshot snapshot, string preparedBy)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _preparedBy = preparedBy ?? string.Empty;

        InitializeComponent();

        PreviewTitleText.Text = $"Báo cáo tổng quan — {_snapshot.PeriodDisplayLabel}";
        DocumentViewer.Document = DashboardPrintDocumentBuilder.Build(_snapshot, _preparedBy);
    }

    private void OnPrintClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var printDoc = DashboardPrintDocumentBuilder.Build(_snapshot, _preparedBy);
        printDoc.PageWidth = dialog.PrintableAreaWidth;
        printDoc.PageHeight = dialog.PrintableAreaHeight;
        printDoc.ColumnWidth = double.PositiveInfinity;

        IDocumentPaginatorSource paginatorSource = printDoc;
        dialog.PrintDocument(paginatorSource.DocumentPaginator, $"MedClinic_BaoCaoTongQuan_{_snapshot.GeneratedAt:yyyyMMdd}");
    }
}
