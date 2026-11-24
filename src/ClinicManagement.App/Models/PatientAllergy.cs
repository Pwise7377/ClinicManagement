namespace ClinicManagement.App.Models;

public class PatientAllergy
{
    public int AllergyId { get; set; }

    // FK 
    public int PatientId { get; set; } 
    public Patient Patient { get; set; } = null!;

    public string ActiveIngredient { get; set; }
    public string Note { get; set; }
}