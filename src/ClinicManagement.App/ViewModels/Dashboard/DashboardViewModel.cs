using System.Collections.ObjectModel;
using System.Data.Common;
using System.Windows.Media;
using ClinicManagement.App.Services.Dashboard;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Dashboard;

public partial class DashboardViewModel : ObservableObject
{
    private const double MaxChartBarHeight = 132.0;
    private const double MinNonZeroBarHeight = 6.0;

    private static readonly Brush CurrentRevenueBarBrush = Freeze(0x00, 0x58, 0x9E);
    private static readonly Brush PastRevenueBarBrush = Freeze(0x3B, 0x82, 0xF6);
    private static readonly Brush CurrentVisitsBarBrush = Freeze(0x00, 0x6C, 0x4C);
    private static readonly Brush PastVisitsBarBrush = Freeze(0x10, 0xB9, 0x81);

    private static readonly Brush ConsultationSegmentBrush = Freeze(0x00, 0x58, 0x9E);
    private static readonly Brush ServiceSegmentBrush = Freeze(0x00, 0x6C, 0x4C);
    private static readonly Brush MedicineSegmentBrush = Freeze(0xB4, 0x53, 0x09);

    private static readonly Brush[] SpecialtyPalette =
    [
        Freeze(0x00, 0x58, 0x9E),
        Freeze(0x02, 0x84, 0xC7),
        Freeze(0x00, 0x6C, 0x4C),
        Freeze(0x7C, 0x3A, 0xED),
        Freeze(0xB4, 0x53, 0x09)
    ];

    private static readonly (Brush Bg, Brush Fg)[] DoctorAvatarPalette =
    [
        (Freeze(0xDC, 0xE9, 0xFF), Freeze(0x00, 0x58, 0x9E)),
        (Freeze(0xD1, 0xFA, 0xE5), Freeze(0x06, 0x5F, 0x46)),
        (Freeze(0xE0, 0xE7, 0xFF), Freeze(0x37, 0x30, 0xA3)),
        (Freeze(0xFE, 0xF3, 0xC7), Freeze(0x92, 0x40, 0x0E)),
        (Freeze(0xFC, 0xE7, 0xF3), Freeze(0x9D, 0x17, 0x4D))
    ];

    private readonly IDashboardService _dashboardService;
    private readonly string _currentUserDisplayName;
    private readonly Action<DashboardSnapshot, string> _openPrintPreview;
    private readonly Func<DashboardSnapshot, string?> _exportCsv;

    private DashboardSnapshot? _currentSnapshot;
    private bool _isUpdatingFilters;

    public DashboardViewModel(
        IDashboardService dashboardService,
        string currentUserDisplayName,
        Action<DashboardSnapshot, string> openPrintPreview,
        Func<DashboardSnapshot, string?> exportCsv)
    {
        _dashboardService = dashboardService ?? throw new ArgumentNullException(nameof(dashboardService));
        _currentUserDisplayName = string.IsNullOrWhiteSpace(currentUserDisplayName)
            ? "Quản trị viên hệ thống"
            : currentUserDisplayName;
        _openPrintPreview = openPrintPreview ?? throw new ArgumentNullException(nameof(openPrintPreview));
        _exportCsv = exportCsv ?? throw new ArgumentNullException(nameof(exportCsv));

        SpecialtyFilterOptions.Add(new SpecialtyFilterOption(null, "Tất cả chuyên khoa"));
        _selectedSpecialtyFilter = SpecialtyFilterOptions[0];
    }

    public bool IsMockDataSource => _dashboardService.IsMockDataSource;

