namespace ClinicManagement.App.Services.Dashboard;

public enum DashboardPeriodKind
{
    Last7Days,
    Last14Days,
    Last6Months
}

public sealed record DashboardOverviewKpis(
    int TodayVisitsTotal,
    int TodayVisitsCompleted,
    int TodayVisitsInProgress,
    int YesterdayVisitsTotal,
    decimal TodayRevenue,
    decimal TodayConsultationFee,
    decimal TodayServiceRevenue,
    decimal TodayMedicineRevenue,
    decimal YesterdayRevenue,
    int UpcomingAppointmentsCount,
    int UpcomingFollowUpCount,
    int UpcomingHorizonDays,
    decimal PeriodTotalRevenue,
    int PeriodTotalVisits);

public sealed record DashboardTrendPoint(
    string Label,
    string FullPeriodLabel,
    decimal Revenue,
    int VisitCount,
    bool IsCurrentPeriod);

public sealed record RevenueBreakdown(
    decimal ConsultationFee,
    decimal ServiceTotal,
    decimal MedicineTotal)
{
    public decimal Total => ConsultationFee + ServiceTotal + MedicineTotal;
}

public sealed record SpecialtyStatItem(
    int SpecialtyId,
    string SpecialtyName,
    int VisitCount,
    decimal Revenue,
    double SharePercent);

public sealed record DoctorStatItem(
    int DoctorId,
    string DoctorName,
    string Initials,
    int SpecialtyId,
    string SpecialtyName,
    int VisitCount,
    int CompletedAppointments,
    int TotalScheduledAppointments,
    decimal Revenue,
    string ShiftStatus);

public sealed record TopMedicineStatItem(
    int Rank,
    int MedicineId,
    string MedicineName,
    string ActiveIngredient,
    string Unit,
    int TotalQuantityPrescribed,
    int PrescriptionCount,
    decimal TotalRevenue,
    int CurrentStock);

public sealed record DashboardSnapshot(
    DateTime GeneratedAt,
    DashboardPeriodKind Period,
    string PeriodDisplayLabel,
    DashboardOverviewKpis Kpis,
    IReadOnlyList<DashboardTrendPoint> TrendPoints,
    RevenueBreakdown RevenueStructure,
    IReadOnlyList<SpecialtyStatItem> SpecialtyStats,
    IReadOnlyList<DoctorStatItem> DoctorStats,
    IReadOnlyList<TopMedicineStatItem> TopMedicines);
