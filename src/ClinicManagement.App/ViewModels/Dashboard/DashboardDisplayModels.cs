using System.Windows;
using System.Windows.Media;
using ClinicManagement.App.Services.Dashboard;

namespace ClinicManagement.App.ViewModels.Dashboard;

public sealed record SpecialtyFilterOption(int? SpecialtyId, string DisplayName);

public sealed class TrendBarItemViewModel
{
    public TrendBarItemViewModel(
        DashboardTrendPoint point,
        double barHeight,
        string valueLabel,
        string tooltipText,
        bool isPeak,
        Brush barBrush)
    {
        ArgumentNullException.ThrowIfNull(point);
        Label = point.Label;
        FullPeriodLabel = point.FullPeriodLabel;
        Revenue = point.Revenue;
        VisitCount = point.VisitCount;
        IsCurrentPeriod = point.IsCurrentPeriod;
        BarHeight = barHeight;
        ValueLabel = valueLabel;
        TooltipText = tooltipText;
        IsPeak = isPeak;
        BarBrush = barBrush;
    }

    public string Label { get; }
    public string FullPeriodLabel { get; }
    public decimal Revenue { get; }
    public int VisitCount { get; }
    public bool IsCurrentPeriod { get; }
    public double BarHeight { get; }
    public string ValueLabel { get; }
    public string TooltipText { get; }
    public bool IsPeak { get; }
    public Brush BarBrush { get; }
}

public sealed class DonutSegmentViewModel
{
    public DonutSegmentViewModel(
        string label,
        decimal amount,
        double percent,
        Brush colorBrush,
        Geometry arcGeometry)
    {
        Label = label;
        AmountDisplay = $"{amount:N0} đ";
        PercentDisplay = $"{percent:0.0}%";
        ColorBrush = colorBrush;
        ArcGeometry = arcGeometry;
    }

    public string Label { get; }
    public string AmountDisplay { get; }
    public string PercentDisplay { get; }
    public Brush ColorBrush { get; }
    public Geometry ArcGeometry { get; }

    /// <summary>
    /// Builds a frozen WPF StreamGeometry donut arc sector with outer and inner radii.
    /// Splits near-360° arcs into two half-circles so WPF ArcSegment renders a full ring cleanly.
    /// </summary>
    public static Geometry BuildDonutArcGeometry(
        double cx,
        double cy,
        double outerR,
        double innerR,
        double startAngleDeg,
        double sweepAngleDeg)
    {
        if (sweepAngleDeg <= 0.01)
        {
            return Geometry.Empty;
        }

        if (sweepAngleDeg >= 359.9)
        {
            var group = new GeometryGroup();
            group.Children.Add(BuildSingleArc(cx, cy, outerR, innerR, startAngleDeg, 179.95));
            group.Children.Add(BuildSingleArc(cx, cy, outerR, innerR, startAngleDeg + 179.95, 179.95));
            group.Freeze();
            return group;
        }

        return BuildSingleArc(cx, cy, outerR, innerR, startAngleDeg, sweepAngleDeg);
    }

    private static Geometry BuildSingleArc(
        double cx,
        double cy,
        double outerR,
        double innerR,
        double startAngleDeg,
        double sweepAngleDeg)
    {
        static Point Polar(double centerX, double centerY, double r, double angleDeg)
        {
            var rad = angleDeg * Math.PI / 180.0;
            return new Point(centerX + (r * Math.Cos(rad)), centerY + (r * Math.Sin(rad)));
        }

        var endAngleDeg = startAngleDeg + sweepAngleDeg;
        var isLargeArc = sweepAngleDeg > 180.0;

        var outerStart = Polar(cx, cy, outerR, startAngleDeg);
        var outerEnd = Polar(cx, cy, outerR, endAngleDeg);
        var innerEnd = Polar(cx, cy, innerR, endAngleDeg);
        var innerStart = Polar(cx, cy, innerR, startAngleDeg);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(outerStart, isFilled: true, isClosed: true);
            ctx.ArcTo(outerEnd, new Size(outerR, outerR), 0, isLargeArc, SweepDirection.Clockwise, isStroked: false, isSmoothJoin: false);
            ctx.LineTo(innerEnd, isStroked: false, isSmoothJoin: false);
            ctx.ArcTo(innerStart, new Size(innerR, innerR), 0, isLargeArc, SweepDirection.Counterclockwise, isStroked: false, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }
}

public sealed class SpecialtyBarRowViewModel
{
    public SpecialtyBarRowViewModel(
        SpecialtyStatItem item,
        double relativeRatio,
        Brush accentBrush)
    {
        ArgumentNullException.ThrowIfNull(item);
        SpecialtyName = item.SpecialtyName;
        VisitCountDisplay = $"{item.VisitCount:N0} lượt ({item.SharePercent:0.0}%)";
        RevenueDisplay = $"{item.Revenue:N0} đ";

        var clamped = Math.Clamp(relativeRatio, 0.04, 1.0);
        FilledStarWidth = new GridLength(clamped, GridUnitType.Star);
        RemainingStarWidth = new GridLength(Math.Max(0.0, 1.0 - clamped), GridUnitType.Star);
        AccentBrush = accentBrush;
    }

