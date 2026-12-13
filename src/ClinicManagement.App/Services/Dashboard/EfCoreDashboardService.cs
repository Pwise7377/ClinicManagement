using System.Data.Common;
using System.Globalization;
using ClinicManagement.App.Data;
using ClinicManagement.App.Services.Authorization;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.Services.Dashboard;

/// <summary>
/// Read-only EF Core SQL Server implementation of <see cref="IDashboardService"/> (DSH-01..DSH-06).
/// Enforces <see cref="ClinicPermission.ViewDashboard"/> (Admin-only), BR-06 revenue structure,
/// BR-16 approved work-shift status, and supports both Vietnamese and English status conventions.
/// </summary>
public sealed class EfCoreDashboardService : IDashboardService
{
    private const int UpcomingHorizonDays = 3;
    private static readonly CultureInfo ViCulture = new("vi-VN");

    private static readonly HashSet<string> TitlePrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "BS", "THS", "TS", "PGS", "GS", "CKI", "CKII", "BSCKI", "BSCKII", "DR"
    };

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IAuthorizationService _authorizationService;
    private readonly Func<DateTime> _clock;

    public EfCoreDashboardService(
        Func<ClinicDbContext> dbContextFactory,
        IAuthorizationService authorizationService,
        Func<DateTime>? clock = null)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _authorizationService = authorizationService ?? throw new ArgumentNullException(nameof(authorizationService));
        _clock = clock ?? (() => DateTime.Now);
    }

    public bool IsMockDataSource => false;

    /// <summary>
    /// Checks whether SQL Server contains clinical or billing transactions so SmartDashboardService
    /// can switch cleanly from InMemory demo data to live database analytics once data exists.
    /// </summary>
    public async Task<bool> HasAnalyticsDatabaseDataAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = _dbContextFactory();
            return await db.Visits.AsNoTracking().AnyAsync(cancellationToken)
                || await db.Invoices.AsNoTracking().AnyAsync(cancellationToken)
                || await db.Appointments.AsNoTracking().AnyAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            return false;
        }
    }

    public async Task<DashboardSnapshot> GetDashboardSnapshotAsync(
        DashboardPeriodKind period,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewDashboard);

        var now = _clock();
        var today = DateOnly.FromDateTime(now);
        var (startDate, _) = GetPeriodWindow(period, today);

        var periodStart = startDate.ToDateTime(TimeOnly.MinValue);
        var yesterdayStart = today.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        var queryStart = periodStart <= yesterdayStart ? periodStart : yesterdayStart;
        var tomorrowStart = today.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var upcomingEndExclusive = today.AddDays(1 + UpcomingHorizonDays).ToDateTime(TimeOnly.MinValue);
        var followUpEnd = today.AddDays(UpcomingHorizonDays);

        await using var db = _dbContextFactory();

        var appointments = await db.Appointments
            .AsNoTracking()
            .Where(a => a.StartTime >= queryStart && a.StartTime < upcomingEndExclusive)
            .Select(a => new AppointmentRow(
                a.AppointmentId,
                a.DoctorId,
                a.Doctor.SpecialtyId,
                a.Doctor.Specialty.Name,
                a.StartTime,
                a.Status,
                a.Visit != null))
            .ToListAsync(cancellationToken);

        var upcomingFollowUpCount = await db.Visits
            .AsNoTracking()
            .Where(v => v.FollowUpDate != null &&
                        v.FollowUpDate >= today &&
                        v.FollowUpDate <= followUpEnd)
            .CountAsync(cancellationToken);

        var invoices = await db.Invoices
            .AsNoTracking()
            .Where(i => (i.PaidAt ?? i.CreatedAt) >= queryStart &&
                        (i.PaidAt ?? i.CreatedAt) < tomorrowStart)
            .Select(i => new InvoiceRow(
                i.InvoiceId,
                i.ConsultationFee,
                i.ServiceTotal,
                i.MedicineTotal,
                i.PatientPay,
                i.Status,
                i.PaidAt ?? i.CreatedAt,
                i.Visit.Appointment.DoctorId,
                i.Visit.Appointment.Doctor.SpecialtyId,
                i.Visit.Appointment.Doctor.Specialty.Name))
            .ToListAsync(cancellationToken);

        var doctors = await db.Doctors
            .AsNoTracking()
            .Select(d => new DoctorRow(
                d.DoctorId,
                d.Account.FullName,
                d.Account.IsActive,
                d.SpecialtyId,
                d.Specialty.Name))
            .ToListAsync(cancellationToken);

        var specialties = await db.Specialties
            .AsNoTracking()
            .Select(s => new SpecialtyRow(s.SpecialtyId, s.Name))
            .ToListAsync(cancellationToken);

        var todayShifts = await db.WorkShifts
            .AsNoTracking()
            .Where(w => w.WorkDate == today)
            .Select(w => new WorkShiftRow(
                w.DoctorId,
                w.StartTime,
                w.EndTime,
                w.Status,
                w.ApprovedBy))
            .ToListAsync(cancellationToken);

        var prescriptionDetails = await db.PrescriptionDetails
            .AsNoTracking()
            .Where(d => d.Prescription.CreatedAt >= periodStart &&
                        d.Prescription.CreatedAt < tomorrowStart)
            .Select(d => new PrescriptionDetailRow(
                d.MedicineId,
                d.Medicine.Name,
                d.Medicine.ActiveIngredient,
                d.Medicine.Unit,
                d.Medicine.StockQuantity,
                d.PrescriptionId,
                d.Quantity,
                d.UnitPrice))
            .ToListAsync(cancellationToken);

        return BuildSnapshotFromRows(
            now,
            period,
            appointments,
            upcomingFollowUpCount,
            invoices,
            doctors,
            specialties,
            todayShifts,
            prescriptionDetails);
    }

    internal static DashboardSnapshot BuildSnapshotFromRows(
        DateTime now,
        DashboardPeriodKind period,
        IReadOnlyList<AppointmentRow> appointments,
        int upcomingFollowUpCount,
        IReadOnlyList<InvoiceRow> invoices,
        IReadOnlyList<DoctorRow> doctors,
        IReadOnlyList<SpecialtyRow> specialties,
        IReadOnlyList<WorkShiftRow> todayShifts,
        IReadOnlyList<PrescriptionDetailRow> prescriptionDetails)
    {
        var today = DateOnly.FromDateTime(now);
        var (startDate, periodLabel) = GetPeriodWindow(period, today);
        var periodStart = startDate.ToDateTime(TimeOnly.MinValue);
        var yesterdayStart = today.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        var todayStart = today.ToDateTime(TimeOnly.MinValue);
        var tomorrowStart = today.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var upcomingEndExclusive = today.AddDays(1 + UpcomingHorizonDays).ToDateTime(TimeOnly.MinValue);

        var periodAppointments = appointments
            .Where(a => a.StartTime >= periodStart && a.StartTime < tomorrowStart)
            .ToList();

        var paidInvoicesInQuery = invoices
            .Where(i => IsPaidInvoice(i.Status))
            .Select(NormalizeInvoiceAmounts)
            .ToList();

        var periodPaidInvoices = paidInvoicesInQuery
            .Where(i => i.EffectiveDate >= periodStart && i.EffectiveDate < tomorrowStart)
            .ToList();

        // DSH-01: Today / yesterday visits & appointments
        var todayActiveAppointments = periodAppointments
            .Where(a => a.StartTime >= todayStart &&
                        a.StartTime < tomorrowStart &&
                        IsCountedVisitAppointment(a.Status))
            .ToList();

        var todayCompleted = todayActiveAppointments.Count(a => IsCompletedAppointment(a.Status) || a.HasVisit);
        var todayInProgress = todayActiveAppointments.Count - todayCompleted;
        var todayVisitsTotal = todayActiveAppointments.Count;

        var yesterdayVisitsTotal = appointments.Count(a =>
            a.StartTime >= yesterdayStart &&
            a.StartTime < todayStart &&
            IsCountedVisitAppointment(a.Status));

        var upcomingAppointmentsCount = appointments.Count(a =>
            a.StartTime >= now &&
            a.StartTime < upcomingEndExclusive &&
            IsCountedVisitAppointment(a.Status) &&
            !IsCompletedAppointment(a.Status) &&
            !a.HasVisit);

        // DSH-01: Today / yesterday revenue
        var todayPaidInvoices = paidInvoicesInQuery
            .Where(i => i.EffectiveDate >= todayStart && i.EffectiveDate < tomorrowStart)
            .ToList();

        var todayConsultationFee = todayPaidInvoices.Sum(i => i.ConsultationFee);
        var todayServiceRevenue = todayPaidInvoices.Sum(i => i.ServiceTotal);
        var todayMedicineRevenue = todayPaidInvoices.Sum(i => i.MedicineTotal);
        var todayRevenue = todayConsultationFee + todayServiceRevenue + todayMedicineRevenue;

        var yesterdayRevenue = paidInvoicesInQuery
            .Where(i => i.EffectiveDate >= yesterdayStart && i.EffectiveDate < todayStart)
            .Sum(i => i.GrossTotal);

        // DSH-02 / DSH-03: Trend buckets
        var trend = BuildTrendPoints(period, today, periodAppointments, periodPaidInvoices);
        var periodTotalRevenue = trend.Sum(t => t.Revenue);
        var periodTotalVisits = trend.Sum(t => t.VisitCount);

        var kpis = new DashboardOverviewKpis(
            TodayVisitsTotal: todayVisitsTotal,
            TodayVisitsCompleted: todayCompleted,
            TodayVisitsInProgress: todayInProgress,
            YesterdayVisitsTotal: yesterdayVisitsTotal,
            TodayRevenue: todayRevenue,
            TodayConsultationFee: todayConsultationFee,
            TodayServiceRevenue: todayServiceRevenue,
            TodayMedicineRevenue: todayMedicineRevenue,
            YesterdayRevenue: yesterdayRevenue,
            UpcomingAppointmentsCount: upcomingAppointmentsCount,
            UpcomingFollowUpCount: upcomingFollowUpCount,
            UpcomingHorizonDays: UpcomingHorizonDays,
            PeriodTotalRevenue: periodTotalRevenue,
            PeriodTotalVisits: periodTotalVisits);

        // DSH-02: Revenue breakdown over selected period
        var revenueStructure = new RevenueBreakdown(
            ConsultationFee: periodPaidInvoices.Sum(i => i.ConsultationFee),
            ServiceTotal: periodPaidInvoices.Sum(i => i.ServiceTotal),
            MedicineTotal: periodPaidInvoices.Sum(i => i.MedicineTotal));

        // DSH-04: Doctor performance + approved shift status
        var doctorStats = BuildDoctorStats(
            TimeOnly.FromDateTime(now),
            doctors,
            todayShifts,
            periodAppointments,
            periodPaidInvoices);

        // DSH-05: Specialty distribution
        var specialtyStats = BuildSpecialtyStats(
            specialties,
            periodAppointments,
            periodPaidInvoices);

        // DSH-06: Top 5 prescribed medicines
        var topMedicines = BuildTopMedicines(prescriptionDetails);

        return new DashboardSnapshot(
            now,
            period,
            periodLabel,
            kpis,
            trend,
            revenueStructure,
            specialtyStats,
            doctorStats,
            topMedicines);
    }

    private static (DateOnly StartDate, string DisplayLabel) GetPeriodWindow(DashboardPeriodKind period, DateOnly today)
    {
        switch (period)
        {
            case DashboardPeriodKind.Last14Days:
            {
                var fromDate = today.AddDays(-13);
                return (fromDate, $"14 ngày gần đây ({fromDate:dd/MM} – {today:dd/MM/yyyy})");
            }
            case DashboardPeriodKind.Last6Months:
            {
                var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-5);
                return (firstMonth, $"6 tháng gần nhất (Th{firstMonth:MM/yyyy} – Th{today:MM/yyyy})");
            }
            default:
            {
                var fromDate = today.AddDays(-6);
                return (fromDate, $"7 ngày gần đây ({fromDate:dd/MM} – {today:dd/MM/yyyy})");
            }
        }
    }

    private static List<DashboardTrendPoint> BuildTrendPoints(
        DashboardPeriodKind period,
        DateOnly today,
        IReadOnlyList<AppointmentRow> periodAppointments,
        IReadOnlyList<NormalizedInvoice> periodPaidInvoices)
    {
        if (period == DashboardPeriodKind.Last6Months)
        {
            var monthlyVisits = periodAppointments
                .Where(a => IsCountedVisitAppointment(a.Status))
                .GroupBy(a => (a.StartTime.Year, a.StartTime.Month))
                .ToDictionary(g => g.Key, g => g.Count());

            var monthlyRevenue = periodPaidInvoices
                .GroupBy(i => (i.EffectiveDate.Year, i.EffectiveDate.Month))
                .ToDictionary(g => g.Key, g => g.Sum(x => x.GrossTotal));

            const int monthCount = 6;
            var points = new List<DashboardTrendPoint>(monthCount);
            for (var i = 0; i < monthCount; i++)
            {
                var offset = i - (monthCount - 1);
                var monthDate = new DateOnly(today.Year, today.Month, 1).AddMonths(offset);
                var key = (monthDate.Year, monthDate.Month);

                points.Add(new DashboardTrendPoint(
                    $"Th{monthDate.Month:D2}",
                    $"Tháng {monthDate:MM/yyyy}",
                    monthlyRevenue.GetValueOrDefault(key),
                    monthlyVisits.GetValueOrDefault(key),
                    IsCurrentPeriod: offset == 0));
            }

            return points;
        }

        var dayCount = period == DashboardPeriodKind.Last14Days ? 14 : 7;
        var dailyVisits = periodAppointments
            .Where(a => IsCountedVisitAppointment(a.Status))
            .GroupBy(a => DateOnly.FromDateTime(a.StartTime))
            .ToDictionary(g => g.Key, g => g.Count());

        var dailyRevenue = periodPaidInvoices
            .GroupBy(i => DateOnly.FromDateTime(i.EffectiveDate))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.GrossTotal));

        var result = new List<DashboardTrendPoint>(dayCount);
        for (var i = 0; i < dayCount; i++)
        {
            var offset = i - (dayCount - 1);
            var d = today.AddDays(offset);
            var dayName = d.ToString("ddd", ViCulture);

            result.Add(new DashboardTrendPoint(
                d.ToString("dd/MM"),
                $"{dayName}, {d:dd/MM/yyyy}",
                dailyRevenue.GetValueOrDefault(d),
                dailyVisits.GetValueOrDefault(d),
                IsCurrentPeriod: offset == 0));
        }

        return result;
    }

    private static List<DoctorStatItem> BuildDoctorStats(
        TimeOnly currentTime,
        IReadOnlyList<DoctorRow> doctors,
        IReadOnlyList<WorkShiftRow> todayShifts,
        IReadOnlyList<AppointmentRow> periodAppointments,
        IReadOnlyList<NormalizedInvoice> periodPaidInvoices)
    {
        var nonCancelledByDoctor = periodAppointments
            .Where(a => !IsCancelledAppointment(a.Status))
            .GroupBy(a => a.DoctorId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var revenueByDoctor = periodPaidInvoices
            .GroupBy(i => i.DoctorId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.GrossTotal));

        var shiftsByDoctor = todayShifts
            .Where(s => IsApprovedWorkShift(s.Status, s.ApprovedBy))
            .GroupBy(s => s.DoctorId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = new List<DoctorStatItem>();
        foreach (var doctor in doctors)
        {
            var doctorAppointments = nonCancelledByDoctor.GetValueOrDefault(doctor.DoctorId);
            var visitCount = doctorAppointments?.Count(a => IsCountedVisitAppointment(a.Status)) ?? 0;
            var totalScheduled = doctorAppointments?.Count ?? 0;
            var completedCount = doctorAppointments?.Count(a =>
                IsCountedVisitAppointment(a.Status) &&
                (IsCompletedAppointment(a.Status) || a.HasVisit)) ?? 0;
            var revenue = revenueByDoctor.GetValueOrDefault(doctor.DoctorId);

            if (!doctor.IsActive && totalScheduled == 0 && revenue <= 0m)
            {
                continue;
            }

            var shiftStatus = ResolveShiftStatus(shiftsByDoctor.GetValueOrDefault(doctor.DoctorId), currentTime);

            rows.Add(new DoctorStatItem(
                doctor.DoctorId,
                doctor.FullName,
                ExtractInitials(doctor.FullName),
                doctor.SpecialtyId,
                doctor.SpecialtyName,
                visitCount,
                completedCount,
                totalScheduled,
                revenue,
                shiftStatus));
        }

        return rows
            .OrderByDescending(d => d.Revenue)
            .ThenByDescending(d => d.VisitCount)
            .ThenBy(d => d.DoctorName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static List<SpecialtyStatItem> BuildSpecialtyStats(
        IReadOnlyList<SpecialtyRow> specialties,
        IReadOnlyList<AppointmentRow> periodAppointments,
        IReadOnlyList<NormalizedInvoice> periodPaidInvoices)
    {
        var visitsBySpecialty = periodAppointments
            .Where(a => IsCountedVisitAppointment(a.Status))
            .GroupBy(a => a.SpecialtyId)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Name: g.First().SpecialtyName));

        var revenueBySpecialty = periodPaidInvoices
            .GroupBy(i => i.SpecialtyId)
            .ToDictionary(g => g.Key, g => (Revenue: g.Sum(x => x.GrossTotal), Name: g.First().SpecialtyName));

        var specialtyNames = new Dictionary<int, string>();
        foreach (var spec in specialties)
        {
            specialtyNames[spec.SpecialtyId] = spec.Name;
        }
        foreach (var kv in visitsBySpecialty)
        {
            specialtyNames.TryAdd(kv.Key, kv.Value.Name);
        }
        foreach (var kv in revenueBySpecialty)
        {
            specialtyNames.TryAdd(kv.Key, kv.Value.Name);
        }

        var totalVisits = visitsBySpecialty.Values.Sum(v => v.Count);
        var activeRows = specialtyNames
            .Select(kv =>
            {
                var visits = visitsBySpecialty.TryGetValue(kv.Key, out var v) ? v.Count : 0;
                var revenue = revenueBySpecialty.TryGetValue(kv.Key, out var r) ? r.Revenue : 0m;
                var share = totalVisits > 0
                    ? Math.Round((double)visits / totalVisits * 100.0, 1)
                    : 0.0;
                return new SpecialtyStatItem(kv.Key, kv.Value, visits, revenue, share);
            })
            .ToList();

        var withActivity = activeRows
            .Where(s => s.VisitCount > 0 || s.Revenue > 0m)
            .OrderByDescending(s => s.VisitCount)
            .ThenByDescending(s => s.Revenue)
            .ThenBy(s => s.SpecialtyName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (withActivity.Count > 0)
        {
            return withActivity;
        }

        return activeRows
            .OrderBy(s => s.SpecialtyName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static List<TopMedicineStatItem> BuildTopMedicines(
        IReadOnlyList<PrescriptionDetailRow> prescriptionDetails)
    {
        var grouped = prescriptionDetails
            .GroupBy(d => d.MedicineId)
            .Select(g =>
            {
                var first = g.First();
                return new
                {
                    MedicineId = g.Key,
                    first.MedicineName,
                    first.ActiveIngredient,
                    first.Unit,
                    first.CurrentStock,
                    TotalQuantity = g.Sum(x => x.Quantity),
                    PrescriptionCount = g.Select(x => x.PrescriptionId).Distinct().Count(),
                    TotalRevenue = g.Sum(x => x.Quantity * x.UnitPrice)
                };
            })
            .OrderByDescending(x => x.TotalQuantity)
            .ThenByDescending(x => x.TotalRevenue)
            .ThenBy(x => x.MedicineName, StringComparer.CurrentCultureIgnoreCase)
            .Take(5)
            .ToList();

        return grouped
            .Select((x, index) => new TopMedicineStatItem(
                Rank: index + 1,
                MedicineId: x.MedicineId,
                MedicineName: x.MedicineName,
                ActiveIngredient: x.ActiveIngredient,
                Unit: x.Unit,
                TotalQuantityPrescribed: x.TotalQuantity,
                PrescriptionCount: x.PrescriptionCount,
                TotalRevenue: x.TotalRevenue,
                CurrentStock: x.CurrentStock))
            .ToList();
    }

    private static NormalizedInvoice NormalizeInvoiceAmounts(InvoiceRow row)
    {
        var consultationFee = Math.Max(0m, row.ConsultationFee);
        var serviceTotal = Math.Max(0m, row.ServiceTotal);
        var medicineTotal = Math.Max(0m, row.MedicineTotal);
        var gross = consultationFee + serviceTotal + medicineTotal;

        if (gross <= 0m && row.PatientPay > 0m)
        {
            consultationFee = row.PatientPay;
            gross = row.PatientPay;
        }

        return new NormalizedInvoice(
            row.DoctorId,
            row.SpecialtyId,
            row.SpecialtyName,
            row.EffectiveDate,
            consultationFee,
            serviceTotal,
            medicineTotal,
            gross);
    }

    private static bool IsPaidInvoice(string? status)
    {
        var normalized = status?.Trim() ?? string.Empty;
        return string.Equals(normalized, "Paid", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "Đã thanh toán", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsCancelledAppointment(string? status)
    {
        var normalized = status?.Trim() ?? string.Empty;
        return string.Equals(normalized, "Đã hủy", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "Cancelled", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "Canceled", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNoShowAppointment(string? status)
    {
        var normalized = status?.Trim() ?? string.Empty;
        return string.Equals(normalized, "Vắng mặt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "NoShow", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "No-Show", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "Absent", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsCountedVisitAppointment(string? status) =>
        !IsCancelledAppointment(status) && !IsNoShowAppointment(status);

    private static bool IsCompletedAppointment(string? status)
    {
        var normalized = status?.Trim() ?? string.Empty;
        return string.Equals(normalized, "Đã khám", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "Completed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "Done", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsApprovedWorkShift(string? status, int? approvedBy)
    {
        var normalized = status?.Trim() ?? string.Empty;
        if (string.Equals(normalized, "Từ chối", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Rejected", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Đã hủy", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Cancelled", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Canceled", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Chờ duyệt", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Pending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Đề xuất", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Proposed", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.Equals(normalized, "Đã duyệt", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Approved", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Active", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Confirmed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Đang trực", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Completed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Hoàn thành", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Hoàn thành ca", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return approvedBy.HasValue;
    }

    private static string ResolveShiftStatus(IReadOnlyList<WorkShiftRow>? approvedShifts, TimeOnly currentTime)
    {
        if (approvedShifts is null || approvedShifts.Count == 0)
        {
            return "Không có ca";
        }

        if (approvedShifts.Any(s => s.StartTime <= currentTime && currentTime <= s.EndTime))
        {
            return "Đang trực";
        }

        if (approvedShifts.Any(s => s.EndTime < currentTime))
        {
            return "Hoàn thành ca";
        }

        return "Chưa vào ca";
    }

    private static string ExtractInitials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "BS";
        }

        var parts = fullName
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SkipWhile(IsTitleToken)
            .ToArray();

        if (parts.Length == 0)
        {
            parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        if (parts.Length >= 2)
        {
            return string.Concat(
                char.ToUpper(parts[0][0], ViCulture),
                char.ToUpper(parts[^1][0], ViCulture));
        }

        if (parts.Length == 1)
        {
            var word = parts[0];
            return word.Length >= 2
                ? word[..2].ToUpper(ViCulture)
                : word.ToUpper(ViCulture);
        }

        return "BS";
    }

    private static bool IsTitleToken(string token)
    {
        var cleaned = token.TrimEnd('.');
        if (TitlePrefixes.Contains(cleaned))
        {
            return true;
        }

        // Compound dotted titles such as "PGS.TS." or "ThS.BS."
        var subTokens = token.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return subTokens.Length > 1 && subTokens.All(TitlePrefixes.Contains);
    }

    private sealed record NormalizedInvoice(
        int DoctorId,
        int SpecialtyId,
        string SpecialtyName,
        DateTime EffectiveDate,
        decimal ConsultationFee,
        decimal ServiceTotal,
        decimal MedicineTotal,
        decimal GrossTotal);

    internal sealed record AppointmentRow(
        int AppointmentId,
        int DoctorId,
        int SpecialtyId,
        string SpecialtyName,
        DateTime StartTime,
        string Status,
        bool HasVisit);

    internal sealed record InvoiceRow(
        int InvoiceId,
        decimal ConsultationFee,
        decimal ServiceTotal,
        decimal MedicineTotal,
        decimal PatientPay,
        string Status,
        DateTime EffectiveDate,
        int DoctorId,
        int SpecialtyId,
        string SpecialtyName);

    internal sealed record DoctorRow(
        int DoctorId,
        string FullName,
        bool IsActive,
        int SpecialtyId,
        string SpecialtyName);

    internal sealed record SpecialtyRow(int SpecialtyId, string Name);

    internal sealed record WorkShiftRow(
        int DoctorId,
        TimeOnly StartTime,
        TimeOnly EndTime,
        string Status,
        int? ApprovedBy);

    internal sealed record PrescriptionDetailRow(
        int MedicineId,
        string MedicineName,
        string ActiveIngredient,
        string Unit,
        int CurrentStock,
        int PrescriptionId,
        int Quantity,
        decimal UnitPrice);
}
