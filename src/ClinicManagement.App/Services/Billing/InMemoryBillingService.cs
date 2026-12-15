using System.Globalization;
using ClinicManagement.App.Services.Authentication;
using ClinicManagement.App.Services.Authorization;
using ClinicManagement.App.Services.Notifications;
using ClinicManagement.App.ViewModels;

namespace ClinicManagement.App.Services.Billing;

/// <summary>
/// In-memory UI data source for the Billing & Payment screens until PMP's EF Core BillingService is integrated.
/// Implements BR-06, BR-07, BR-08, BR-09, BR-14, and BR-15 accurately for realistic UI testing.
/// </summary>
public sealed class InMemoryBillingService : IBillingService
{
    private readonly IAuthorizationService? _authorizationService;
    private readonly INotificationService? _notificationService;
    private readonly object _sync = new();
    private readonly List<InvoiceRecord> _records;

    public InMemoryBillingService(
        IAuthorizationService? authorizationService,
        INotificationService? notificationService = null)
    {
        _authorizationService = authorizationService;
        _notificationService = notificationService;
        _records = CreateSampleInvoices();
    }

    public bool IsMockDataSource => true;

    public Task<IReadOnlyList<InvoiceDetail>> SearchInvoicesAsync(
        InvoiceQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageInvoices);
        ArgumentNullException.ThrowIfNull(query);

        lock (_sync)
        {
            IEnumerable<InvoiceRecord> filtered = _records;

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                filtered = filtered.Where(r => string.Equals(r.Status, query.Status, StringComparison.Ordinal));
            }

            if (query.Date.HasValue)
            {
                filtered = filtered.Where(r => DateOnly.FromDateTime(r.CreatedAt) == query.Date.Value);
            }

