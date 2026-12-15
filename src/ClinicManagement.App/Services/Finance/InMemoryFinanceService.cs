using System.Globalization;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Billing;
using ClinicManagement.App.Services.Notifications;
using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Finance;

public sealed class InMemoryFinanceService : IFinanceService
{
    private readonly IAuthorizationService? _authorizationService;
    private readonly INotificationService? _notificationService;
    private readonly List<DiscountRecord> _discounts;
    private readonly List<IncomeSpecialtyOption> _specialties;
    private readonly List<DoctorCompProfile> _doctors;

    public InMemoryFinanceService(
        IAuthorizationService? authorizationService,
        INotificationService? notificationService = null)
    {
        _authorizationService = authorizationService;
        _notificationService = notificationService;
        _discounts = CreateSeedDiscounts();
        _specialties = CreateSeedSpecialties();
        _doctors = CreateSeedDoctorProfiles();
    }

    public bool IsMockDataSource => true;

    public Task<IReadOnlyList<DiscountApprovalItem>> GetDiscountRequestsAsync(
        DiscountApprovalQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ApproveManualDiscount);

        IEnumerable<DiscountRecord> filtered = _discounts;
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            filtered = filtered.Where(d =>
                d.InvoiceCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.PatientName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.PatientCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.Reason.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.RequestedByName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.StatusFilter))
        {
            filtered = filtered.Where(d => string.Equals(d.Status, query.StatusFilter, StringComparison.Ordinal));
        }

        IReadOnlyList<DiscountApprovalItem> result = filtered
            .OrderBy(d => string.Equals(d.Status, ManualDiscountStatuses.Pending, StringComparison.Ordinal) ? 0 : 1)
            .ThenByDescending(d => d.RequestedAt)
            .Select(ToDiscountItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<DiscountApprovalStats> GetDiscountStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ApproveManualDiscount);

        var pending = _discounts.Where(d => string.Equals(d.Status, ManualDiscountStatuses.Pending, StringComparison.Ordinal)).ToList();
        var approved = _discounts.Where(d => string.Equals(d.Status, ManualDiscountStatuses.Approved, StringComparison.Ordinal)).ToList();
        var rejectedCount = _discounts.Count(d => string.Equals(d.Status, ManualDiscountStatuses.Rejected, StringComparison.Ordinal));

        return Task.FromResult(new DiscountApprovalStats(
            TotalCount: _discounts.Count,
            PendingCount: pending.Count,
            ApprovedCount: approved.Count,
            RejectedCount: rejectedCount,
            PendingDiscountTotal: pending.Sum(d => d.ProposedManualDiscount),
            ApprovedDiscountTotal: approved.Sum(d => d.ProposedManualDiscount)));
    }

    public Task<FinanceOperationResult<DiscountApprovalItem>> ApproveDiscountAsync(
        DiscountDecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ApproveManualDiscount);

        var target = _discounts.FirstOrDefault(d => d.InvoiceId == request.InvoiceId);
        if (target is null)
        {
            return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Failure("Không tìm thấy đề xuất giảm giá."));
        }

        if (string.Equals(target.InvoiceStatus, InvoiceStatuses.Paid, StringComparison.Ordinal))
        {
            return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Failure(
                $"Hóa đơn {target.InvoiceCode} đã thanh toán, không thể thay đổi giảm giá (BR-09)."));
        }

        if (!string.Equals(target.Status, ManualDiscountStatuses.Pending, StringComparison.Ordinal))
        {
            return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Failure("Đề xuất giảm giá này đã được xử lý trước đó."));
        }

        target.Status = ManualDiscountStatuses.Approved;
        target.ReviewedByName = string.IsNullOrWhiteSpace(request.ReviewerName) ? "Quản trị viên" : request.ReviewerName;
        target.ReviewedAt = DateTime.Now;
        target.ReviewNote = string.IsNullOrWhiteSpace(request.ReviewNote) ? "Đã phê duyệt giảm giá thủ công" : request.ReviewNote.Trim();

        var viAmount = string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0} đ", target.ProposedManualDiscount);
        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Receptionist,
            Category: NotificationCategories.Discount,
            Severity: NotificationSeverities.Success,
            Title: $"Đã duyệt giảm giá — {target.InvoiceCode}",
            Message: $"{target.ReviewedByName} đã duyệt giảm {viAmount} cho BN {target.PatientName}. Sẵn sàng thu tiền.",
            TargetModuleId: "invoices",
            ActorName: target.ReviewedByName));

        return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Success(
            $"Đã duyệt giảm giá {viAmount} cho hóa đơn {target.InvoiceCode} ({target.PatientName}).",
            ToDiscountItem(target)));
    }

    public Task<FinanceOperationResult<DiscountApprovalItem>> RejectDiscountAsync(
        DiscountDecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ApproveManualDiscount);

        if (string.IsNullOrWhiteSpace(request.ReviewNote))
        {
            return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Failure("Vui lòng nhập lý do từ chối giảm giá."));
        }

        var target = _discounts.FirstOrDefault(d => d.InvoiceId == request.InvoiceId);
        if (target is null)
        {
            return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Failure("Không tìm thấy đề xuất giảm giá."));
        }

        if (string.Equals(target.InvoiceStatus, InvoiceStatuses.Paid, StringComparison.Ordinal))
        {
            return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Failure(
                $"Hóa đơn {target.InvoiceCode} đã thanh toán, không thể chỉnh sửa (BR-09)."));
        }

        if (!string.Equals(target.Status, ManualDiscountStatuses.Pending, StringComparison.Ordinal))
        {
            return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Failure("Đề xuất giảm giá này đã được xử lý trước đó."));
        }

        target.Status = ManualDiscountStatuses.Rejected;
        target.ReviewedByName = string.IsNullOrWhiteSpace(request.ReviewerName) ? "Quản trị viên" : request.ReviewerName;
        target.ReviewedAt = DateTime.Now;
        target.ReviewNote = request.ReviewNote.Trim();

        _notificationService?.Publish(new PublishNotificationRequest(
            TargetRole: ShellRole.Receptionist,
            Category: NotificationCategories.Discount,
            Severity: NotificationSeverities.Danger,
            Title: $"Từ chối giảm giá — {target.InvoiceCode}",
            Message: $"{target.ReviewedByName} từ chối đề xuất giảm giá cho BN {target.PatientName}. Lý do: {target.ReviewNote}",
            TargetModuleId: "invoices",
            ActorName: target.ReviewedByName));

        return Task.FromResult(FinanceOperationResult<DiscountApprovalItem>.Success(
            $"Đã từ chối đề xuất giảm giá cho hóa đơn {target.InvoiceCode}.",
            ToDiscountItem(target)));
    }

    public Task<IReadOnlyList<IncomeSpecialtyOption>> GetSpecialtyOptionsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewDoctorIncomeReport);
        IReadOnlyList<IncomeSpecialtyOption> result = _specialties.ToList();
        return Task.FromResult(result);
    }

    public Task<DoctorIncomeReportSnapshot> GetDoctorIncomeReportAsync(
        int year,
        int month,
        int? specialtyId = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewDoctorIncomeReport);

        IEnumerable<DoctorCompProfile> filtered = _doctors;
        if (specialtyId.HasValue && specialtyId.Value > 0)
        {
            filtered = filtered.Where(d => d.SpecialtyId == specialtyId.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            filtered = filtered.Where(d =>
                d.DoctorName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.DoctorCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.SpecialtyName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        // Deterministic monthly factor so switching months shows realistic variation
        var monthFactor = 0.86m + ((month * 7 + year) % 5) * 0.06m;
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var items = new List<DoctorIncomeItem>();

        foreach (var profile in filtered)
        {
            var invoiceCount = Math.Max(4, (int)Math.Round(profile.BaselineInvoiceCount * monthFactor));
            var shareableRevenue = Math.Round(profile.BaselineShareableRevenue * monthFactor / 10_000m) * 10_000m;
            var commission = Math.Round(shareableRevenue * profile.RevenueShareRate / 100m, 0);
            var totalIncome = profile.BaseSalary + commission;

            var samplePatients = new[]
            {
                "Nguyễn Minh Quân", "Trần Thị Thu Hà", "Lê Hoàng Phúc",
                "Phạm Ngọc Mai", "Võ Thanh Tùng", "Bùi Quốc Bảo"
            };

            var breakdownCount = Math.Min(6, invoiceCount);
            var perSampleShareable = Math.Round(shareableRevenue / invoiceCount / 5_000m) * 5_000m;
            var breakdowns = new List<DoctorIncomeInvoiceBreakdown>();
            for (var i = 0; i < breakdownCount; i++)
            {
                var day = Math.Clamp(daysInMonth - i * 3 - (profile.DoctorId % 3), 1, daysInMonth);
                var paidAt = new DateTime(year, month, day, 9 + (i % 7), (i * 15) % 60, 0);
                var consultAndService = perSampleShareable;
                var medicineTotal = 95_000m + (i * 25_000m);
                var doctorShare = Math.Round(consultAndService * profile.RevenueShareRate / 100m, 0);
                breakdowns.Add(new DoctorIncomeInvoiceBreakdown(
                    InvoiceCode: $"HD-{year}{month:D2}{day:D2}-{(profile.DoctorId * 10 + i + 1):D3}",
                    PaidAt: paidAt,
                    PatientName: samplePatients[(profile.DoctorId + i) % samplePatients.Length],
                    ConsultationAndServiceTotal: consultAndService,
                    MedicineTotal: medicineTotal,
                    ShareableAmount: consultAndService,
                    DoctorShareAmount: doctorShare));
            }

            items.Add(new DoctorIncomeItem(
                profile.DoctorId,
                profile.DoctorCode,
                profile.DoctorName,
                profile.SpecialtyId,
                profile.SpecialtyName,
                invoiceCount,
                profile.BaseSalary,
                shareableRevenue,
                profile.RevenueShareRate,
                commission,
                totalIncome,
                breakdowns));
        }

        items = items.OrderByDescending(x => x.TotalIncome).ToList();

        return Task.FromResult(new DoctorIncomeReportSnapshot(
            Year: year,
            Month: month,
            TotalDoctors: items.Count,
            TotalPaidInvoices: items.Sum(x => x.PaidInvoiceCount),
            TotalBaseSalary: items.Sum(x => x.BaseSalary),
            TotalShareableRevenue: items.Sum(x => x.ShareableRevenue),
            TotalCommission: items.Sum(x => x.CommissionAmount),
            GrandTotalIncome: items.Sum(x => x.TotalIncome),
            Doctors: items));
    }

    private static DiscountApprovalItem ToDiscountItem(DiscountRecord d) => new(
        d.InvoiceId,
        d.InvoiceCode,
        d.PatientCode,
        d.PatientName,
        d.PatientTierName,
        d.DoctorName,
        d.SpecialtyName,
        d.GrossTotal,
        d.InsuranceAmount,
        d.TierDiscount,
        d.ProposedManualDiscount,
        d.Reason,
        d.Status,
        d.InvoiceStatus,
        d.RequestedByName,
        d.RequestedAt,
        d.ReviewedByName,
        d.ReviewedAt,
        d.ReviewNote);

    private static List<DiscountRecord> CreateSeedDiscounts()
    {
        var now = DateTime.Now;
        return
        [
            new()
            {
                InvoiceId = 101, InvoiceCode = $"HD-{now:yyyyMMdd}-001",
                PatientCode = "BN0001", PatientName = "Nguyễn Minh Quân", PatientTierName = "VIP (-5%)",
                DoctorName = "BS. Nguyễn Văn An", SpecialtyName = "Nội tổng quát",
                GrossTotal = 850_000m, InsuranceAmount = 320_000m, TierDiscount = 26_500m,
                ProposedManualDiscount = 80_000m,
                Reason = "Bệnh nhân cao tuổi tái khám nhiều lần trong tháng, lễ tân đề xuất hỗ trợ thêm chi phí siêu âm.",
                Status = ManualDiscountStatuses.Pending, InvoiceStatus = InvoiceStatuses.Unpaid,
                RequestedByName = "Trần Thị Bình", RequestedAt = now.AddMinutes(-35)
            },
            new()
            {
                InvoiceId = 102, InvoiceCode = $"HD-{now:yyyyMMdd}-004",
                PatientCode = "BN0004", PatientName = "Phạm Ngọc Mai", PatientTierName = "Thường",
                DoctorName = "BS. Võ Hoàng Nam", SpecialtyName = "Mắt",
                GrossTotal = 540_000m, InsuranceAmount = 0m, TierDiscount = 0m,
                ProposedManualDiscount = 50_000m,
                Reason = "Sinh viên xuất trình thẻ giảm giá chương trình khám mắt cộng đồng tháng 12.",
                Status = ManualDiscountStatuses.Pending, InvoiceStatus = InvoiceStatuses.Unpaid,
                RequestedByName = "Lê Mỹ Hương", RequestedAt = now.AddHours(-1).AddMinutes(-15)
            },
            new()
            {
                InvoiceId = 103, InvoiceCode = $"HD-{now:yyyyMMdd}-006",
                PatientCode = "BN0006", PatientName = "Đỗ Khánh Linh", PatientTierName = "Thường",
                DoctorName = "BS. Trần Minh Châu", SpecialtyName = "Nhi khoa",
                GrossTotal = 690_000m, InsuranceAmount = 210_000m, TierDiscount = 0m,
                ProposedManualDiscount = 100_000m,
                Reason = "Bệnh nhi hộ cận nghèo có giấy xác nhận địa phương, xin miễn giảm một phần xét nghiệm máu.",
                Status = ManualDiscountStatuses.Pending, InvoiceStatus = InvoiceStatuses.Unpaid,
                RequestedByName = "Trần Thị Bình", RequestedAt = now.AddHours(-2)
            },
            new()
            {
                InvoiceId = 98, InvoiceCode = $"HD-{now.AddDays(-1):yyyyMMdd}-011",
                PatientCode = "BN0002", PatientName = "Trần Thị Thu Hà", PatientTierName = "VVIP (-10%)",
                DoctorName = "BS. Lê Quốc Khánh", SpecialtyName = "Tim mạch",
                GrossTotal = 1_240_000m, InsuranceAmount = 480_000m, TierDiscount = 76_000m,
                ProposedManualDiscount = 100_000m,
                Reason = "Khách hàng thân thiết giới thiệu 3 người thân đến khám tim mạch định kỳ.",
                Status = ManualDiscountStatuses.Approved, InvoiceStatus = InvoiceStatuses.Paid,
                RequestedByName = "Trần Thị Bình", RequestedAt = now.AddDays(-1).AddHours(-3),
                ReviewedByName = "Nguyễn Quản Trị", ReviewedAt = now.AddDays(-1).AddHours(-2),
                ReviewNote = "Đồng ý hỗ trợ theo chính sách tri ân khách hàng VVIP."
            },
            new()
            {
                InvoiceId = 96, InvoiceCode = $"HD-{now.AddDays(-2):yyyyMMdd}-007",
                PatientCode = "BN0005", PatientName = "Võ Thanh Tùng", PatientTierName = "Thường",
                DoctorName = "BS. Phạm Thu Trang", SpecialtyName = "Răng - Hàm - Mặt",
                GrossTotal = 750_000m, InsuranceAmount = 0m, TierDiscount = 0m,
                ProposedManualDiscount = 75_000m,
                Reason = "Ưu đãi 10% gói cạo vôi răng và trám răng thực hiện cùng ngày.",
                Status = ManualDiscountStatuses.Approved, InvoiceStatus = InvoiceStatuses.Paid,
                RequestedByName = "Lê Mỹ Hương", RequestedAt = now.AddDays(-2).AddHours(-5),
                ReviewedByName = "Nguyễn Quản Trị", ReviewedAt = now.AddDays(-2).AddHours(-4),
                ReviewNote = "Đã duyệt theo chương trình combo nha khoa."
            },
            new()
            {
                InvoiceId = 95, InvoiceCode = $"HD-{now.AddDays(-2):yyyyMMdd}-003",
                PatientCode = "BN0003", PatientName = "Lê Hoàng Phúc", PatientTierName = "Thường",
                DoctorName = "BS. Lê Thị Mai", SpecialtyName = "Tai Mũi Họng",
                GrossTotal = 420_000m, InsuranceAmount = 160_000m, TierDiscount = 0m,
                ProposedManualDiscount = 180_000m,
                Reason = "Bệnh nhân yêu cầu giảm thêm do quên mang phiếu ưu đãi cũ đã hết hạn.",
                Status = ManualDiscountStatuses.Rejected, InvoiceStatus = InvoiceStatuses.Paid,
                RequestedByName = "Lê Mỹ Hương", RequestedAt = now.AddDays(-2).AddHours(-7),
                ReviewedByName = "Nguyễn Quản Trị", ReviewedAt = now.AddDays(-2).AddHours(-6),
                ReviewNote = "Mức giảm vượt 50% phần tự trả và phiếu ưu đãi đã hết hiệu lực."
            }
        ];
    }

    private static List<IncomeSpecialtyOption> CreateSeedSpecialties() =>
    [
        new(1, "Nội tổng quát"),
        new(2, "Tai Mũi Họng"),
        new(3, "Tim mạch"),
        new(4, "Nhi khoa"),
        new(5, "Mắt"),
        new(6, "Răng - Hàm - Mặt")
    ];

    private static List<DoctorCompProfile> CreateSeedDoctorProfiles() =>
    [
        new(1, "BS01", "BS. Nguyễn Văn An", 1, "Nội tổng quát", 22_000_000m, 18m, 48, 36_400_000m),
        new(2, "BS02", "BS. Lê Thị Mai", 2, "Tai Mũi Họng", 20_000_000m, 15m, 39, 31_800_000m),
        new(3, "BS03", "BS. Lê Quốc Khánh", 3, "Tim mạch", 25_000_000m, 20m, 34, 42_500_000m),
        new(4, "BS04", "BS. Trần Minh Châu", 4, "Nhi khoa", 19_000_000m, 15m, 42, 29_200_000m),
        new(5, "BS05", "BS. Võ Hoàng Nam", 5, "Mắt", 18_500_000m, 15m, 28, 22_600_000m),
        new(6, "BS06", "BS. Phạm Thu Trang", 6, "Răng - Hàm - Mặt", 21_000_000m, 18m, 26, 28_400_000m)
    ];

    private sealed class DiscountRecord
    {
        public int InvoiceId { get; set; }
        public string InvoiceCode { get; set; } = string.Empty;
        public string PatientCode { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public string PatientTierName { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public string SpecialtyName { get; set; } = string.Empty;
        public decimal GrossTotal { get; set; }
        public decimal InsuranceAmount { get; set; }
        public decimal TierDiscount { get; set; }
        public decimal ProposedManualDiscount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = ManualDiscountStatuses.Pending;
        public string InvoiceStatus { get; set; } = InvoiceStatuses.Unpaid;
        public string RequestedByName { get; set; } = string.Empty;
        public DateTime RequestedAt { get; set; }
        public string? ReviewedByName { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string? ReviewNote { get; set; }
    }

    private sealed record DoctorCompProfile(
        int DoctorId,
        string DoctorCode,
        string DoctorName,
        int SpecialtyId,
        string SpecialtyName,
        decimal BaseSalary,
        decimal RevenueShareRate,
        int BaselineInvoiceCount,
        decimal BaselineShareableRevenue);
}
