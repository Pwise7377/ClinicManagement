using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.Services.Prescriptions;

namespace ClinicManagement.App.Views.Prescriptions;

public partial class PrescriptionPrintPreviewDialog : Window
{
    private readonly ExaminationSessionDetail _session;
    private readonly int? _prescriptionId;
    private readonly string _diagnosis;
    private readonly string _doctorNote;
    private readonly DateOnly? _followUpDate;
    private readonly IReadOnlyList<PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine> _lines;

    public PrescriptionPrintPreviewDialog(
        ExaminationSessionDetail session,
        int? prescriptionId,
        string diagnosis,
        string doctorNote,
        DateOnly? followUpDate,
        IReadOnlyList<PrescriptionPrintDocumentBuilder.PrintablePrescriptionLine> lines)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _prescriptionId = prescriptionId;
        _diagnosis = diagnosis ?? string.Empty;
        _doctorNote = doctorNote ?? string.Empty;
        _followUpDate = followUpDate;
        _lines = lines ?? throw new ArgumentNullException(nameof(lines));

        InitializeComponent();

        var rxLabel = _prescriptionId.HasValue ? $"Đơn #{_prescriptionId.Value}" : "Bản xem trước";
        PreviewTitleText.Text = $"Đơn thuốc ({rxLabel}) — {_session.PatientName} ({_session.PatientCode})";
        DocumentViewer.Document = PrescriptionPrintDocumentBuilder.Build(
            _session,
            _prescriptionId,
            _diagnosis,
            _doctorNote,
            _followUpDate,
            _lines);
    }

    private void OnPrintClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var printDoc = PrescriptionPrintDocumentBuilder.Build(
            _session,
            _prescriptionId,
            _diagnosis,
            _doctorNote,
            _followUpDate,
            _lines);
        printDoc.PageWidth = dialog.PrintableAreaWidth;
        printDoc.PageHeight = dialog.PrintableAreaHeight;
        printDoc.ColumnWidth = double.PositiveInfinity;

        IDocumentPaginatorSource paginatorSource = printDoc;
        dialog.PrintDocument(paginatorSource.DocumentPaginator, $"MedClinic_DonThuoc_{_session.PatientCode}");
    }
}
