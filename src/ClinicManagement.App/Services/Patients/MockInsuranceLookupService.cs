namespace ClinicManagement.App.Services.Patients;

/// <summary>
/// Mock BHYT verification service validating Vietnamese card format and looking up seeded sample cards (PAT-09, NFR-11).
/// </summary>
public sealed class MockInsuranceLookupService : IInsuranceLookupService
{
    private sealed record SampleCardEntry(
        int LevelId,
        string BenefitGroupLabel,
        DateOnly ValidFrom,
        DateOnly ExpiryDate);

    private readonly Dictionary<string, SampleCardEntry> _knownCards;

    public MockInsuranceLookupService()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var validFromCurrent = new DateOnly(today.Year, 1, 1);
        var validExpiry = today.AddMonths(10);
        var expiredFrom = today.AddMonths(-14);
        var expiredExpiry = today.AddMonths(-2);

        _knownCards = new Dictionary<string, SampleCardEntry>(StringComparer.OrdinalIgnoreCase)
        {
            ["DN4791234567890"] = new(2, "80% (DN - Doanh nghiệp)", validFromCurrent, validExpiry),
            ["GD4799876543210"] = new(1, "100% (GD - Hộ gia đình diện ưu tiên)", validFromCurrent, validExpiry),
            ["HS4790011223344"] = new(2, "80% (HS - Học sinh / Sinh viên)", expiredFrom, expiredExpiry),
            ["TE1795566778899"] = new(3, "50% (TE - Nhóm hỗ trợ mức C)", validFromCurrent, validExpiry),
            ["DN4793344556677"] = new(2, "80% (DN - Doanh nghiệp)", validFromCurrent, validExpiry),
            ["CC1798899001122"] = new(1, "100% (CC - Người có công)", validFromCurrent, validExpiry)
        };
    }

    public Task<InsuranceLookupResult> LookupAsync(string cardNumber, CancellationToken cancellationToken = default)
    {
        var checkedAt = DateTime.Now;
        var normalized = (cardNumber ?? string.Empty).Trim().Replace(" ", string.Empty).ToUpperInvariant();

        if (normalized.Length == 0)
        {
            return Task.FromResult(new InsuranceLookupResult(
                IsValid: false,
                IsExpired: false,
                Message: "Vui lòng nhập mã số thẻ BHYT trước khi tra cứu.",
                NormalizedCardNumber: null,
                SuggestedLevelId: null,
                BenefitGroupLabel: null,
                ValidFrom: null,
                ExpiryDate: null,
                CheckedAt: checkedAt));
        }

        if (normalized.Length < 10 || normalized.Length > 15 || !normalized.All(char.IsAsciiLetterOrDigit))
        {
            return Task.FromResult(new InsuranceLookupResult(
                IsValid: false,
                IsExpired: false,
                Message: "Mã thẻ BHYT không đúng định dạng (cần 10–15 ký tự chữ hoặc số, VD: DN4791234567890).",
                NormalizedCardNumber: normalized,
                SuggestedLevelId: null,
                BenefitGroupLabel: null,
                ValidFrom: null,
                ExpiryDate: null,
                CheckedAt: checkedAt));
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (_knownCards.TryGetValue(normalized, out var known))
        {
            var isExpired = known.ExpiryDate < today;
            var message = isExpired
                ? $"Thẻ BHYT đã hết hạn từ ngày {known.ExpiryDate:dd/MM/yyyy} — không áp dụng quyền lợi bảo hiểm (BR-07)."
                : "Thẻ hợp lệ và còn giá trị sử dụng trên cổng BHXH VN (dữ liệu mô phỏng).";

            return Task.FromResult(new InsuranceLookupResult(
                IsValid: !isExpired,
                IsExpired: isExpired,
                Message: message,
                NormalizedCardNumber: normalized,
                SuggestedLevelId: known.LevelId,
                BenefitGroupLabel: known.BenefitGroupLabel,
                ValidFrom: known.ValidFrom,
                ExpiryDate: known.ExpiryDate,
                CheckedAt: checkedAt));
        }

        // Deterministic format-based mock evaluation for newly entered valid BHYT codes.
        var prefix = normalized.Length >= 2 && char.IsAsciiLetter(normalized[0]) && char.IsAsciiLetter(normalized[1])
            ? normalized[..2]
            : "BH";

        var (levelId, label) = prefix switch
        {
            "CC" or "TE" or "CK" or "CB" or "HN" => (1, $"100% ({prefix} - Nhóm hưởng mức A)"),
            "DN" or "GD" or "HS" or "SV" or "CN" => (2, $"80% ({prefix} - Nhóm hưởng mức B)"),
            _ => (2, $"80% ({prefix} - BHYT phổ thông)")
        };

        var validFrom = new DateOnly(today.Year, 1, 1);
        var expiry = new DateOnly(today.Year, 12, 31);
        if (expiry < today.AddDays(30))
        {
            expiry = today.AddYears(1);
        }

        return Task.FromResult(new InsuranceLookupResult(
            IsValid: true,
            IsExpired: false,
            Message: "Thẻ đúng định dạng và hợp lệ trên cổng tra cứu BHXH (mô phỏng).",
            NormalizedCardNumber: normalized,
            SuggestedLevelId: levelId,
            BenefitGroupLabel: label,
            ValidFrom: validFrom,
            ExpiryDate: expiry,
            CheckedAt: checkedAt));
    }
}
