namespace ClinicManagement.App.Services.MedicalRecords;

/// <summary>
/// Luật chung cho danh sách dịch vụ chỉ định của lượt khám, dùng cho cả bản EF Core và bản InMemory
/// để hai bản không lệch nhau (BR-09, INV-10).
/// </summary>
internal static class VisitServiceRules
{
    public const int MaxQuantity = 20;

    public static string FormatServiceCode(int serviceId) => $"DV{serviceId:D2}";

    public static bool IsPaidInvoice(string? status) =>
        string.Equals(status, "Paid", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(status, "Đã thanh toán", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gộp các dòng trùng dịch vụ và kiểm tra số lượng. Trả về thông báo lỗi, hoặc null nếu hợp lệ.</summary>
    public static string? TryMerge(IReadOnlyList<VisitServiceInput> inputs, out Dictionary<int, int> merged)
    {
        merged = [];
        foreach (var input in inputs)
        {
            if (input.Quantity is < 1 or > MaxQuantity)
            {
                return QuantityMessage;
            }

            var total = merged.GetValueOrDefault(input.ServiceId) + input.Quantity;
            if (total > MaxQuantity)
            {
                return QuantityMessage;
            }

            merged[input.ServiceId] = total;
        }

        return null;
    }

    public static bool IsSame(IReadOnlyDictionary<int, int> current, IReadOnlyDictionary<int, int> requested) =>
        current.Count == requested.Count &&
        current.All(pair => requested.TryGetValue(pair.Key, out var quantity) && quantity == pair.Value);

    /// <summary>Kiểm tra thay đổi so với danh sách đang lưu. Trả về thông báo lỗi, hoặc null nếu hợp lệ.</summary>
    public static string? ValidateChange(
        IReadOnlyDictionary<int, int> current,
        IReadOnlyDictionary<int, int> requested,
        bool isInvoicePaid,
        IReadOnlyDictionary<int, (string Name, bool IsActive)> catalog)
    {
        if (isInvoicePaid)
        {
            return "Hóa đơn của lượt khám này đã thanh toán — không được thay đổi dịch vụ chỉ định (BR-09).";
        }

        foreach (var (serviceId, quantity) in requested)
        {
            if (!catalog.TryGetValue(serviceId, out var service))
            {
                return $"Không tìm thấy dịch vụ {FormatServiceCode(serviceId)} trong danh mục.";
            }

            if (service.IsActive)
            {
                continue;
            }

            if (!current.TryGetValue(serviceId, out var savedQuantity))
            {
                return $"Dịch vụ \"{service.Name}\" đã ngưng sử dụng — không thể chỉ định mới.";
            }

            if (quantity > savedQuantity)
            {
                return $"Dịch vụ \"{service.Name}\" đã ngưng sử dụng — chỉ được giữ, giảm hoặc xóa (đang lưu: {savedQuantity}).";
            }
        }

        return null;
    }

    private static string QuantityMessage => $"Số lượng mỗi dịch vụ chỉ định phải từ 1 đến {MaxQuantity}.";
}
