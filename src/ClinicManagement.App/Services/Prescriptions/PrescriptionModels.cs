using ClinicManagement.App.Services.Patients;

namespace ClinicManagement.App.Services.Prescriptions;

/// <summary>
/// Medicine catalog record mirroring <see cref="ClinicManagement.App.Models.Medicine"/>
/// so EfCorePrescriptionService can project directly from ClinicDbContext without UI changes.
/// </summary>
public sealed record MedicineCatalogItem(
    int MedicineId,
    string Name,
    string ActiveIngredient,
    string Unit,
    decimal Price,
    int StockQuantity,
    bool IsInsuranceCovered,
    bool IsActive,
    string DefaultDosage = "");

/// <summary>
/// Single line item inside a prescription, mirroring <see cref="ClinicManagement.App.Models.PrescriptionDetail"/>
/// joined with its <see cref="ClinicManagement.App.Models.Medicine"/>.
/// </summary>
public sealed record PrescriptionItemDetail(
    int DetailId,
    int MedicineId,
    string MedicineName,
    string ActiveIngredient,
    string Unit,
    int Quantity,
    decimal UnitPrice,
    int StockQuantity,
    bool IsInsuranceCovered,
    string Dosage);

/// <summary>
/// Full prescription aggregate bound to a clinical visit/appointment (BR-03, RX-01..RX-06).
/// </summary>
public sealed record PrescriptionDetailModel(
    int PrescriptionId,
    int VisitId,
    int AppointmentId,
    DateTime CreatedAt,
    bool IsLockedByPaidInvoice,
    IReadOnlyList<PrescriptionItemDetail> Items);

public sealed record PrescriptionItemInput(
    int MedicineId,
    int Quantity,
    string Dosage);

public sealed record SavePrescriptionRequest(
    int AppointmentId,
    int? VisitId,
    int PatientId,
    IReadOnlyList<PatientAllergyInput> PatientAllergies,
    IReadOnlyList<PrescriptionItemInput> Items,
    bool AllowAllergyOverride = false);

public sealed record SavePrescriptionResult(
    bool Succeeded,
    string Message,
    PrescriptionDetailModel? Prescription = null)
{
    public static SavePrescriptionResult Success(string message, PrescriptionDetailModel prescription) =>
        new(true, message, prescription);

    public static SavePrescriptionResult Failure(string message) =>
        new(false, message, null);
}

public sealed record AllergyConflictMatch(
    bool HasConflict,
    string MatchedAllergyIngredient,
    string MatchedAllergyNote,
    string Reason);

/// <summary>
/// Deterministic rule-based drug-allergy checker (RX-06 — no LLM).
/// Shared between InMemoryPrescriptionService, UI live checks, and the upcoming EfCorePrescriptionService.
/// </summary>
public static class AllergyConflictDetector
{
    private static readonly (string GroupName, string[] Keywords)[] CrossReactivityGroups =
    [
        ("Penicillin / Beta-lactam", ["penicillin", "amoxicillin", "ampicillin", "augmentin", "cloxacillin", "oxacillin", "beta-lactam", "betalactam"]),
        ("NSAID", ["nsaid", "aspirin", "ibuprofen", "diclofenac", "meloxicam", "naproxen", "ketoprofen", "celecoxib", "piroxicam", "kháng viêm không steroid"]),
        ("Cephalosporin", ["cephalosporin", "cefuroxime", "cefixime", "cephalexin", "cefaclor", "ceftriaxone"]),
        ("Sulfonamide", ["sulfonamide", "sulfa", "sulfamethoxazole", "cotrimoxazole", "co-trimoxazole", "biseptol"]),
        ("Macrolid", ["macrolid", "azithromycin", "erythromycin", "clarithromycin"]),
        ("Paracetamol / Acetaminophen", ["paracetamol", "acetaminophen"])
    ];

    public static AllergyConflictMatch Check(
        string medicineName,
        string medicineActiveIngredient,
        IReadOnlyList<PatientAllergyInput>? patientAllergies)
    {
        if (patientAllergies is null || patientAllergies.Count == 0)
        {
            return new AllergyConflictMatch(false, string.Empty, string.Empty, string.Empty);
        }

        var medCorpus = $"{medicineName} {medicineActiveIngredient}".ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(medCorpus))
        {
            return new AllergyConflictMatch(false, string.Empty, string.Empty, string.Empty);
        }

        foreach (var allergy in patientAllergies)
        {
            var allergenRaw = allergy.ActiveIngredient?.Trim() ?? string.Empty;
            if (allergenRaw.Length < 2)
            {
                continue;
            }

            var allergenCorpus = $"{allergenRaw} {allergy.Note}".ToLowerInvariant();

            // 1. Direct token overlap (e.g., "Penicillin" inside "Amoxicillin trihydrat (nhóm Penicillin)")
            var allergenTokens = ExtractSignificantTokens(allergenRaw);
            foreach (var token in allergenTokens)
            {
                if (medCorpus.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    return new AllergyConflictMatch(
                        true,
                        allergenRaw,
                        allergy.Note ?? string.Empty,
                        $"Trùng hoạt chất dị ứng \"{allergenRaw}\" đã ghi nhận của bệnh nhân.");
                }
            }

            // 2. Known clinical cross-reactivity group check (e.g., Penicillin <-> Amoxicillin, NSAID <-> Ibuprofen)
            foreach (var (groupName, keywords) in CrossReactivityGroups)
            {
                var allergyInGroup = keywords.Any(k => allergenCorpus.Contains(k, StringComparison.OrdinalIgnoreCase));
                if (!allergyInGroup)
                {
                    continue;
                }

                var medInGroup = keywords.Any(k => medCorpus.Contains(k, StringComparison.OrdinalIgnoreCase));
                if (medInGroup)
                {
                    return new AllergyConflictMatch(
                        true,
                        allergenRaw,
                        allergy.Note ?? string.Empty,
                        $"Nguy cơ dị ứng chéo nhóm {groupName} với tiền sử dị ứng \"{allergenRaw}\" của bệnh nhân.");
                }
            }
        }

        return new AllergyConflictMatch(false, string.Empty, string.Empty, string.Empty);
    }

    private static IEnumerable<string> ExtractSignificantTokens(string text)
    {
        char[] separators = [' ', ',', ';', '(', ')', '/', '-', '+'];
        foreach (var part in text.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Length >= 4)
            {
                yield return part.ToLowerInvariant();
            }
        }
    }
}
