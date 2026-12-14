using System.Globalization;
using ClinicManagement.App.Services.Catalogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClinicManagement.App.ViewModels.Catalogs;

public sealed partial class ServiceFormViewModel : ObservableObject
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IClinicCatalogService _catalogService;
    private readonly int? _editingServiceId;
    private readonly Action<ClinicServiceItem, string> _onSaved;

    public ServiceFormViewModel(
        IClinicCatalogService catalogService,
        ClinicServiceItem? existing,
        IReadOnlyList<string> suggestedCategories,
        Action<ClinicServiceItem, string> onSaved)
    {
        _catalogService = catalogService ?? throw new ArgumentNullException(nameof(catalogService));
        _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));
        _editingServiceId = existing?.ServiceId;

        var categorySet = new List<string>
        {
            "Chẩn đoán hình ảnh",
            "Xét nghiệm",
            "Thủ thuật",
            "Khám chuyên sâu"
        };
        foreach (var cat in suggestedCategories)
        {
            if (!string.IsNullOrWhiteSpace(cat) && !categorySet.Contains(cat, StringComparer.OrdinalIgnoreCase))
            {
                categorySet.Add(cat);
            }
        }

        CategorySuggestions = categorySet;

        if (existing is not null)
        {
            DialogTitle = $"Chỉnh sửa dịch vụ — {existing.Code}";
            CodeDisplay = existing.Code;
            Name = existing.Name;
            Category = existing.Category;
            PriceText = ((long)Math.Round(existing.Price, 0)).ToString(CultureInfo.InvariantCulture);
            IsInsuranceCovered = existing.IsInsuranceCovered;
            Description = existing.Description;
            IsActive = existing.IsActive;
        }
        else
        {
            DialogTitle = "Thêm dịch vụ kỹ thuật mới";
            CodeDisplay = "Tự động tạo (DVxx)";
            Category = CategorySuggestions[0];
            PriceText = "150000";
            IsInsuranceCovered = true;
            IsActive = true;
        }
    }

    public string DialogTitle { get; }
    public string CodeDisplay { get; }
    public IReadOnlyList<string> CategorySuggestions { get; }

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _category = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PricePreview))]
    private string _priceText = string.Empty;

    [ObservableProperty]
    private bool _isInsuranceCovered;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _nameError = string.Empty;

    [ObservableProperty]
    private string _categoryError = string.Empty;

    [ObservableProperty]
    private string _priceError = string.Empty;

    [ObservableProperty]
    private string _formError = string.Empty;

    [ObservableProperty]
    private bool _isSaving;

    public string PricePreview
    {
        get
        {
            if (TryParseMoney(PriceText, out var amount) && amount >= 0)
            {
                return string.Format(ViCulture, "Hiển thị: {0:N0} VNĐ / lần thực hiện", amount);
            }

            return "Nhập đơn giá là số nguyên dương (VD: 150000)";
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
        {
            return;
        }

        NameError = string.Empty;
        CategoryError = string.Empty;
        PriceError = string.Empty;
        FormError = string.Empty;

        var valid = true;
        if (string.IsNullOrWhiteSpace(Name))
        {
            NameError = "Vui lòng nhập tên dịch vụ.";
            valid = false;
        }

        if (string.IsNullOrWhiteSpace(Category))
        {
            CategoryError = "Vui lòng chọn hoặc nhập nhóm phân loại.";
            valid = false;
        }

        if (!TryParseMoney(PriceText, out var price) || price < 0)
        {
            PriceError = "Đơn giá phải là số hợp lệ lớn hơn hoặc bằng 0.";
            valid = false;
        }

        if (!valid)
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _catalogService.SaveServiceAsync(new ClinicServiceSaveRequest(
                ServiceId: _editingServiceId,
                Name: Name.Trim(),
                Category: Category.Trim(),
                Price: price,
                IsInsuranceCovered: IsInsuranceCovered,
                Description: Description.Trim(),
                IsActive: IsActive));

            if (!result.Succeeded || result.Data is null)
            {
                FormError = result.Message;
                return;
            }

            _onSaved(result.Data, result.Message);
        }
        catch (Exception ex)
        {
            FormError = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private static bool TryParseMoney(string? raw, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = raw.Replace(".", string.Empty, StringComparison.Ordinal)
                         .Replace(",", string.Empty, StringComparison.Ordinal)
                         .Replace(" ", string.Empty, StringComparison.Ordinal)
                         .Replace("đ", string.Empty, StringComparison.OrdinalIgnoreCase)
                         .Replace("vnđ", string.Empty, StringComparison.OrdinalIgnoreCase);

        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }
}
