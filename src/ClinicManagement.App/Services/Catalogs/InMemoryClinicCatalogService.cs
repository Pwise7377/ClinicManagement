using ClinicManagement.App.Services.Authorization;

namespace ClinicManagement.App.Services.Catalogs;

public sealed class InMemoryClinicCatalogService : IClinicCatalogService
{
    private readonly IAuthorizationService? _authorizationService;
    private readonly List<SpecialtyRecord> _specialties;
    private readonly List<ServiceRecord> _services;
    private readonly List<MedicineRecord> _medicines;
    private int _nextSpecialtyId;
    private int _nextServiceId;
    private int _nextMedicineId;
    private int _nextStockEntryId;

    public InMemoryClinicCatalogService(IAuthorizationService? authorizationService)
    {
        _authorizationService = authorizationService;
        _specialties = CreateSeedSpecialties();
        _services = CreateSeedServices();
        _medicines = CreateSeedMedicines(out _nextStockEntryId);
        _nextSpecialtyId = _specialties.Max(x => x.SpecialtyId) + 1;
        _nextServiceId = _services.Max(x => x.ServiceId) + 1;
        _nextMedicineId = _medicines.Max(x => x.MedicineId) + 1;
    }

    public bool IsMockDataSource => true;

    #region Specialties

    public Task<IReadOnlyList<SpecialtyItem>> GetSpecialtiesAsync(
        SpecialtyQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewSpecialties);

        IEnumerable<SpecialtyRecord> filtered = _specialties;
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            filtered = filtered.Where(s =>
                s.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.LeadDoctorName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (query.IsActiveFilter.HasValue)
        {
            filtered = filtered.Where(s => s.IsActive == query.IsActiveFilter.Value);
        }

        IReadOnlyList<SpecialtyItem> result = filtered
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.SpecialtyId)
            .Select(ToSpecialtyItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<SpecialtyOverviewStats> GetSpecialtyStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewSpecialties);