            if (!string.IsNullOrWhiteSpace(query.SearchTerm))
            {
                var keyword = query.SearchTerm.Trim();
                filtered = filtered.Where(r =>
                    r.InvoiceCode.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.PatientCode.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.PatientName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.PatientPhone.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            }

            IReadOnlyList<InvoiceDetail> result = filtered
                .OrderBy(r => r.Status == InvoiceStatuses.Paid ? 1 : 0)
                .ThenByDescending(r => r.CreatedAt)
                .Select(ToDetail)
                .ToList();

            return Task.FromResult(result);
        }
    }

    public Task<InvoiceDetail?> GetByIdAsync(int invoiceId, CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageInvoices);

        lock (_sync)
        {
            var record = _records.FirstOrDefault(r => r.InvoiceId == invoiceId);
            return Task.FromResult(record is null ? null : ToDetail(record));
        }
    }

    public Task<OperationResult> ProcessPaymentAsync(
        ProcessPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageInvoices);
        ArgumentNullException.ThrowIfNull(request);

        if (request.PaymentMethod is not (PaymentMethods.Cash or PaymentMethods.BankTransfer))
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng chọn phương thức thanh toán hợp lệ (Tiền mặt hoặc Chuyển khoản)."));
        }

        lock (_sync)
        {
            var record = _records.FirstOrDefault(r => r.InvoiceId == request.InvoiceId);
            if (record is null)
            {
                return Task.FromResult(OperationResult.Failure("Không tìm thấy hóa đơn cần thanh toán."));
            }

            if (record.Status == InvoiceStatuses.Paid)
            {
                return Task.FromResult(OperationResult.Failure("Hóa đơn đã được thanh toán và không thể sửa đổi (BR-09)."));
            }

            var calculated = ToDetail(record);
            if (request.PaymentMethod == PaymentMethods.Cash)
            {
                if (!request.CashReceived.HasValue || request.CashReceived.Value < calculated.PatientPay)
                {
                    return Task.FromResult(OperationResult.Failure(
                        $"Số tiền khách đưa chưa đủ (cần tối thiểu {calculated.PatientPay:N0} đ)."));
                }
            }

            record.Status = InvoiceStatuses.Paid;
            record.PaymentMethod = request.PaymentMethod;
            record.PaidAt = DateTime.Now;
            record.CashierName = string.IsNullOrWhiteSpace(request.CashierName) ? record.CashierName : request.CashierName;

            return Task.FromResult(OperationResult.Success(
                $"Đã ghi nhận thanh toán hóa đơn {record.InvoiceCode} ({calculated.PatientPay:N0} đ • {request.PaymentMethod})."));
        }
    }

    public Task<OperationResult> ProposeManualDiscountAsync(
        ProposeManualDiscountRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageInvoices);
        ArgumentNullException.ThrowIfNull(request);

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (request.Amount <= 0)
        {
            return Task.FromResult(OperationResult.Failure("Số tiền giảm giá đề xuất phải lớn hơn 0."));
        }

        if (reason.Length == 0 || reason.Length > 200)
        {
            return Task.FromResult(OperationResult.Failure("Vui lòng nhập lý do đề xuất giảm giá (tối đa 200 ký tự, theo BR-08)."));
        }

        lock (_sync)
        {
            var record = _records.FirstOrDefault(r => r.InvoiceId == request.InvoiceId);
            if (record is null)
            {
                return Task.FromResult(OperationResult.Failure("Không tìm thấy hóa đơn."));
            }

            if (record.Status == InvoiceStatuses.Paid)
            {
                return Task.FromResult(OperationResult.Failure("Hóa đơn đã thanh toán không thể chỉnh sửa hoặc đề xuất giảm giá (BR-09)."));
            }

            var current = ToDetail(record);
            var maxDiscount = Math.Max(0m, current.SubtotalAfterInsurance - current.TierDiscount);
            if (request.Amount > maxDiscount)
            {
                return Task.FromResult(OperationResult.Failure(
                    $"Số tiền giảm giá không được vượt quá phần bệnh nhân tự trả ({maxDiscount:N0} đ)."));
            }

            record.ManualDiscount = Math.Round(request.Amount, 0, MidpointRounding.AwayFromZero);
            record.ManualDiscountReason = reason;
            record.ManualDiscountStatus = ManualDiscountStatuses.Pending;

            var viAmount = string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0} đ", record.ManualDiscount);
            _notificationService?.Publish(new PublishNotificationRequest(
                TargetRole: ShellRole.Admin,
                Category: NotificationCategories.Discount,
                Severity: NotificationSeverities.Warning,
                Title: $"Đề xuất giảm giá mới — {record.InvoiceCode}",
                Message: $"{record.CashierName} đề xuất giảm {viAmount} cho BN {record.PatientName}. Lý do: {reason}",
                TargetModuleId: "discounts",
                ActorName: record.CashierName));

            return Task.FromResult(OperationResult.Success(
                $"Đã gửi đề xuất giảm giá {viAmount} lên Admin duyệt (BR-08)."));
        }
    }

    private static InvoiceDetail ToDetail(InvoiceRecord r)
    {
        var visitDate = DateOnly.FromDateTime(r.CreatedAt);
        var isInsuranceValid = !string.IsNullOrWhiteSpace(r.InsuranceCardNumber) &&
                               r.InsuranceExpiryDate.HasValue &&
                               r.InsuranceExpiryDate.Value >= visitDate &&
                               r.InsuranceCoveragePercent > 0;

        var lines = new List<InvoiceLineItem>(r.RawItems.Count);
        decimal consultationFee = 0m;
        decimal serviceTotal = 0m;
        decimal medicineTotal = 0m;
        decimal insuranceTotal = 0m;

        for (var i = 0; i < r.RawItems.Count; i++)
        {
            var raw = r.RawItems[i];
            var lineTotal = raw.UnitPrice * raw.Quantity;

            if (raw.Category == "Khám bệnh")
            {
                consultationFee += lineTotal;
            }
            else if (raw.Category == "Thuốc")
            {
                medicineTotal += lineTotal;
            }
            else
            {
                serviceTotal += lineTotal;
            }

            var effectiveCoverage = isInsuranceValid && raw.IsInsuranceCovered ? r.InsuranceCoveragePercent : 0m;
            var lineIns = Math.Round(lineTotal * effectiveCoverage / 100m, 0, MidpointRounding.AwayFromZero);
            var linePatient = lineTotal - lineIns;
            insuranceTotal += lineIns;

            lines.Add(new InvoiceLineItem(
                i + 1,
                raw.ItemName,
                raw.Category,
                raw.Quantity,
                raw.UnitPrice,
                raw.IsInsuranceCovered,
                effectiveCoverage,
                lineIns,
                linePatient));
        }

        var grossTotal = consultationFee + serviceTotal + medicineTotal;
        var afterInsurance = Math.Max(0m, grossTotal - insuranceTotal);
        var tierDiscount = Math.Round(afterInsurance * r.PatientTierDiscountPercent / 100m, 0, MidpointRounding.AwayFromZero);
        var appliedManualDiscount = r.ManualDiscountStatus == ManualDiscountStatuses.Approved ? r.ManualDiscount : 0m;
        var patientPay = Math.Max(0m, afterInsurance - tierDiscount - appliedManualDiscount);
        var projectedPay = r.ManualDiscountStatus == ManualDiscountStatuses.Pending
            ? Math.Max(0m, afterInsurance - tierDiscount - r.ManualDiscount)
            : patientPay;

        return new InvoiceDetail(
            r.InvoiceId,
            r.InvoiceCode,
            r.VisitId,
            r.PatientId,
            r.PatientCode,
            r.PatientName,
            r.PatientAge,
            r.PatientGender,
            r.PatientPhone,
            r.PatientTierName,
            r.PatientTierDiscountPercent,
            r.InsuranceCardNumber,
            r.InsuranceLevelName,
            r.InsuranceCoveragePercent,
            r.InsuranceExpiryDate,
            isInsuranceValid,
            r.DoctorName,
            r.SpecialtyName,
            consultationFee,
            serviceTotal,
            medicineTotal,
            grossTotal,
            insuranceTotal,
            afterInsurance,
            tierDiscount,
            r.ManualDiscount,
            r.ManualDiscountReason,
            r.ManualDiscountStatus,
            patientPay,
            projectedPay,
            r.Status,
            r.PaymentMethod,
            r.PaidAt,
            r.CreatedAt,
            r.CashierName,
            lines);
    }

    private static List<InvoiceRecord> CreateSampleInvoices()
    {
        var today = DateTime.Today;
        var validExpiry = DateOnly.FromDateTime(today.AddMonths(8));
        var expiredDate = DateOnly.FromDateTime(today.AddMonths(-1));
        var dateStamp = today.ToString("yyyyMMdd");

        return
        [
            // Invoice 1: Unpaid with valid 80% BHYT + VIP 5% + Pending 50k Manual Discount (mirrors Figma showcase!)
            new InvoiceRecord
            {
                InvoiceId = 1,
                InvoiceCode = $"HD-{dateStamp}-001",
                VisitId = 101,
                PatientId = 1,
                PatientCode = "BN0001",
                PatientName = "Nguyễn Minh Quân",
                PatientAge = 34,
                PatientGender = "Nam",
                PatientPhone = "0912345678",
                PatientTierName = "VIP",
                PatientTierDiscountPercent = 5m,
                InsuranceCardNumber = "DN4791234567890",
                InsuranceLevelName = "Hạng B",
                InsuranceCoveragePercent = 80m,
                InsuranceExpiryDate = validExpiry,
                DoctorName = "BS. Nguyễn Văn An",
                SpecialtyName = "Nội tổng quát",
                ManualDiscount = 50_000m,
                ManualDiscountReason = "Hỗ trợ bệnh nhân tái khám định kỳ",
                ManualDiscountStatus = ManualDiscountStatuses.Pending,
                Status = InvoiceStatuses.Unpaid,
                PaymentMethod = PaymentMethods.Cash,
                CreatedAt = today.AddHours(9).AddMinutes(15),
                CashierName = "Lễ tân Trần Thị Bình",
                RawItems =
                [
                    new RawItem("Phí khám Nội tổng quát", "Khám bệnh", 1, 200_000m, true),
                    new RawItem("Xét nghiệm máu tổng quát", "Dịch vụ", 1, 150_000m, true),
                    new RawItem("Điện tâm đồ", "Dịch vụ", 1, 100_000m, true),
                    new RawItem("Paracetamol 500mg (Viên)", "Thuốc", 20, 2_000m, true),
                    new RawItem("Omeprazole 20mg (Viên)", "Thuốc", 14, 8_000m, false),
                    new RawItem("Vitamin C 500mg (Viên)", "Thuốc", 30, 1_000m, false)
                ]
            },

            // Invoice 2: Unpaid with Expired BHYT (demonstrates BR-07: 0% insurance applied) + Approved manual discount
            new InvoiceRecord
            {
                InvoiceId = 2,
                InvoiceCode = $"HD-{dateStamp}-002",
                VisitId = 102,
                PatientId = 4,
                PatientCode = "BN0004",
                PatientName = "Phạm Ngọc Mai",
                PatientAge = 31,
                PatientGender = "Nữ",
                PatientPhone = "0934556677",
                PatientTierName = "VIP",
                PatientTierDiscountPercent = 5m,
                InsuranceCardNumber = "HS4790011223344",
                InsuranceLevelName = "Hạng B",
                InsuranceCoveragePercent = 80m,
                InsuranceExpiryDate = expiredDate,
                DoctorName = "BS. Võ Hoàng Nam",
                SpecialtyName = "Mắt",
                ManualDiscount = 30_000m,
                ManualDiscountReason = "Khách hàng thân thiết có xác nhận của Quản lý",
                ManualDiscountStatus = ManualDiscountStatuses.Approved,
                Status = InvoiceStatuses.Unpaid,
                PaymentMethod = PaymentMethods.BankTransfer,
                CreatedAt = today.AddHours(10).AddMinutes(40),
                CashierName = "Lễ tân Trần Thị Bình",
                RawItems =
                [
                    new RawItem("Phí khám chuyên khoa Mắt", "Khám bệnh", 1, 250_000m, true),
                    new RawItem("Loratadine 10mg (Viên)", "Thuốc", 10, 3_000m, true),
                    new RawItem("Vitamin C 500mg (Viên)", "Thuốc", 20, 1_000m, false)
                ]
            },

            // Invoice 3: Unpaid with No BHYT & Thường tier (clean direct cash/transfer test)
            new InvoiceRecord
            {
                InvoiceId = 3,
                InvoiceCode = $"HD-{dateStamp}-003",
                VisitId = 103,
                PatientId = 3,
                PatientCode = "BN0003",
                PatientName = "Lê Hoàng Phúc",
                PatientAge = 25,
                PatientGender = "Nam",
                PatientPhone = "0903112233",
                PatientTierName = "Thường",
                PatientTierDiscountPercent = 0m,
                InsuranceCardNumber = null,
                InsuranceLevelName = null,
                InsuranceCoveragePercent = 0m,
                InsuranceExpiryDate = null,
                DoctorName = "BS. Phạm Thu Trang",
                SpecialtyName = "Răng-Hàm-Mặt",
                ManualDiscount = 0m,
                ManualDiscountStatus = ManualDiscountStatuses.None,
                Status = InvoiceStatuses.Unpaid,
                PaymentMethod = PaymentMethods.Cash,
                CreatedAt = today.AddHours(11).AddMinutes(10),
                CashierName = "Lễ tân Trần Thị Bình",
                RawItems =
                [
                    new RawItem("Phí khám Răng-Hàm-Mặt", "Khám bệnh", 1, 250_000m, false),
                    new RawItem("Chụp X-quang ngực", "Dịch vụ", 1, 180_000m, false),
                    new RawItem("Amoxicillin 500mg (Viên)", "Thuốc", 15, 5_000m, false)
                ]
            },

            // Invoice 4: Already Paid (demonstrates BR-09 locked invoice + reprint)
            new InvoiceRecord
            {
                InvoiceId = 4,
                InvoiceCode = $"HD-{dateStamp}-004",
                VisitId = 104,
                PatientId = 2,
                PatientCode = "BN0002",
                PatientName = "Trần Thị Thu Hà",
                PatientAge = 39,
                PatientGender = "Nữ",
                PatientPhone = "0987654321",
                PatientTierName = "VVIP",
                PatientTierDiscountPercent = 10m,
                InsuranceCardNumber = "GD4799876543210",
                InsuranceLevelName = "Hạng A",
                InsuranceCoveragePercent = 100m,
                InsuranceExpiryDate = validExpiry,
                DoctorName = "BS. Lê Quốc Khánh",
                SpecialtyName = "Tim mạch",
                ManualDiscount = 0m,
                ManualDiscountStatus = ManualDiscountStatuses.None,
                Status = InvoiceStatuses.Paid,
                PaymentMethod = PaymentMethods.BankTransfer,
                PaidAt = today.AddHours(8).AddMinutes(55),
                CreatedAt = today.AddHours(8).AddMinutes(40),
                CashierName = "Lễ tân Trần Thị Bình",
                RawItems =
                [
                    new RawItem("Phí khám Tim mạch", "Khám bệnh", 1, 350_000m, true),
                    new RawItem("Siêu âm ổ bụng", "Dịch vụ", 1, 200_000m, true),
                    new RawItem("Omeprazole 20mg (Viên)", "Thuốc", 20, 8_000m, false)
                ]
            },

            // Invoice 5: Already Paid yesterday (tests date filter in INV-07)
            new InvoiceRecord
            {
                InvoiceId = 5,
                InvoiceCode = $"HD-{today.AddDays(-1):yyyyMMdd}-001",
                VisitId = 105,
                PatientId = 7,
                PatientCode = "BN0007",
                PatientName = "Bùi Quốc Bảo",
                PatientAge = 43,
                PatientGender = "Nam",
                PatientPhone = "0918776655",
                PatientTierName = "VIP",
                PatientTierDiscountPercent = 5m,
                InsuranceCardNumber = "DN4793344556677",
                InsuranceLevelName = "Hạng B",
                InsuranceCoveragePercent = 80m,
                InsuranceExpiryDate = validExpiry,
                DoctorName = "BS. Nguyễn Văn An",
                SpecialtyName = "Nội tổng quát",
                ManualDiscount = 0m,
                ManualDiscountStatus = ManualDiscountStatuses.None,
                Status = InvoiceStatuses.Paid,
                PaymentMethod = PaymentMethods.Cash,
                PaidAt = today.AddDays(-1).AddHours(15).AddMinutes(20),
                CreatedAt = today.AddDays(-1).AddHours(15).AddMinutes(5),
                CashierName = "Lễ tân Trần Thị Bình",
                RawItems =
                [
                    new RawItem("Phí khám Nội tổng quát", "Khám bệnh", 1, 200_000m, true),
                    new RawItem("Khám tai mũi họng", "Dịch vụ", 1, 120_000m, false),
                    new RawItem("Paracetamol 500mg (Viên)", "Thuốc", 10, 2_000m, true)
                ]
            }
        ];
    }

    private sealed record RawItem(
        string ItemName,
        string Category,
        int Quantity,
        decimal UnitPrice,
        bool IsInsuranceCovered);

    private sealed class InvoiceRecord
    {
        public int InvoiceId { get; init; }
        public string InvoiceCode { get; init; } = string.Empty;
        public int VisitId { get; init; }
        public int PatientId { get; init; }
        public string PatientCode { get; init; } = string.Empty;
        public string PatientName { get; init; } = string.Empty;
        public int PatientAge { get; init; }
        public string PatientGender { get; init; } = string.Empty;
        public string PatientPhone { get; init; } = string.Empty;
        public string PatientTierName { get; init; } = "Thường";
        public decimal PatientTierDiscountPercent { get; init; }
        public string? InsuranceCardNumber { get; init; }
        public string? InsuranceLevelName { get; init; }
        public decimal InsuranceCoveragePercent { get; init; }
        public DateOnly? InsuranceExpiryDate { get; init; }
        public string DoctorName { get; init; } = string.Empty;
        public string SpecialtyName { get; init; } = string.Empty;
        public decimal ManualDiscount { get; set; }
        public string? ManualDiscountReason { get; set; }
        public string ManualDiscountStatus { get; set; } = ManualDiscountStatuses.None;
        public string Status { get; set; } = InvoiceStatuses.Unpaid;
        public string PaymentMethod { get; set; } = PaymentMethods.Cash;
        public DateTime? PaidAt { get; set; }
        public DateTime CreatedAt { get; init; }
        public string CashierName { get; set; } = string.Empty;
        public List<RawItem> RawItems { get; init; } = [];
    }
}