    public string SpecialtyName { get; }
    public string VisitCountDisplay { get; }
    public string RevenueDisplay { get; }
    public GridLength FilledStarWidth { get; }
    public GridLength RemainingStarWidth { get; }
    public Brush AccentBrush { get; }
}

public sealed class DoctorStatRowViewModel
{
    public DoctorStatRowViewModel(
        int index,
        DoctorStatItem item,
        Brush avatarBackground,
        Brush avatarForeground)
    {
        ArgumentNullException.ThrowIfNull(item);
        Index = index;
        DoctorId = item.DoctorId;
        DoctorName = item.DoctorName;
        Initials = item.Initials;
        SpecialtyId = item.SpecialtyId;
        SpecialtyName = item.SpecialtyName;
        VisitCount = item.VisitCount;
        VisitCountDisplay = $"{item.VisitCount:N0} lượt";
        Revenue = item.Revenue;
        RevenueDisplay = $"{item.Revenue:N0} đ";

        var rate = item.TotalScheduledAppointments > 0
            ? (double)item.CompletedAppointments / item.TotalScheduledAppointments * 100.0
            : 100.0;
        CompletionRateDisplay = $"{rate:0}%";

        ShiftStatus = item.ShiftStatus;
        IsOnDuty = string.Equals(item.ShiftStatus, "Đang trực", StringComparison.OrdinalIgnoreCase);
        AvatarBackground = avatarBackground;
        AvatarForeground = avatarForeground;
    }

    public int Index { get; }
    public int DoctorId { get; }
    public string DoctorName { get; }
    public string Initials { get; }
    public int SpecialtyId { get; }
    public string SpecialtyName { get; }
    public int VisitCount { get; }
    public string VisitCountDisplay { get; }
    public decimal Revenue { get; }
    public string RevenueDisplay { get; }
    public string CompletionRateDisplay { get; }
    public string ShiftStatus { get; }
    public bool IsOnDuty { get; }
    public Brush AvatarBackground { get; }
    public Brush AvatarForeground { get; }
}

public sealed class TopMedicineRowViewModel
{
    public TopMedicineRowViewModel(TopMedicineStatItem item, double relativeRatio)
    {
        ArgumentNullException.ThrowIfNull(item);
        Rank = item.Rank;
        RankBadge = $"#{item.Rank}";
        MedicineName = item.MedicineName;
        ActiveIngredient = item.ActiveIngredient;
        QuantityDisplay = $"{item.TotalQuantityPrescribed:N0} {item.Unit}";
        PrescriptionCountDisplay = $"{item.PrescriptionCount:N0} đơn";
        RevenueDisplay = $"{item.TotalRevenue:N0} đ";
        StockDisplay = $"Tồn: {item.CurrentStock:N0}";
        IsLowStock = item.CurrentStock <= 20;

        var clamped = Math.Clamp(relativeRatio, 0.05, 1.0);
        FilledStarWidth = new GridLength(clamped, GridUnitType.Star);
        RemainingStarWidth = new GridLength(Math.Max(0.0, 1.0 - clamped), GridUnitType.Star);
    }

    public int Rank { get; }
    public string RankBadge { get; }
    public string MedicineName { get; }
    public string ActiveIngredient { get; }
    public string QuantityDisplay { get; }
    public string PrescriptionCountDisplay { get; }
    public string RevenueDisplay { get; }
    public string StockDisplay { get; }
    public bool IsLowStock { get; }
    public GridLength FilledStarWidth { get; }
    public GridLength RemainingStarWidth { get; }
}
