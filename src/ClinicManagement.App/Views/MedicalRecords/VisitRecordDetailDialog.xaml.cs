using System.Windows;
using ClinicManagement.App.Services.MedicalRecords;
using ClinicManagement.App.ViewModels.MedicalRecords;

namespace ClinicManagement.App.Views.MedicalRecords;

public partial class VisitRecordDetailDialog : Window
{
    public VisitRecordDetailDialog(VisitRecordDetail visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        InitializeComponent();
        DataContext = new VisitDetailDialogViewModel(visit);
    }

    private sealed class VisitDetailDialogViewModel
    {
        private readonly ClinicalHistoryCardViewModel _card;

        public VisitDetailDialogViewModel(VisitRecordDetail model)
        {
            Model = model;
            _card = new ClinicalHistoryCardViewModel(model, isLatest: false);
        }

        public VisitRecordDetail Model { get; }
        public string VisitCode => _card.VisitCode;
        public string PatientName => Model.PatientName;
        public string PatientCode => Model.PatientCode;
        public string VisitDateTimeDisplay => _card.VisitDateTimeDisplay;
        public string DoctorAndSpecialty => _card.DoctorAndSpecialty;
        public string FollowUpDisplay => _card.FollowUpDisplay;
        public string AppointmentReason => _card.AppointmentReason;
        public string InvoiceSummary => _card.InvoiceSummary;
        public string Symptoms => _card.Symptoms;
        public string Diagnosis => _card.Diagnosis;
        public string Note => _card.Note;
        public string ServicesSummary => _card.ServicesSummary;
        public bool HasPrescription => _card.HasPrescription;
    }
}
