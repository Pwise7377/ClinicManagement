namespace ClinicManagement.App.ViewModels.Appointments;

public sealed record SpecialtyFilterOption(int? SpecialtyId, string DisplayName);
public sealed record DoctorFilterOption(int? DoctorId, string DisplayName);
public sealed record StatusFilterOption(string? Status, string DisplayName);
