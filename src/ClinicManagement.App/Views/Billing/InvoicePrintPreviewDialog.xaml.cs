using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ClinicManagement.App.Services.Billing;

namespace ClinicManagement.App.Views.Billing;

public partial class InvoicePrintPreviewDialog : Window
{
    private readonly InvoiceDetail _invoice;

    public InvoicePrintPreviewDialog(InvoiceDetail invoice)
    {
        _invoice = invoice ?? throw new ArgumentNullException(nameof(invoice));
        InitializeComponent();

        TitleHeader.Text = $"Xem trước hóa đơn {invoice.InvoiceCode} — {invoice.PatientName}";
        DocumentViewer.Document = InvoicePrintDocumentBuilder.Build(_invoice);
    }

    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        var printDialog = new PrintDialog();
        if (printDialog.ShowDialog() != true)
        {
            return;
        }

        // Rebuild a fresh FlowDocument sized to the selected printer's printable area so preview stays intact.
        var printDoc = InvoicePrintDocumentBuilder.Build(_invoice);
        printDoc.PageWidth = printDialog.PrintableAreaWidth;
        printDoc.PageHeight = printDialog.PrintableAreaHeight;
        printDoc.ColumnWidth = double.PositiveInfinity;

        var paginator = ((IDocumentPaginatorSource)printDoc).DocumentPaginator;
        printDialog.PrintDocument(paginator, $"HoaDon_{_invoice.InvoiceCode}");
    }
}
