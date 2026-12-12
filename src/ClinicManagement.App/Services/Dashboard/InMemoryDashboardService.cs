using System.Globalization;
using ClinicManagement.App.Services.Authorization;

namespace ClinicManagement.App.Services.Dashboard;

/// <summary>
/// In-memory dashboard analytics service used on feature/ui-dashboard (and Debug previews).
/// Enforces ClinicPermission.ViewDashboard and produces internally consistent metrics
/// aligned with PMP's seeded specialties and medicines.
/// </summary>
public sealed class InMemoryDashboardService : IDashboardService
{
    private static readonly CultureInfo ViCulture = new("vi-VN");
    private readonly IAuthorizationService? _authorizationService;

    public InMemoryDashboardService(IAuthorizationService? authorizationService = null)
    {
        _authorizationService = authorizationService;
    }

    public bool IsMockDataSource => true;

    public Task<DashboardSnapshot> GetDashboardSnapshotAsync(
        DashboardPeriodKind period,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewDashboard);

        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);

        var snapshot = period switch
        {
            DashboardPeriodKind.Last14Days => Build14DaysSnapshot(now, today),
            DashboardPeriodKind.Last6Months => Build6MonthsSnapshot(now, today),
            _ => Build7DaysSnapshot(now, today)
        };

        return Task.FromResult(snapshot);
    }

    private static DashboardSnapshot Build7DaysSnapshot(DateTime now, DateOnly today)
    {
        (int Visits, decimal Revenue)[] rawDays =
        [
            (22, 16_450_000m),
            (26, 19_200_000m),
            (19, 14_850_000m),
            (28, 21_400_000m),
            (25, 18_900_000m),
            (23, 17_350_000m),
            (27, 20_650_000m)
        ];

        var trend = BuildDailyTrend(today, rawDays);
        var periodRevenue = trend.Sum(t => t.Revenue);
        var periodVisits = trend.Sum(t => t.VisitCount);

        var kpis = CreateTodayKpis(periodRevenue, periodVisits);

        var breakdown = new RevenueBreakdown(
            ConsultationFee: 45_200_000m,
            ServiceTotal: 55_650_000m,
            MedicineTotal: 27_950_000m);

        var doctors = BuildDoctorStats(scaleFactor: 1.0m, visitScale: 1.0);
        var specialties = BuildSpecialtyStatsFromDoctors(doctors);
        var medicines = BuildTopMedicines(scaleFactor: 1);

        var fromDate = today.AddDays(-6);
        var label = $"7 ngày gần đây ({fromDate:dd/MM} – {today:dd/MM/yyyy})";

        return new DashboardSnapshot(
            now,
            DashboardPeriodKind.Last7Days,
            label,
            kpis,
            trend,
            breakdown,
            specialties,
            doctors,
            medicines);
    }

    private static DashboardSnapshot Build14DaysSnapshot(DateTime now, DateOnly today)
    {
        (int Visits, decimal Revenue)[] rawDays =
        [
            (18, 13_600_000m),
            (21, 15_900_000m),
            (24, 18_150_000m),
            (20, 15_200_000m),
            (25, 19_050_000m),
            (16, 12_400_000m),
            (19, 14_350_000m),
            (22, 16_450_000m),
            (26, 19_200_000m),
            (19, 14_850_000m),
            (28, 21_400_000m),
            (25, 18_900_000m),
            (23, 17_350_000m),
            (27, 20_650_000m)
        ];

        var trend = BuildDailyTrend(today, rawDays);
        var periodRevenue = trend.Sum(t => t.Revenue);
        var periodVisits = trend.Sum(t => t.VisitCount);

        var kpis = CreateTodayKpis(periodRevenue, periodVisits);

        var breakdown = new RevenueBreakdown(
            ConsultationFee: 83_400_000m,
            ServiceTotal: 102_850_000m,
            MedicineTotal: 51_200_000m);

        var doctors = BuildDoctorStats(scaleFactor: 1.84m, visitScale: 1.84);
        var specialties = BuildSpecialtyStatsFromDoctors(doctors);
        var medicines = BuildTopMedicines(scaleFactor: 2);

        var fromDate = today.AddDays(-13);
        var label = $"14 ngày gần đây ({fromDate:dd/MM} – {today:dd/MM/yyyy})";

        return new DashboardSnapshot(
            now,
            DashboardPeriodKind.Last14Days,
            label,
            kpis,
            trend,
            breakdown,
            specialties,
            doctors,
            medicines);
    }

    private static DashboardSnapshot Build6MonthsSnapshot(DateTime now, DateOnly today)
    {
        (int Visits, decimal Revenue)[] rawMonths =
        [
            (462, 348_500_000m),
            (498, 379_200_000m),
            (524, 405_800_000m),
            (510, 392_400_000m),
            (568, 441_600_000m),
            (342, 268_900_000m)
        ];

        var trend = new List<DashboardTrendPoint>(rawMonths.Length);
        for (var i = 0; i < rawMonths.Length; i++)
        {
            var offset = i - (rawMonths.Length - 1);
            var monthDate = new DateOnly(today.Year, today.Month, 1).AddMonths(offset);
            var (visits, revenue) = rawMonths[i];
            trend.Add(new DashboardTrendPoint(
                $"Th{monthDate.Month:D2}",
                $"Tháng {monthDate:MM/yyyy}",
                revenue,
                visits,
                IsCurrentPeriod: offset == 0));
        }

        var periodRevenue = trend.Sum(t => t.Revenue);
        var periodVisits = trend.Sum(t => t.VisitCount);

        var kpis = CreateTodayKpis(periodRevenue, periodVisits);

        var breakdown = new RevenueBreakdown(
            ConsultationFee: 778_400_000m,
            ServiceTotal: 974_200_000m,
            MedicineTotal: 483_800_000m);

        var doctors = BuildDoctorStats(scaleFactor: 17.36m, visitScale: 17.08);
        var specialties = BuildSpecialtyStatsFromDoctors(doctors);
        var medicines = BuildTopMedicines(scaleFactor: 14);

        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-5);
        var label = $"6 tháng gần nhất (Th{firstMonth:MM/yyyy} – Th{today:MM/yyyy})";

        return new DashboardSnapshot(
            now,
            DashboardPeriodKind.Last6Months,
            label,
            kpis,
            trend,
            breakdown,
            specialties,
            doctors,
            medicines);
    }

    private static DashboardOverviewKpis CreateTodayKpis(decimal periodRevenue, int periodVisits) =>
        new(
            TodayVisitsTotal: 27,
            TodayVisitsCompleted: 21,
            TodayVisitsInProgress: 6,
            YesterdayVisitsTotal: 23,
            TodayRevenue: 20_650_000m,
            TodayConsultationFee: 7_250_000m,
            TodayServiceRevenue: 8_900_000m,
            TodayMedicineRevenue: 4_500_000m,
            YesterdayRevenue: 17_350_000m,
            UpcomingAppointmentsCount: 19,
            UpcomingFollowUpCount: 6,
            UpcomingHorizonDays: 3,
            PeriodTotalRevenue: periodRevenue,
            PeriodTotalVisits: periodVisits);

    private static List<DashboardTrendPoint> BuildDailyTrend(
        DateOnly today,
        (int Visits, decimal Revenue)[] rawDays)
    {
        var result = new List<DashboardTrendPoint>(rawDays.Length);
        for (var i = 0; i < rawDays.Length; i++)
        {
            var offset = i - (rawDays.Length - 1);
            var d = today.AddDays(offset);
            var (visits, revenue) = rawDays[i];
            var dayName = d.ToString("ddd", ViCulture);
            result.Add(new DashboardTrendPoint(
                d.ToString("dd/MM"),
                $"{dayName}, {d:dd/MM/yyyy}",
                revenue,
                visits,
                IsCurrentPeriod: offset == 0));
        }

        return result;
    }

    private static List<DoctorStatItem> BuildDoctorStats(decimal scaleFactor, double visitScale)
    {
        var baseRows = new (int Id, string Name, string Initials, int SpecId, string SpecName, int Visits, int Completed, int TotalAppt, decimal Revenue, string Shift)[]
        {
            (1, "BS. Nguyễn Văn An", "NA", 1, "Nội tổng quát", 44, 42, 44, 31_400_000m, "Đang trực"),
            (2, "BS. Lê Quốc Khánh", "LK", 3, "Tim mạch", 36, 35, 36, 34_850_000m, "Đang trực"),
            (3, "BS. Trần Minh Châu", "TC", 2, "Nhi khoa", 34, 34, 34, 22_900_000m, "Đang trực"),
            (4, "BS. Phạm Thu Trang", "PT", 4, "Răng-Hàm-Mặt", 30, 29, 30, 23_450_000m, "Hoàn thành ca"),
            (5, "BS. Võ Hoàng Nam", "VN", 5, "Mắt", 26, 25, 26, 16_200_000m, "Hoàn thành ca")
        };

        return baseRows.Select(r =>
        {
            var scaledVisits = Math.Max(1, (int)Math.Round(r.Visits * visitScale));
            var scaledTotal = Math.Max(scaledVisits, (int)Math.Round(r.TotalAppt * visitScale));
            var scaledCompleted = Math.Min(scaledTotal, Math.Max(1, (int)Math.Round(r.Completed * visitScale)));
            var scaledRevenue = Math.Round(r.Revenue * scaleFactor / 50_000m, 0) * 50_000m;

            return new DoctorStatItem(
                r.Id,
                r.Name,
                r.Initials,
                r.SpecId,
                r.SpecName,
                scaledVisits,
                scaledCompleted,
                scaledTotal,
                scaledRevenue,
                r.Shift);
        }).ToList();
    }

    private static List<SpecialtyStatItem> BuildSpecialtyStatsFromDoctors(IReadOnlyList<DoctorStatItem> doctors)
    {
        var totalVisits = Math.Max(1, doctors.Sum(d => d.VisitCount));

        return doctors
            .GroupBy(d => new { d.SpecialtyId, d.SpecialtyName })
            .Select(g =>
            {
                var visits = g.Sum(x => x.VisitCount);
                var revenue = g.Sum(x => x.Revenue);
                var share = Math.Round((double)visits / totalVisits * 100.0, 1);
                return new SpecialtyStatItem(
                    g.Key.SpecialtyId,
                    g.Key.SpecialtyName,
                    visits,
                    revenue,
                    share);
            })
            .OrderByDescending(s => s.VisitCount)
            .ThenByDescending(s => s.Revenue)
            .ToList();
    }

    private static List<TopMedicineStatItem> BuildTopMedicines(int scaleFactor)
    {
        var rows = new (int Id, string Name, string Active, string Unit, int Qty, int RxCount, decimal UnitPrice, int Stock)[]
        {
            (1, "Paracetamol 500mg", "Paracetamol", "Viên", 420, 38, 2_000m, 1000),
            (2, "Amoxicillin 500mg", "Amoxicillin", "Viên", 336, 26, 5_000m, 500),
            (3, "Omeprazole 20mg", "Omeprazole", "Viên", 294, 21, 8_000m, 300),
            (5, "Loratadine 10mg", "Loratadine", "Viên", 210, 19, 3_000m, 400),
            (4, "Vitamin C 500mg", "Ascorbic Acid", "Viên", 380, 17, 1_000m, 2000)
        };

        var ordered = rows
            .Select(r => new
            {
                r.Id,
                r.Name,
                r.Active,
                r.Unit,
                Qty = r.Qty * scaleFactor,
                RxCount = r.RxCount * scaleFactor,
                Revenue = r.Qty * scaleFactor * r.UnitPrice,
                r.Stock
            })
            .OrderByDescending(x => x.Qty)
            .ToList();

        return ordered
            .Select((x, idx) => new TopMedicineStatItem(
                idx + 1,
                x.Id,
                x.Name,
                x.Active,
                x.Unit,
                x.Qty,
                x.RxCount,
                x.Revenue,
                x.Stock))
            .ToList();
    }
}
