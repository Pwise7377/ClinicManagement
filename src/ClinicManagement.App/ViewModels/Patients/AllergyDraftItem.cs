namespace ClinicManagement.App.ViewModels.Patients;

public sealed record AllergyDraftItem(string ActiveIngredient, string Note)
{
    public string DisplayNote => string.IsNullOrWhiteSpace(Note) ? "—" : Note;
}