        var active = _specialties.Where(s => s.IsActive).ToList();
        var avgFee = active.Count > 0 ? Math.Round(active.Average(s => s.ConsultationFee), 0) : 0m;
        return Task.FromResult(new SpecialtyOverviewStats(
            TotalCount: _specialties.Count,
            ActiveCount: active.Count,
            InactiveCount: _specialties.Count - active.Count,
            TotalDoctors: _specialties.Sum(s => s.DoctorCount),
            AverageFee: avgFee));
    }

    public Task<CatalogOperationResult<SpecialtyItem>> SaveSpecialtyAsync(
        SpecialtySaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageSpecialties);

        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Failure("Vui lòng nhập tên chuyên khoa."));
        }

        if (request.ConsultationFee < 0)
        {
            return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Failure("Phí khám không được là số âm."));
        }

        var duplicate = _specialties.Any(s =>
            string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)
            && (!request.SpecialtyId.HasValue || s.SpecialtyId != request.SpecialtyId.Value));

        if (duplicate)
        {
            return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Failure($"Chuyên khoa \"{name}\" đã tồn tại trong danh mục."));
        }

        if (request.SpecialtyId.HasValue)
        {
            var existing = _specialties.FirstOrDefault(s => s.SpecialtyId == request.SpecialtyId.Value);
            if (existing is null)
            {
                return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Failure("Không tìm thấy chuyên khoa cần cập nhật."));
            }

            existing.Name = name;
            existing.ConsultationFee = request.ConsultationFee;
            existing.LeadDoctorName = request.LeadDoctorName?.Trim() ?? string.Empty;
            existing.Description = request.Description?.Trim() ?? string.Empty;
            existing.IsActive = request.IsActive;

            return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Success(
                $"Đã cập nhật chuyên khoa {existing.Code} — {existing.Name}.",
                ToSpecialtyItem(existing)));
        }

        var newId = _nextSpecialtyId++;
        var created = new SpecialtyRecord
        {
            SpecialtyId = newId,
            Code = $"CK{newId:D2}",
            Name = name,
            ConsultationFee = request.ConsultationFee,
            LeadDoctorName = request.LeadDoctorName?.Trim() ?? string.Empty,
            DoctorCount = 0,
            VisitCount = 0,
            Description = request.Description?.Trim() ?? string.Empty,
            IsActive = request.IsActive
        };
        _specialties.Add(created);

        return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Success(
            $"Đã thêm chuyên khoa mới {created.Code} — {created.Name}.",
            ToSpecialtyItem(created)));
    }

    public Task<CatalogOperationResult<SpecialtyItem>> ToggleSpecialtyStatusAsync(
        int specialtyId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageSpecialties);

        var existing = _specialties.FirstOrDefault(s => s.SpecialtyId == specialtyId);
        if (existing is null)
        {
            return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Failure("Không tìm thấy chuyên khoa."));
        }

        existing.IsActive = !existing.IsActive;
        var stateLabel = existing.IsActive ? "kích hoạt lại" : "ngưng sử dụng";
        return Task.FromResult(CatalogOperationResult<SpecialtyItem>.Success(
            $"Đã {stateLabel} chuyên khoa {existing.Code} — {existing.Name}.",
            ToSpecialtyItem(existing)));
    }

    public Task<CatalogOperationResult<bool>> DeleteSpecialtyAsync(
        int specialtyId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageSpecialties);

        var existing = _specialties.FirstOrDefault(s => s.SpecialtyId == specialtyId);
        if (existing is null)
        {
            return Task.FromResult(CatalogOperationResult<bool>.Failure("Không tìm thấy chuyên khoa."));
        }

        if (existing.DoctorCount > 0 || existing.VisitCount > 0)
        {
            return Task.FromResult(CatalogOperationResult<bool>.Failure(
                $"Không thể xóa chuyên khoa \"{existing.Name}\" vì đã có {existing.DoctorCount} bác sĩ / {existing.VisitCount} lượt khám liên kết (SPC-04). Hãy dùng nút Ngưng sử dụng."));
        }

        _specialties.Remove(existing);
        return Task.FromResult(CatalogOperationResult<bool>.Success(
            $"Đã xóa chuyên khoa {existing.Code} — {existing.Name}.",
            true));
    }

    #endregion

    #region Services

    public Task<IReadOnlyList<ClinicServiceItem>> GetServicesAsync(
        ClinicServiceQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        IEnumerable<ServiceRecord> filtered = _services;
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            filtered = filtered.Where(s =>
                s.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.Category.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.Category) && !string.Equals(query.Category, "Tất cả", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(s => string.Equals(s.Category, query.Category, StringComparison.OrdinalIgnoreCase));
        }

        if (query.IsInsuranceCoveredFilter.HasValue)
        {
            filtered = filtered.Where(s => s.IsInsuranceCovered == query.IsInsuranceCoveredFilter.Value);
        }

        if (query.IsActiveFilter.HasValue)
        {
            filtered = filtered.Where(s => s.IsActive == query.IsActiveFilter.Value);
        }

        IReadOnlyList<ClinicServiceItem> result = filtered
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.ServiceId)
            .Select(ToServiceItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<string>> GetServiceCategoriesAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        IReadOnlyList<string> categories = _services
            .Select(s => s.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Task.FromResult(categories);
    }

    public Task<ClinicServiceOverviewStats> GetServiceStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        var active = _services.Where(s => s.IsActive).ToList();
        var avgPrice = active.Count > 0 ? Math.Round(active.Average(s => s.Price), 0) : 0m;
        return Task.FromResult(new ClinicServiceOverviewStats(
            TotalCount: _services.Count,
            ActiveCount: active.Count,
            InsuranceCoveredCount: active.Count(s => s.IsInsuranceCovered),
            AveragePrice: avgPrice));
    }

    public Task<CatalogOperationResult<ClinicServiceItem>> SaveServiceAsync(
        ClinicServiceSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        var name = request.Name?.Trim() ?? string.Empty;
        var category = request.Category?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Failure("Vui lòng nhập tên dịch vụ."));
        }

        if (string.IsNullOrWhiteSpace(category))
        {
            return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Failure("Vui lòng chọn hoặc nhập nhóm phân loại dịch vụ."));
        }

        if (request.Price < 0)
        {
            return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Failure("Đơn giá dịch vụ không được là số âm."));
        }

        var duplicate = _services.Any(s =>
            string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)
            && (!request.ServiceId.HasValue || s.ServiceId != request.ServiceId.Value));

        if (duplicate)
        {
            return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Failure($"Dịch vụ \"{name}\" đã tồn tại trong danh mục."));
        }

        if (request.ServiceId.HasValue)
        {
            var existing = _services.FirstOrDefault(s => s.ServiceId == request.ServiceId.Value);
            if (existing is null)
            {
                return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Failure("Không tìm thấy dịch vụ cần cập nhật."));
            }

            existing.Name = name;
            existing.Category = category;
            existing.Price = request.Price;
            existing.IsInsuranceCovered = request.IsInsuranceCovered;
            existing.Description = request.Description?.Trim() ?? string.Empty;
            existing.IsActive = request.IsActive;

            return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Success(
                $"Đã cập nhật dịch vụ {existing.Code} — {existing.Name}.",
                ToServiceItem(existing)));
        }

        var newId = _nextServiceId++;
        var created = new ServiceRecord
        {
            ServiceId = newId,
            Code = $"DV{newId:D2}",
            Name = name,
            Category = category,
            Price = request.Price,
            IsInsuranceCovered = request.IsInsuranceCovered,
            UsageCount = 0,
            Description = request.Description?.Trim() ?? string.Empty,
            IsActive = request.IsActive
        };
        _services.Add(created);

        return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Success(
            $"Đã thêm dịch vụ mới {created.Code} — {created.Name}.",
            ToServiceItem(created)));
    }

    public Task<CatalogOperationResult<ClinicServiceItem>> ToggleServiceStatusAsync(
        int serviceId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        var existing = _services.FirstOrDefault(s => s.ServiceId == serviceId);
        if (existing is null)
        {
            return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Failure("Không tìm thấy dịch vụ."));
        }

        existing.IsActive = !existing.IsActive;
        var label = existing.IsActive ? "mở áp dụng lại" : "ngưng áp dụng";
        return Task.FromResult(CatalogOperationResult<ClinicServiceItem>.Success(
            $"Đã {label} dịch vụ {existing.Code} — {existing.Name}.",
            ToServiceItem(existing)));
    }

    #endregion

    #region Medicines & Inventory

    public Task<IReadOnlyList<MedicineInventoryItem>> GetMedicinesAsync(
        MedicineCatalogQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        IEnumerable<MedicineRecord> filtered = _medicines;
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            filtered = filtered.Where(m =>
                m.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                || m.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || m.ActiveIngredient.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.UnitFilter) && !string.Equals(query.UnitFilter, "Tất cả", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(m => string.Equals(m.Unit, query.UnitFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (query.IsInsuranceCoveredFilter.HasValue)
        {
            filtered = filtered.Where(m => m.IsInsuranceCovered == query.IsInsuranceCoveredFilter.Value);
        }

        if (query.IsActiveFilter.HasValue)
        {
            filtered = filtered.Where(m => m.IsActive == query.IsActiveFilter.Value);
        }

        filtered = query.StockFilter switch
        {
            MedicineStockFilter.LowOrOut => filtered.Where(m => m.StockQuantity <= m.LowStockThreshold),
            MedicineStockFilter.OutOfStock => filtered.Where(m => m.StockQuantity <= 0),
            MedicineStockFilter.InStock => filtered.Where(m => m.StockQuantity > m.LowStockThreshold),
            _ => filtered
        };

        IReadOnlyList<MedicineInventoryItem> result = filtered
            .OrderByDescending(m => m.IsActive)
            .ThenBy(m => m.StockQuantity <= m.LowStockThreshold ? 0 : 1)
            .ThenBy(m => m.MedicineId)
            .Select(ToMedicineItem)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<string>> GetMedicineUnitsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        IReadOnlyList<string> units = _medicines
            .Select(m => m.Unit)
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(u => u, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Task.FromResult(units);
    }

    public Task<MedicineOverviewStats> GetMedicineStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        var active = _medicines.Where(m => m.IsActive).ToList();
        return Task.FromResult(new MedicineOverviewStats(
            TotalCount: _medicines.Count,
            ActiveCount: active.Count,
            LowStockCount: active.Count(m => m.StockQuantity > 0 && m.StockQuantity <= m.LowStockThreshold),
            OutOfStockCount: active.Count(m => m.StockQuantity <= 0),
            TotalInventoryValue: active.Sum(m => m.Price * m.StockQuantity)));
    }

    public Task<CatalogOperationResult<MedicineInventoryItem>> SaveMedicineAsync(
        MedicineSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        var name = request.Name?.Trim() ?? string.Empty;
        var activeIngredient = request.ActiveIngredient?.Trim() ?? string.Empty;
        var unit = request.Unit?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Vui lòng nhập tên thuốc."));
        }

        if (string.IsNullOrWhiteSpace(unit))
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Vui lòng chọn hoặc nhập đơn vị tính."));
        }

        if (request.Price < 0)
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Đơn giá thuốc không được là số âm."));
        }

        if (request.LowStockThreshold < 0)
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Ngưỡng cảnh báo tồn kho không được âm."));
        }

        var duplicate = _medicines.Any(m =>
            string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)
            && (!request.MedicineId.HasValue || m.MedicineId != request.MedicineId.Value));

        if (duplicate)
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure($"Thuốc \"{name}\" đã có trong danh mục."));
        }

        if (request.MedicineId.HasValue)
        {
            var existing = _medicines.FirstOrDefault(m => m.MedicineId == request.MedicineId.Value);
            if (existing is null)
            {
                return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Không tìm thấy thuốc cần cập nhật."));
            }

            existing.Name = name;
            existing.ActiveIngredient = activeIngredient;
            existing.Unit = unit;
            existing.Price = request.Price;
            existing.LowStockThreshold = request.LowStockThreshold;
            existing.IsInsuranceCovered = request.IsInsuranceCovered;
            existing.IsActive = request.IsActive;

            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Success(
                $"Đã cập nhật thông tin thuốc {existing.Code} — {existing.Name}.",
                ToMedicineItem(existing)));
        }

        if (request.InitialStockQuantity < 0)
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Số lượng tồn ban đầu không được âm."));
        }

        var newId = _nextMedicineId++;
        var now = DateTime.Now;
        var history = new List<StockEntryRecord>();
        if (request.InitialStockQuantity > 0)
        {
            history.Add(new StockEntryRecord(
                _nextStockEntryId++,
                newId,
                request.InitialStockQuantity,
                now,
                "Khởi tạo tồn kho ban đầu"));
        }

        var created = new MedicineRecord
        {
            MedicineId = newId,
            Code = $"TH{newId:D2}",
            Name = name,
            ActiveIngredient = activeIngredient,
            Unit = unit,
            Price = request.Price,
            StockQuantity = request.InitialStockQuantity,
            LowStockThreshold = request.LowStockThreshold,
            IsInsuranceCovered = request.IsInsuranceCovered,
            IsActive = request.IsActive,
            LastRestockedAt = request.InitialStockQuantity > 0 ? now : null,
            StockHistory = history
        };
        _medicines.Add(created);

        return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Success(
            $"Đã thêm thuốc mới {created.Code} — {created.Name} (tồn ban đầu: {created.StockQuantity} {created.Unit}).",
            ToMedicineItem(created)));
    }

    public Task<CatalogOperationResult<MedicineInventoryItem>> ToggleMedicineStatusAsync(
        int medicineId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        var existing = _medicines.FirstOrDefault(m => m.MedicineId == medicineId);
        if (existing is null)
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Không tìm thấy thuốc."));
        }

        existing.IsActive = !existing.IsActive;
        var label = existing.IsActive ? "kích hoạt lại" : "ngưng sử dụng";
        return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Success(
            $"Đã {label} thuốc {existing.Code} — {existing.Name}.",
            ToMedicineItem(existing)));
    }

    public Task<CatalogOperationResult<MedicineInventoryItem>> AddStockEntryAsync(
        StockInRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService?.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        if (request.Quantity <= 0)
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Số lượng nhập kho phải lớn hơn 0."));
        }

        var existing = _medicines.FirstOrDefault(m => m.MedicineId == request.MedicineId);
        if (existing is null)
        {
            return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Failure("Không tìm thấy thuốc cần nhập kho."));
        }

        existing.StockQuantity += request.Quantity;
        existing.LastRestockedAt = request.ReceivedAt;
        existing.StockHistory.Insert(0, new StockEntryRecord(
            _nextStockEntryId++,
            existing.MedicineId,
            request.Quantity,
            request.ReceivedAt,
            string.IsNullOrWhiteSpace(request.Note) ? "Nhập kho bổ sung" : request.Note.Trim()));

        return Task.FromResult(CatalogOperationResult<MedicineInventoryItem>.Success(
            $"Đã nhập thêm +{request.Quantity:N0} {existing.Unit} {existing.Name}. Tồn hiện tại: {existing.StockQuantity:N0} {existing.Unit}.",
            ToMedicineItem(existing)));
    }

    #endregion

    private static SpecialtyItem ToSpecialtyItem(SpecialtyRecord s) => new(
        s.SpecialtyId,
        s.Code,
        s.Name,
        s.ConsultationFee,
        s.LeadDoctorName,
        s.DoctorCount,
        s.VisitCount,
        s.Description,
        s.IsActive);

    private static ClinicServiceItem ToServiceItem(ServiceRecord s) => new(
        s.ServiceId,
        s.Code,
        s.Name,
        s.Category,
        s.Price,
        s.IsInsuranceCovered,
        s.UsageCount,
        s.Description,
        s.IsActive);

    private static MedicineInventoryItem ToMedicineItem(MedicineRecord m) => new(
        m.MedicineId,
        m.Code,
        m.Name,
        m.ActiveIngredient,
        m.Unit,
        m.Price,
        m.StockQuantity,
        m.LowStockThreshold,
        m.IsInsuranceCovered,
        m.IsActive,
        m.LastRestockedAt,
        m.StockHistory.ToList());

    private static List<SpecialtyRecord> CreateSeedSpecialties() =>
    [
        new()
        {
            SpecialtyId = 1,
            Code = "CK01",
            Name = "Nội tổng quát",
            ConsultationFee = 150_000m,
            LeadDoctorName = "BS. Nguyễn Văn An",
            DoctorCount = 4,
            VisitCount = 128,
            Description = "Khám, tầm soát và điều trị các bệnh lý nội khoa tổng quát, tiêu hóa, hô hấp và chuyển hóa.",
            IsActive = true
        },
        new()
        {
            SpecialtyId = 2,
            Code = "CK02",
            Name = "Tai Mũi Họng",
            ConsultationFee = 180_000m,
            LeadDoctorName = "BS. Lê Thị Mai",
            DoctorCount = 3,
            VisitCount = 94,
            Description = "Nội soi chẩn đoán và điều trị viêm xoang, viêm tai giữa, viêm amidan và các bệnh lý vùng họng thanh quản.",
            IsActive = true
        },
        new()
        {
            SpecialtyId = 3,
            Code = "CK03",
            Name = "Tim mạch",
            ConsultationFee = 220_000m,
            LeadDoctorName = "BS. Lê Quốc Khánh",
            DoctorCount = 2,
            VisitCount = 67,
            Description = "Theo dõi tăng huyết áp, rối loạn nhịp tim, bệnh mạch vành và đọc kết quả điện tâm đồ (ECG).",
            IsActive = true
        },
        new()
        {
            SpecialtyId = 4,
            Code = "CK04",
            Name = "Nhi khoa",
            ConsultationFee = 160_000m,
            LeadDoctorName = "BS. Trần Minh Châu",
            DoctorCount = 3,
            VisitCount = 85,
            Description = "Khám dinh dưỡng, hô hấp, tiêm chủng tư vấn và theo dõi phát triển cho trẻ em từ 0–15 tuổi.",
            IsActive = true
        },
        new()
        {
            SpecialtyId = 5,
            Code = "CK05",
            Name = "Mắt",
            ConsultationFee = 170_000m,
            LeadDoctorName = "BS. Võ Hoàng Nam",
            DoctorCount = 2,
            VisitCount = 52,
            Description = "Đo khúc xạ, tầm soát đục thủy tinh thể, khô mắt và điều trị viêm kết mạc ngoại trú.",
            IsActive = true
        },
        new()
        {
            SpecialtyId = 6,
            Code = "CK06",
            Name = "Răng - Hàm - Mặt",
            ConsultationFee = 200_000m,
            LeadDoctorName = "BS. Phạm Thu Trang",
            DoctorCount = 2,
            VisitCount = 41,
            Description = "Khám nha khoa tổng quát, lấy cao răng, trám răng thẩm mỹ và điều trị nha chu.",
            IsActive = true
        },
        new()
        {
            SpecialtyId = 7,
            Code = "CK07",
            Name = "Chỉnh hình - Cơ xương khớp",
            ConsultationFee = 210_000m,
            LeadDoctorName = "Chưa phân công",
            DoctorCount = 0,
            VisitCount = 0,
            Description = "Chuyên khoa dự kiến mở rộng cho thủ thuật bó bột và phục hồi chức năng vận động.",
            IsActive = false
        }
    ];

    private static List<ServiceRecord> CreateSeedServices() =>
    [
        new()
        {
            ServiceId = 1,
            Code = "DV01",
            Name = "Xét nghiệm công thức máu tổng quát (CBC)",
            Category = "Xét nghiệm",
            Price = 120_000m,
            IsInsuranceCovered = true,
            UsageCount = 142,
            Description = "Phân tích 18 chỉ số huyết học cơ bản hỗ trợ đánh giá nhiễm trùng, thiếu máu.",
            IsActive = true
        },
        new()
        {
            ServiceId = 2,
            Code = "DV02",
            Name = "Siêu âm ổ bụng tổng quát",
            Category = "Chẩn đoán hình ảnh",
            Price = 180_000m,
            IsInsuranceCovered = true,
            UsageCount = 96,
            Description = "Siêu âm gan, mật, tụy, lách, thận và bàng quang bằng đầu dò đa tần.",
            IsActive = true
        },
        new()
        {
            ServiceId = 3,
            Code = "DV03",
            Name = "Đo điện tâm đồ (ECG 12 chuyển đạo)",
            Category = "Chẩn đoán hình ảnh",
            Price = 100_000m,
            IsInsuranceCovered = true,
            UsageCount = 74,
            Description = "Ghi hoạt động điện học của tim để phát hiện rối loạn nhịp và thiếu máu cơ tim.",
            IsActive = true
        },
        new()
        {
            ServiceId = 4,
            Code = "DV04",
            Name = "Chụp X-quang ngực thẳng kỹ thuật số",
            Category = "Chẩn đoán hình ảnh",
            Price = 150_000m,
            IsInsuranceCovered = true,
            UsageCount = 61,
            Description = "Đánh giá nhu mô phổi, bóng tim và khung xương lồng ngực.",
            IsActive = true
        },
        new()
        {
            ServiceId = 5,
            Code = "DV05",
            Name = "Nội soi Tai - Mũi - Họng ống cứng",
            Category = "Khám chuyên sâu",
            Price = 220_000m,
            IsInsuranceCovered = true,
            UsageCount = 88,
            Description = "Nội soi phóng đại quan sát hốc mũi, vòm họng và màng nhĩ có lưu hình ảnh.",
            IsActive = true
        },
        new()
        {
            ServiceId = 6,
            Code = "DV06",
            Name = "Cạo vôi răng & đánh bóng hai hàm",
            Category = "Thủ thuật",
            Price = 250_000m,
            IsInsuranceCovered = false,
            UsageCount = 53,
            Description = "Làm sạch mảng bám siêu âm và đánh bóng men răng định kỳ.",
            IsActive = true
        },
        new()
        {
            ServiceId = 7,
            Code = "DV07",
            Name = "Đo khúc xạ & soi đáy mắt chuyên sâu",
            Category = "Khám chuyên sâu",
            Price = 160_000m,
            IsInsuranceCovered = false,
            UsageCount = 39,
            Description = "Đo độ cận/viễn/loạn thị tự động kết hợp đánh giá võng mạc.",
            IsActive = true
        },
        new()
        {
            ServiceId = 8,
            Code = "DV08",
            Name = "Test nhanh cúm A/B (mẫu dịch tỵ hầu)",
            Category = "Xét nghiệm",
            Price = 190_000m,
            IsInsuranceCovered = false,
            UsageCount = 18,
            Description = "Sàng lọc nhanh kháng nguyên virus cúm A/B trả kết quả sau 15 phút.",
            IsActive = false
        }
    ];

    private static List<MedicineRecord> CreateSeedMedicines(out int nextEntryId)
    {
        var today = DateTime.Today;
        var entryId = 1;

        var list = new List<MedicineRecord>
        {
            new()
            {
                MedicineId = 1,
                Code = "TH01",
                Name = "Paracetamol 500mg (Hapacol)",
                ActiveIngredient = "Paracetamol 500mg",
                Unit = "Viên",
                Price = 1_500m,
                StockQuantity = 420,
                LowStockThreshold = 50,
                IsInsuranceCovered = true,
                IsActive = true,
                LastRestockedAt = today.AddDays(-5).AddHours(9),
                StockHistory =
                [
                    new(entryId++, 1, 300, today.AddDays(-5).AddHours(9), "Nhập lô tháng 12 — NCC Dược Hậu Giang"),
                    new(entryId++, 1, 200, today.AddDays(-24).AddHours(14), "Nhập bổ sung kho lẻ")
                ]
            },
            new()
            {
                MedicineId = 2,
                Code = "TH02",
                Name = "Augmentin 625mg",
                ActiveIngredient = "Amoxicillin 500mg + Clavulanic acid 125mg",
                Unit = "Viên",
                Price = 18_000m,
                StockQuantity = 18,
                LowStockThreshold = 30,
                IsInsuranceCovered = true,
                IsActive = true,
                LastRestockedAt = today.AddDays(-18).AddHours(10),
                StockHistory =
                [
                    new(entryId++, 2, 140, today.AddDays(-18).AddHours(10), "Nhập lô kháng sinh định kỳ")
                ]
            },
            new()
            {
                MedicineId = 3,
                Code = "TH03",
                Name = "Omeprazole 20mg (Losec MUPS)",
                ActiveIngredient = "Omeprazole 20mg",
                Unit = "Viên",
                Price = 6_500m,
                StockQuantity = 185,
                LowStockThreshold = 40,
                IsInsuranceCovered = true,
                IsActive = true,
                LastRestockedAt = today.AddDays(-8).AddHours(11),
                StockHistory =
                [
                    new(entryId++, 3, 250, today.AddDays(-8).AddHours(11), "Nhập kho thuốc tiêu hóa")
                ]
            },
            new()
            {
                MedicineId = 4,
                Code = "TH04",
                Name = "Cetirizine 10mg",
                ActiveIngredient = "Cetirizine dihydrochloride 10mg",
                Unit = "Viên",
                Price = 2_500m,
                StockQuantity = 0,
                LowStockThreshold = 30,
                IsInsuranceCovered = true,
                IsActive = true,
                LastRestockedAt = today.AddDays(-32).AddHours(15),
                StockHistory =
                [
                    new(entryId++, 4, 100, today.AddDays(-32).AddHours(15), "Nhập kho kháng histamin")
                ]
            },
            new()
            {
                MedicineId = 5,
                Code = "TH05",
                Name = "Amlodipine 5mg (Amlor)",
                ActiveIngredient = "Amlodipine besylate 5mg",
                Unit = "Viên",
                Price = 8_000m,
                StockQuantity = 160,
                LowStockThreshold = 40,
                IsInsuranceCovered = true,
                IsActive = true,
                LastRestockedAt = today.AddDays(-6).AddHours(8),
                StockHistory =
                [
                    new(entryId++, 5, 200, today.AddDays(-6).AddHours(8), "Nhập lô tim mạch tháng 12")
                ]
            },
            new()
            {
                MedicineId = 6,
                Code = "TH06",
                Name = "Nước nhỏ mắt Sanlein 0.1% (5ml)",
                ActiveIngredient = "Sodium hyaluronate 0.1%",
                Unit = "Chai",
                Price = 78_000m,
                StockQuantity = 9,
                LowStockThreshold = 15,
                IsInsuranceCovered = false,
                IsActive = true,
                LastRestockedAt = today.AddDays(-14).AddHours(16),
                StockHistory =
                [
                    new(entryId++, 6, 25, today.AddDays(-14).AddHours(16), "Nhập bổ sung khoa Mắt")
                ]
            },
            new()
            {
                MedicineId = 7,
                Code = "TH07",
                Name = "Otrivin 0.1% xịt mũi (10ml)",
                ActiveIngredient = "Xylometazoline hydrochloride 0.1%",
                Unit = "Chai",
                Price = 62_000m,
                StockQuantity = 44,
                LowStockThreshold = 15,
                IsInsuranceCovered = false,
                IsActive = true,
                LastRestockedAt = today.AddDays(-10).AddHours(9),
                StockHistory =
                [
                    new(entryId++, 7, 50, today.AddDays(-10).AddHours(9), "Nhập kho khoa Tai Mũi Họng")
                ]
            },
            new()
            {
                MedicineId = 8,
                Code = "TH08",
                Name = "Siro ho Prospan 100ml",
                ActiveIngredient = "Cao khô lá thường xuân",
                Unit = "Hộp",
                Price = 95_000m,
                StockQuantity = 12,
                LowStockThreshold = 15,
                IsInsuranceCovered = false,
                IsActive = true,
                LastRestockedAt = today.AddDays(-12).AddHours(10),
                StockHistory =
                [
                    new(entryId++, 8, 30, today.AddDays(-12).AddHours(10), "Nhập kho khoa Nhi")
                ]
            },
            new()
            {
                MedicineId = 9,
                Code = "TH09",
                Name = "Alpha Choay 21 microkatal",
                ActiveIngredient = "Chymotrypsin 21 microkatal",
                Unit = "Viên",
                Price = 3_200m,
                StockQuantity = 60,
                LowStockThreshold = 20,
                IsInsuranceCovered = false,
                IsActive = false,
                LastRestockedAt = today.AddDays(-45).AddHours(11),
                StockHistory =
                [
                    new(entryId++, 9, 100, today.AddDays(-45).AddHours(11), "Lô cũ trước khi tạm ngưng")
                ]
            }
        };

        nextEntryId = entryId;
        return list;
    }

    private sealed class SpecialtyRecord
    {
        public int SpecialtyId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public decimal ConsultationFee { get; set; }
        public string LeadDoctorName { get; set; } = string.Empty;
        public int DoctorCount { get; set; }
        public int VisitCount { get; set; }
        public string Description { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
    }

    private sealed class ServiceRecord
    {
        public int ServiceId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public bool IsInsuranceCovered { get; set; }
        public int UsageCount { get; set; }
        public string Description { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
    }

    private sealed class MedicineRecord
    {
        public int MedicineId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ActiveIngredient { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public int StockQuantity { get; set; }
        public int LowStockThreshold { get; set; } = 30;
        public bool IsInsuranceCovered { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime? LastRestockedAt { get; set; }
        public List<StockEntryRecord> StockHistory { get; set; } = [];
    }
}
