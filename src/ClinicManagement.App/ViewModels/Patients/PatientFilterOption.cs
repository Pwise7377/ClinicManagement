namespace ClinicManagement.App.ViewModels.Patients;

public sealed record TierFilterOption(int? TierId, string DisplayName);
public sealed record PatientTypeFilterOption(bool? IsReturning, string DisplayName);
