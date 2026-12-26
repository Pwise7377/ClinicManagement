using System.Globalization;
using ClinicManagement.App.Services.MedicalRecords;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClinicManagement.App.ViewModels.MedicalRecords;

/// <summary>Một dòng dịch vụ đã chỉ định, có nút tăng/giảm số lượng và thành tiền tính ngay.</summary>
public partial class VisitServiceRowViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly Action _onChanged;

    public VisitServiceRowViewModel(
        int index,
        VisitServiceItem item,
        string category,
        int maxQuantity,
        bool isDiscontinued,
        Action onChanged)
    {
        ArgumentNullException.ThrowIfNull(item);
        _index = index;
        ServiceId = item.ServiceId;
        ServiceName = item.ServiceName;
        UnitPrice = item.UnitPrice;
        IsInsuranceCovered = item.IsInsuranceCovered;
        CodeAndCategory = string.IsNullOrWhiteSpace(category) ? item.ServiceCode : $"{item.ServiceCode} • {category}";
        MaxQuantity = maxQuantity;
        IsDiscontinued = isDiscontinued;
        _quantity = item.Quantity;
        _onChanged = onChanged ?? throw new ArgumentNullException(nameof(onChanged));
    }

    public int ServiceId { get; }
    public string ServiceName { get; }
    public string CodeAndCategory { get; }
    public decimal UnitPrice { get; }
    public bool IsInsuranceCovered { get; }
    public int MaxQuantity { get; }

    /// <summary>Dịch vụ đã ngưng trong danh mục: chỉ được giữ, giảm hoặc xóa.</summary>
    public bool IsDiscontinued { get; }

    [ObservableProperty]
    private int _index;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LineTotal))]
    [NotifyPropertyChangedFor(nameof(LineTotalDisplay))]
    [NotifyPropertyChangedFor(nameof(CanDecrement))]
    [NotifyPropertyChangedFor(nameof(CanIncrement))]
    [NotifyPropertyChangedFor(nameof(LimitNote))]
    private int _quantity;

    public decimal LineTotal => Quantity * UnitPrice;
    public string UnitPriceDisplay => string.Format(ViCulture, "{0:N0} đ", UnitPrice);
    public string LineTotalDisplay => string.Format(ViCulture, "{0:N0} đ", LineTotal);
    public bool CanDecrement => Quantity > 1;
    public bool CanIncrement => Quantity < MaxQuantity;

    public string LimitNote => IsDiscontinued
        ? $"Đã ngưng, tối đa {MaxQuantity}"
        : Quantity >= MaxQuantity
            ? $"Tối đa {MaxQuantity}"
            : string.Empty;

    partial void OnQuantityChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, MaxQuantity);
        if (clamped != value)
        {
            Quantity = clamped;
            return;
        }

        _onChanged();
    }
}
