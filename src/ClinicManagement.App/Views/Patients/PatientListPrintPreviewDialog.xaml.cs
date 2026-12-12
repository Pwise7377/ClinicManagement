using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ClinicManagement.App.Services.Patients;

namespace ClinicManagement.App.Views.Patients;

public partial class PatientListPrintPreviewDialog : Window
{
    private readonly IReadOnlyList<PatientListItem> _patients;
    private readonly string _filterDescription;

    public PatientListPrintPreviewDialog(
        IReadOnlyList<PatientListItem> patients,
        string filterDescription)
    {
        _patients = patients ?? throw new ArgumentNullException(nameof(patients));
        _filterDescription = filterDescription ?? string.Empty;

        InitializeComponent();

        PreviewTitleText.Text = $"Xem trước danh sách bệnh nhân ({_patients.Count} hồ sơ)";
        DocumentViewer.Document = PatientListPrintDocumentBuilder.Build(_patients, _filterDescription);
    }

    private void OnPrintClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var printDoc = PatientListPrintDocumentBuilder.Build(_patients, _filterDescription);
        printDoc.PageWidth = dialog.PrintableAreaWidth;
        printDoc.PageHeight = dialog.PrintableAreaHeight;
        printDoc.ColumnWidth = double.PositiveInfinity;

        IDocumentPaginatorSource paginatorSource = printDoc;
        dialog.PrintDocument(paginatorSource.DocumentPaginator, "MedClinic_DanhSachBenhNhan");
    }
}