    public ObservableCollection<TrendBarItemViewModel> TrendBars { get; } = [];
    public ObservableCollection<DonutSegmentViewModel> RevenueSegments { get; } = [];
    public ObservableCollection<SpecialtyBarRowViewModel> SpecialtyBars { get; } = [];
    public ObservableCollection<TopMedicineRowViewModel> TopMedicines { get; } = [];
    public ObservableCollection<SpecialtyFilterOption> SpecialtyFilterOptions { get; } = [];
    public ObservableCollection<DoctorStatRowViewModel> FilteredDoctors { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPeriod7Days))]
    [NotifyPropertyChangedFor(nameof(IsPeriod14Days))]
    [NotifyPropertyChangedFor(nameof(IsPeriod6Months))]
    private DashboardPeriodKind _selectedPeriod = DashboardPeriodKind.Last7Days;

    public bool IsPeriod7Days => SelectedPeriod == DashboardPeriodKind.Last7Days;
    public bool IsPeriod14Days => SelectedPeriod == DashboardPeriodKind.Last14Days;
    public bool IsPeriod6Months => SelectedPeriod == DashboardPeriodKind.Last6Months;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisitsChartMode))]
    [NotifyPropertyChangedFor(nameof(TrendChartTitle))]
    private bool _isRevenueChartMode = true;

    public bool IsVisitsChartMode => !IsRevenueChartMode;

    public string TrendChartTitle => IsRevenueChartMode
        ? "Biểu đồ doanh thu theo thời gian"
        : "Biểu đồ lượt khám theo thời gian";

    // KPI Strings (DSH-01)
    [ObservableProperty] private string _todayVisitsDisplay = "0";
    [ObservableProperty] private string _todayVisitsSubtitle = "Chưa có lượt khám";
    [ObservableProperty] private string _todayVisitsDeltaBadge = "0%";
    [ObservableProperty] private bool _isTodayVisitsPositive = true;

    [ObservableProperty] private string _todayRevenueDisplay = "0 đ";
    [ObservableProperty] private string _todayRevenueSubtitle = string.Empty;
    [ObservableProperty] private string _todayRevenueDeltaBadge = "0%";
    [ObservableProperty] private bool _isTodayRevenuePositive = true;

    [ObservableProperty] private string _upcomingAppointmentsDisplay = "0";
    [ObservableProperty] private string _upcomingAppointmentsSubtitle = string.Empty;

    [ObservableProperty] private string _periodRevenueDisplay = "0 đ";
    [ObservableProperty] private string _periodRevenueSubtitle = string.Empty;

    [ObservableProperty] private string _lastUpdatedDisplay = "Đang tải số liệu phòng khám...";

    // Trend Chart Labels (DSH-02 / DSH-03)
    [ObservableProperty] private string _trendChartSubtitle = string.Empty;
    [ObservableProperty] private string _trendPeakSummary = string.Empty;
    [ObservableProperty] private string _yAxisMaxLabel = "0";
    [ObservableProperty] private string _yAxisMidLabel = "0";

    // Revenue Donut (DSH-02)
    [ObservableProperty] private string _donutCenterTotal = "0";
    [ObservableProperty] private string _revenueStructureTotalDisplay = "Tổng thu: 0 đ";

    // Specialties (DSH-05)
    [ObservableProperty] private string _specialtyTotalSummary = "0 chuyên khoa";

    // Doctors Table & Filters (DSH-04)
    [ObservableProperty] private SpecialtyFilterOption? _selectedSpecialtyFilter;
    [ObservableProperty] private string _doctorSearchText = string.Empty;
    [ObservableProperty] private string _doctorTotalVisitsDisplay = "0 lượt";
    [ObservableProperty] private string _doctorTotalRevenueDisplay = "0 đ";
    [ObservableProperty] private string _doctorSummaryCountDisplay = "0 bác sĩ";
    [ObservableProperty] private string _doctorShiftStatusSummary = string.Empty;
    [ObservableProperty] private bool _hasFilteredDoctors;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectPeriodCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportExcelCommand))]
    private bool _isBusy;

    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;

    partial void OnSelectedSpecialtyFilterChanged(SpecialtyFilterOption? value)
    {
        if (!_isUpdatingFilters)
        {
            ApplyDoctorFilter();
        }
    }

    partial void OnDoctorSearchTextChanged(string value)
    {
        if (!_isUpdatingFilters)
        {
            ApplyDoctorFilter();
        }
    }

    private bool CanExecuteBusySensitive() => !IsBusy;
    private bool CanExportOrPrint() => !IsBusy && _currentSnapshot is not null;

    [RelayCommand(CanExecute = nameof(CanExecuteBusySensitive))]
    private async Task LoadAsync()
    {
        await FetchSnapshotAsync(SelectedPeriod);
    }

    [RelayCommand(CanExecute = nameof(CanExecuteBusySensitive))]
    private async Task SelectPeriodAsync(string? periodKey)
    {
        var nextPeriod = periodKey switch
        {
            "14d" => DashboardPeriodKind.Last14Days,
            "6m" => DashboardPeriodKind.Last6Months,
            _ => DashboardPeriodKind.Last7Days
        };

        if (nextPeriod == SelectedPeriod && _currentSnapshot is not null)
        {
            return;
        }

        SelectedPeriod = nextPeriod;
        await FetchSnapshotAsync(nextPeriod);
    }

    [RelayCommand]
    private void SetChartMode(string? mode)
    {
        var wantsRevenue = !string.Equals(mode, "visits", StringComparison.OrdinalIgnoreCase);
        if (wantsRevenue == IsRevenueChartMode)
        {
            return;
        }

        IsRevenueChartMode = wantsRevenue;
        RebuildTrendBars();
    }

    [RelayCommand(CanExecute = nameof(CanExportOrPrint))]
    private void PrintReport()
    {
        if (_currentSnapshot is null)
        {
            return;
        }

        _openPrintPreview(_currentSnapshot, _currentUserDisplayName);
    }

    [RelayCommand(CanExecute = nameof(CanExportOrPrint))]
    private void ExportExcel()
    {
        if (_currentSnapshot is null)
        {
            return;
        }

        try
        {
            var message = _exportCsv(_currentSnapshot);
            if (!string.IsNullOrWhiteSpace(message))
            {
                IsError = false;
                StatusMessage = message;
            }
        }
        catch (Exception ex)
        {
            IsError = true;
            StatusMessage = $"Không thể xuất tệp báo cáo: {ex.Message}";
        }
    }

    private async Task FetchSnapshotAsync(DashboardPeriodKind period)
    {
        IsBusy = true;
        IsError = false;
        StatusMessage = string.Empty;

        try
        {
            var snapshot = await _dashboardService.GetDashboardSnapshotAsync(period);
            OnPropertyChanged(nameof(IsMockDataSource));
            _currentSnapshot = snapshot;

            HydrateKpis(snapshot);
            RebuildTrendBars();
            RebuildRevenueDonut(snapshot.RevenueStructure);
            RebuildSpecialtyBars(snapshot.SpecialtyStats);
            RebuildTopMedicines(snapshot.TopMedicines);
            RebuildSpecialtyFilterOptions(snapshot.DoctorStats);
            ApplyDoctorFilter();

            PrintReportCommand.NotifyCanExecuteChanged();
            ExportExcelCommand.NotifyCanExecuteChanged();
        }
        catch (UnauthorizedAccessException ex)
        {
            IsError = true;
            StatusMessage = ex.Message;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            IsError = true;
            StatusMessage = "Không thể tải dữ liệu thống kê tổng quan. Vui lòng thử lại.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void HydrateKpis(DashboardSnapshot snapshot)
    {
        var k = snapshot.Kpis;
        LastUpdatedDisplay = $"Kỳ thống kê: {snapshot.PeriodDisplayLabel} • Cập nhật lúc {snapshot.GeneratedAt:HH:mm:ss}";

        TodayVisitsDisplay = $"{k.TodayVisitsTotal:N0}";
        TodayVisitsSubtitle = $"Hoàn tất: {k.TodayVisitsCompleted:N0} • Đang chờ/khám: {k.TodayVisitsInProgress:N0}";
        (TodayVisitsDeltaBadge, IsTodayVisitsPositive) = FormatDelta(k.TodayVisitsTotal, k.YesterdayVisitsTotal, "hôm qua");

        TodayRevenueDisplay = $"{k.TodayRevenue:N0} đ";
        TodayRevenueSubtitle = $"Phí: {FormatCompactMoney(k.TodayConsultationFee)} • DV: {FormatCompactMoney(k.TodayServiceRevenue)} • Thuốc: {FormatCompactMoney(k.TodayMedicineRevenue)}";
        (TodayRevenueDeltaBadge, IsTodayRevenuePositive) = FormatDelta(k.TodayRevenue, k.YesterdayRevenue, "hôm qua");

        UpcomingAppointmentsDisplay = $"{k.UpcomingAppointmentsCount:N0}";
        UpcomingAppointmentsSubtitle = $"Trong {k.UpcomingHorizonDays} ngày tới • Gồm {k.UpcomingFollowUpCount:N0} lịch tái khám";

        PeriodRevenueDisplay = FormatCompactCurrencyFull(k.PeriodTotalRevenue);
        PeriodRevenueSubtitle = $"{k.PeriodTotalVisits:N0} lượt khám • {snapshot.PeriodDisplayLabel}";
    }

    private void RebuildTrendBars()
    {
        TrendBars.Clear();
        if (_currentSnapshot is null || _currentSnapshot.TrendPoints.Count == 0)
        {
            YAxisMaxLabel = "0";
            YAxisMidLabel = "0";
            TrendChartSubtitle = string.Empty;
            TrendPeakSummary = string.Empty;
            return;
        }

        var points = _currentSnapshot.TrendPoints;
        if (IsRevenueChartMode)
        {
            var rawMax = points.Max(p => p.Revenue);
            var scaleMax = rawMax <= 0m ? 1_000_000m : rawMax * 1.15m;

            YAxisMaxLabel = FormatCompactMoney(scaleMax);
            YAxisMidLabel = FormatCompactMoney(scaleMax / 2m);

            var peak = points.MaxBy(p => p.Revenue)!;
            var avg = points.Average(p => p.Revenue);
            TrendChartSubtitle = $"{_currentSnapshot.PeriodDisplayLabel} • Trung bình: {FormatCompactMoney(avg)}/kỳ";
            TrendPeakSummary = $"Cao nhất: {peak.Label} ({FormatCompactMoney(peak.Revenue)})";

            foreach (var p in points)
            {
                var ratio = scaleMax <= 0m ? 0.0 : (double)(p.Revenue / scaleMax);
                var height = p.Revenue <= 0m ? 0.0 : Math.Max(MinNonZeroBarHeight, Math.Round(ratio * MaxChartBarHeight, 1));
                var brush = p.IsCurrentPeriod ? CurrentRevenueBarBrush : PastRevenueBarBrush;

                TrendBars.Add(new TrendBarItemViewModel(
                    p,
                    height,
                    FormatCompactMoney(p.Revenue),
                    $"{p.FullPeriodLabel}\nDoanh thu: {p.Revenue:N0} đ\nLượt khám: {p.VisitCount:N0} lượt",
                    ReferenceEquals(p, peak),
                    brush));
            }
        }
        else
        {
            var rawMax = points.Max(p => p.VisitCount);
            var scaleMax = rawMax <= 0 ? 10.0 : rawMax * 1.18;

            YAxisMaxLabel = $"{Math.Ceiling(scaleMax):N0}";
            YAxisMidLabel = $"{Math.Ceiling(scaleMax / 2.0):N0}";

            var peak = points.MaxBy(p => p.VisitCount)!;
            var avg = points.Average(p => p.VisitCount);
            TrendChartSubtitle = $"{_currentSnapshot.PeriodDisplayLabel} • Trung bình: {avg:0.#} lượt/kỳ";
            TrendPeakSummary = $"Cao nhất: {peak.Label} ({peak.VisitCount:N0} lượt)";

            foreach (var p in points)
            {
                var ratio = scaleMax <= 0.0 ? 0.0 : p.VisitCount / scaleMax;
                var height = p.VisitCount <= 0 ? 0.0 : Math.Max(MinNonZeroBarHeight, Math.Round(ratio * MaxChartBarHeight, 1));
                var brush = p.IsCurrentPeriod ? CurrentVisitsBarBrush : PastVisitsBarBrush;

                TrendBars.Add(new TrendBarItemViewModel(
                    p,
                    height,
                    $"{p.VisitCount}",
                    $"{p.FullPeriodLabel}\nLượt khám: {p.VisitCount:N0} lượt\nDoanh thu: {p.Revenue:N0} đ",
                    ReferenceEquals(p, peak),
                    brush));
            }
        }
    }

    private void RebuildRevenueDonut(RevenueBreakdown breakdown)
    {
        RevenueSegments.Clear();
        var total = breakdown.Total;
        DonutCenterTotal = FormatCompactMoney(total);
        RevenueStructureTotalDisplay = $"Tổng thu kỳ: {total:N0} đ";

        const double cx = 68.0;
        const double cy = 68.0;
        const double outerR = 62.0;
        const double innerR = 40.0;

        (string Label, decimal Amount, Brush Color)[] items =
        [
            ("Phí khám bệnh", breakdown.ConsultationFee, ConsultationSegmentBrush),
            ("Dịch vụ kỹ thuật", breakdown.ServiceTotal, ServiceSegmentBrush),
            ("Thuốc & Vật tư", breakdown.MedicineTotal, MedicineSegmentBrush)
        ];

        var currentAngle = -90.0;
        foreach (var (label, amount, brush) in items)
        {
            var percent = total <= 0m ? 0.0 : (double)(amount / total * 100m);
            var sweep = total <= 0m ? 0.0 : (double)(amount / total) * 360.0;
            // Small visual gap between non-zero arcs when multiple segments are visible
            var gapSweep = sweep > 3.0 ? Math.Max(0.5, sweep - 1.5) : sweep;
            var geom = DonutSegmentViewModel.BuildDonutArcGeometry(cx, cy, outerR, innerR, currentAngle, gapSweep);
            currentAngle += sweep;

            RevenueSegments.Add(new DonutSegmentViewModel(label, amount, percent, brush, geom));
        }
    }

    private void RebuildSpecialtyBars(IReadOnlyList<SpecialtyStatItem> stats)
    {
        SpecialtyBars.Clear();
        SpecialtyTotalSummary = $"{stats.Count} Chuyên khoa";

        var maxVisits = Math.Max(1, stats.Count == 0 ? 1 : stats.Max(s => s.VisitCount));
        for (var i = 0; i < stats.Count; i++)
        {
            var item = stats[i];
            var ratio = (double)item.VisitCount / maxVisits;
            var brush = SpecialtyPalette[i % SpecialtyPalette.Length];
            SpecialtyBars.Add(new SpecialtyBarRowViewModel(item, ratio, brush));
        }
    }

    private void RebuildTopMedicines(IReadOnlyList<TopMedicineStatItem> medicines)
    {
        TopMedicines.Clear();
        var maxQty = Math.Max(1, medicines.Count == 0 ? 1 : medicines.Max(m => m.TotalQuantityPrescribed));
        foreach (var med in medicines)
        {
            var ratio = (double)med.TotalQuantityPrescribed / maxQty;
            TopMedicines.Add(new TopMedicineRowViewModel(med, ratio));
        }
    }

    private void RebuildSpecialtyFilterOptions(IReadOnlyList<DoctorStatItem> doctors)
    {
        _isUpdatingFilters = true;
        try
        {
            var currentSpecId = SelectedSpecialtyFilter?.SpecialtyId;
            SpecialtyFilterOptions.Clear();
            SpecialtyFilterOptions.Add(new SpecialtyFilterOption(null, "Tất cả chuyên khoa"));

            foreach (var spec in doctors
                .Select(d => new { d.SpecialtyId, d.SpecialtyName })
                .Distinct()
                .OrderBy(s => s.SpecialtyName))
            {
                SpecialtyFilterOptions.Add(new SpecialtyFilterOption(spec.SpecialtyId, spec.SpecialtyName));
            }

            SelectedSpecialtyFilter = SpecialtyFilterOptions.FirstOrDefault(s => s.SpecialtyId == currentSpecId)
                ?? SpecialtyFilterOptions[0];
        }
        finally
        {
            _isUpdatingFilters = false;
        }
    }

    private void ApplyDoctorFilter()
    {
        FilteredDoctors.Clear();
        if (_currentSnapshot is null)
        {
            HasFilteredDoctors = false;
            DoctorSummaryCountDisplay = "0 bác sĩ";
            DoctorTotalVisitsDisplay = "0 lượt";
            DoctorTotalRevenueDisplay = "0 đ";
            DoctorShiftStatusSummary = string.Empty;
            return;
        }

        IEnumerable<DoctorStatItem> query = _currentSnapshot.DoctorStats;

        if (SelectedSpecialtyFilter?.SpecialtyId is int specId)
        {
            query = query.Where(d => d.SpecialtyId == specId);
        }

        var kw = DoctorSearchText?.Trim() ?? string.Empty;
        if (kw.Length > 0)
        {
            query = query.Where(d =>
                d.DoctorName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                d.SpecialtyName.Contains(kw, StringComparison.OrdinalIgnoreCase));
        }

        var rows = query
            .OrderByDescending(d => d.Revenue)
            .ThenByDescending(d => d.VisitCount)
            .ToList();

        for (var i = 0; i < rows.Count; i++)
        {
            var palette = DoctorAvatarPalette[i % DoctorAvatarPalette.Length];
            FilteredDoctors.Add(new DoctorStatRowViewModel(i + 1, rows[i], palette.Bg, palette.Fg));
        }

        HasFilteredDoctors = FilteredDoctors.Count > 0;
        DoctorSummaryCountDisplay = $"{FilteredDoctors.Count} / {_currentSnapshot.DoctorStats.Count} bác sĩ";

        var totalVisits = rows.Sum(r => r.VisitCount);
        var totalRev = rows.Sum(r => r.Revenue);
        var onDuty = rows.Count(r => string.Equals(r.ShiftStatus, "Đang trực", StringComparison.OrdinalIgnoreCase));
        var doneShift = rows.Count(r => string.Equals(r.ShiftStatus, "Hoàn thành ca", StringComparison.OrdinalIgnoreCase));
        var otherShift = rows.Count - onDuty - doneShift;

        DoctorTotalVisitsDisplay = $"{totalVisits:N0} lượt";
        DoctorTotalRevenueDisplay = $"{totalRev:N0} đ";
        DoctorShiftStatusSummary = rows.Count == 0
            ? string.Empty
            : otherShift == 0
                ? $"{onDuty} Đang trực • {doneShift} Hoàn thành ca"
                : $"{onDuty} Đang trực • {doneShift} Hoàn thành ca • {otherShift} Ngoài ca";
    }

    private static (string Badge, bool IsPositive) FormatDelta(decimal current, decimal previous, string suffix)
    {
        if (previous <= 0m)
        {
            return (current > 0m ? $"+100% so với {suffix}" : $"0% so với {suffix}", current >= 0m);
        }

        var diffPct = Math.Round((double)((current - previous) / previous * 100m), 1);
        var sign = diffPct >= 0 ? "+" : string.Empty;
        return ($"{sign}{diffPct:0.#}% so với {suffix}", diffPct >= 0);
    }

    private static string FormatCompactMoney(decimal amount) => amount switch
    {
        >= 1_000_000_000m => $"{amount / 1_000_000_000m:0.##}B",
        >= 1_000_000m => $"{amount / 1_000_000m:0.##}M",
        >= 1_000m => $"{amount / 1_000m:0.#}K",
        _ => $"{amount:N0}"
    };

    private static string FormatCompactCurrencyFull(decimal amount) => amount switch
    {
        >= 1_000_000_000m => $"{amount / 1_000_000_000m:0.##} tỷ đ",
        _ => $"{amount:N0} đ"
    };

    private static Brush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
