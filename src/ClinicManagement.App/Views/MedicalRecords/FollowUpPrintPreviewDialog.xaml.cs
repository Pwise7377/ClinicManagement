using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ClinicManagement.App.Services.MedicalRecords;

namespace ClinicManagement.App.Views.MedicalRecords;

public partial class FollowUpPrintPreviewDialog : Window
{
    private readonly ExaminationSessionDetail _session;
    private readonly string _diagnosis;
    private readonly string _note;
    private readonly DateOnly _followUpDate;

    public FollowUpPrintPreviewDialog(
        ExaminationSessionDetail session,
        string diagnosis,
        string note,
        DateOnly followUpDate)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _diagnosis = diagnosis ?? string.Empty;
        _note = note ?? string.Empty;
        _followUpDate = followUpDate;

        InitializeComponent();

        PreviewTitleText.Text = $"Phiếu hẹn tái khám — {_session.PatientName} ({_session.PatientCode})";
        DocumentViewer.Document = FollowUpPrintDocumentBuilder.Build(_session, _diagnosis, _note, _followUpDate);
    }

    private void OnPrintClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var printDoc = FollowUpPrintDocumentBuilder.Build(_session, _diagnosis, _note, _followUpDate);
        printDoc.PageWidth = dialog.PrintableAreaWidth;
        printDoc.PageHeight = dialog.PrintableAreaHeight;
        printDoc.ColumnWidth = double.PositiveInfinity;

        IDocumentPaginatorSource paginatorSource = printDoc;
        dialog.PrintDocument(paginatorSource.DocumentPaginator, $"MedClinic_PhieuTaiKham_{_session.PatientCode}");
    }
}
