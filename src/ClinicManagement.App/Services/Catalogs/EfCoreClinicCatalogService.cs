using System.Data;
using ClinicManagement.App.Data;
using ClinicManagement.App.Models;
using ClinicManagement.App.Services.Authorization;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.App.Services.Catalogs;

public sealed class EfCoreClinicCatalogService : IClinicCatalogService
{
    private const int StockHistoryLimit = 10;
    private const string AllFilterLabel = "Tất cả";

    private readonly Func<ClinicDbContext> _dbContextFactory;
    private readonly IAuthorizationService _authorizationService;

    public EfCoreClinicCatalogService(
        Func<ClinicDbContext> dbContextFactory,
        IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(dbContextFactory);
        ArgumentNullException.ThrowIfNull(authorizationService);
        _dbContextFactory = dbContextFactory;
        _authorizationService = authorizationService;
    }

    public bool IsMockDataSource => false;

    #region Specialties

    public async Task<IReadOnlyList<SpecialtyItem>> GetSpecialtiesAsync(
        SpecialtyQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewSpecialties);

        await using var db = _dbContextFactory();

        var source = db.Specialties.AsNoTracking();
        if (query.IsActiveFilter.HasValue)
        {
            source = source.Where(s => s.IsActive == query.IsActiveFilter.Value);
        }

        var items = await ProjectSpecialties(db, source.OrderByDescending(s => s.IsActive).ThenBy(s => s.SpecialtyId))
            .ToListAsync(cancellationToken);

        // Code (CKxx) is not a DB column, so the keyword filter runs in memory — catalog tables are small.
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            items = items.Where(s =>
                    s.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.LeadDoctorName.Contains(term, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return items;
    }

    public async Task<SpecialtyOverviewStats> GetSpecialtyStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewSpecialties);

        await using var db = _dbContextFactory();

        var total = await db.Specialties.AsNoTracking().CountAsync(cancellationToken);
        var activeFees = await db.Specialties.AsNoTracking()
            .Where(s => s.IsActive)
            .Select(s => s.ConsultationFee)
            .ToListAsync(cancellationToken);
        var totalDoctors = await db.Doctors.AsNoTracking().CountAsync(cancellationToken);

        var avgFee = activeFees.Count > 0 ? Math.Round(activeFees.Average(), 0) : 0m;
        return new SpecialtyOverviewStats(
            TotalCount: total,
            ActiveCount: activeFees.Count,
            InactiveCount: total - activeFees.Count,
            TotalDoctors: totalDoctors,
            AverageFee: avgFee);
    }

    public async Task<CatalogOperationResult<SpecialtyItem>> SaveSpecialtyAsync(
        SpecialtySaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageSpecialties);

        var name = request.Name?.Trim() ?? string.Empty;
        var leadDoctorName = request.LeadDoctorName?.Trim() ?? string.Empty;
        var description = request.Description?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(name))
        {
            return CatalogOperationResult<SpecialtyItem>.Failure("Vui lòng nhập tên chuyên khoa.");
        }

        if (request.ConsultationFee < 0)
        {
            return CatalogOperationResult<SpecialtyItem>.Failure("Phí khám không được là số âm.");
        }

        var lengthError = CheckLength(name, 100, "Tên chuyên khoa")
            ?? CheckLength(leadDoctorName, 100, "Tên bác sĩ phụ trách")
            ?? CheckLength(description, 500, "Mô tả");
        if (lengthError is not null)
        {
            return CatalogOperationResult<SpecialtyItem>.Failure(lengthError);
        }

        await using var db = _dbContextFactory();

        // SQL Server default collation is case-insensitive, so == matches the InMemory OrdinalIgnoreCase rule.
        var excludeId = request.SpecialtyId ?? 0;
        var duplicate = await db.Specialties.AsNoTracking()
            .AnyAsync(s => s.Name == name && s.SpecialtyId != excludeId, cancellationToken);
        if (duplicate)
        {
            return CatalogOperationResult<SpecialtyItem>.Failure($"Chuyên khoa \"{name}\" đã tồn tại trong danh mục.");
        }

        Specialty entity;
        bool isNew;
        if (request.SpecialtyId.HasValue)
        {
            var existing = await db.Specialties
                .FirstOrDefaultAsync(s => s.SpecialtyId == request.SpecialtyId.Value, cancellationToken);
            if (existing is null)
            {
                return CatalogOperationResult<SpecialtyItem>.Failure("Không tìm thấy chuyên khoa cần cập nhật.");
            }

            entity = existing;
            isNew = false;
        }
        else
        {
            entity = new Specialty();
            db.Specialties.Add(entity);
            isNew = true;
        }

        entity.Name = name;
        entity.ConsultationFee = request.ConsultationFee;
        entity.LeadDoctorName = leadDoctorName;
        entity.Description = description;
        entity.IsActive = request.IsActive;

        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadSpecialtyItemAsync(db, entity.SpecialtyId, cancellationToken);
        var message = isNew
            ? $"Đã thêm chuyên khoa mới {item.Code} — {item.Name}."
            : $"Đã cập nhật chuyên khoa {item.Code} — {item.Name}.";
        return CatalogOperationResult<SpecialtyItem>.Success(message, item);
    }

    public async Task<CatalogOperationResult<SpecialtyItem>> ToggleSpecialtyStatusAsync(
        int specialtyId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageSpecialties);

        await using var db = _dbContextFactory();

        var existing = await db.Specialties.FirstOrDefaultAsync(s => s.SpecialtyId == specialtyId, cancellationToken);
        if (existing is null)
        {
            return CatalogOperationResult<SpecialtyItem>.Failure("Không tìm thấy chuyên khoa.");
        }

        existing.IsActive = !existing.IsActive;
        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadSpecialtyItemAsync(db, specialtyId, cancellationToken);
        var stateLabel = item.IsActive ? "kích hoạt lại" : "ngưng sử dụng";
        return CatalogOperationResult<SpecialtyItem>.Success(
            $"Đã {stateLabel} chuyên khoa {item.Code} — {item.Name}.",
            item);
    }

    public async Task<CatalogOperationResult<bool>> DeleteSpecialtyAsync(
        int specialtyId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageSpecialties);

        await using var db = _dbContextFactory();

        var existing = await db.Specialties.FirstOrDefaultAsync(s => s.SpecialtyId == specialtyId, cancellationToken);
        if (existing is null)
        {
            return CatalogOperationResult<bool>.Failure("Không tìm thấy chuyên khoa.");
        }

        var doctorCount = await db.Doctors.CountAsync(d => d.SpecialtyId == specialtyId, cancellationToken);
        var visitCount = await db.Visits.CountAsync(v => v.Appointment.Doctor.SpecialtyId == specialtyId, cancellationToken);
        if (doctorCount > 0 || visitCount > 0)
        {
            return CatalogOperationResult<bool>.Failure(
                $"Không thể xóa chuyên khoa \"{existing.Name}\" vì đã có {doctorCount} bác sĩ / {visitCount} lượt khám liên kết (SPC-04). Hãy dùng nút Ngưng sử dụng.");
        }

        var code = FormatSpecialtyCode(existing.SpecialtyId);
        db.Specialties.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);

        return CatalogOperationResult<bool>.Success($"Đã xóa chuyên khoa {code} — {existing.Name}.", true);
    }

    #endregion

    #region Services

    public async Task<IReadOnlyList<ClinicServiceItem>> GetServicesAsync(
        ClinicServiceQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();

        var source = db.Services.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Category)
            && !string.Equals(query.Category, AllFilterLabel, StringComparison.OrdinalIgnoreCase))
        {
            var category = query.Category.Trim();
            source = source.Where(s => s.Category == category);
        }

        if (query.IsInsuranceCoveredFilter.HasValue)
        {
            source = source.Where(s => s.IsInsuranceCovered == query.IsInsuranceCoveredFilter.Value);
        }

        if (query.IsActiveFilter.HasValue)
        {
            source = source.Where(s => s.IsActive == query.IsActiveFilter.Value);
        }

        var items = await ProjectServices(db, source.OrderByDescending(s => s.IsActive).ThenBy(s => s.ServiceId))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            items = items.Where(s =>
                    s.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || s.Category.Contains(term, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return items;
    }

    public async Task<IReadOnlyList<string>> GetServiceCategoriesAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();

        return await db.Services.AsNoTracking()
            .Where(s => s.Category != string.Empty)
            .Select(s => s.Category)
            .Distinct()
            .OrderBy(c => c)
            .ToListAsync(cancellationToken);
    }

    public async Task<ClinicServiceOverviewStats> GetServiceStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();

        var total = await db.Services.AsNoTracking().CountAsync(cancellationToken);
        var active = await db.Services.AsNoTracking()
            .Where(s => s.IsActive)
            .Select(s => new { s.Price, s.IsInsuranceCovered })
            .ToListAsync(cancellationToken);

        var avgPrice = active.Count > 0 ? Math.Round(active.Average(s => s.Price), 0) : 0m;
        return new ClinicServiceOverviewStats(
            TotalCount: total,
            ActiveCount: active.Count,
            InsuranceCoveredCount: active.Count(s => s.IsInsuranceCovered),
            AveragePrice: avgPrice);
    }

    public async Task<CatalogOperationResult<ClinicServiceItem>> SaveServiceAsync(
        ClinicServiceSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        var name = request.Name?.Trim() ?? string.Empty;
        var category = request.Category?.Trim() ?? string.Empty;
        var description = request.Description?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(name))
        {
            return CatalogOperationResult<ClinicServiceItem>.Failure("Vui lòng nhập tên dịch vụ.");
        }

        if (string.IsNullOrWhiteSpace(category))
        {
            return CatalogOperationResult<ClinicServiceItem>.Failure("Vui lòng chọn hoặc nhập nhóm phân loại dịch vụ.");
        }

        if (request.Price < 0)
        {
            return CatalogOperationResult<ClinicServiceItem>.Failure("Đơn giá dịch vụ không được là số âm.");
        }

        var lengthError = CheckLength(name, 100, "Tên dịch vụ")
            ?? CheckLength(category, 50, "Nhóm phân loại")
            ?? CheckLength(description, 500, "Mô tả");
        if (lengthError is not null)
        {
            return CatalogOperationResult<ClinicServiceItem>.Failure(lengthError);
        }

        await using var db = _dbContextFactory();

        var excludeId = request.ServiceId ?? 0;
        var duplicate = await db.Services.AsNoTracking()
            .AnyAsync(s => s.Name == name && s.ServiceId != excludeId, cancellationToken);
        if (duplicate)
        {
            return CatalogOperationResult<ClinicServiceItem>.Failure($"Dịch vụ \"{name}\" đã tồn tại trong danh mục.");
        }

        Service entity;
        bool isNew;
        if (request.ServiceId.HasValue)
        {
            var existing = await db.Services
                .FirstOrDefaultAsync(s => s.ServiceId == request.ServiceId.Value, cancellationToken);
            if (existing is null)
            {
                return CatalogOperationResult<ClinicServiceItem>.Failure("Không tìm thấy dịch vụ cần cập nhật.");
            }

            entity = existing;
            isNew = false;
        }
        else
        {
            entity = new Service();
            db.Services.Add(entity);
            isNew = true;
        }

        entity.Name = name;
        entity.Category = category;
        entity.Price = request.Price;
        entity.IsInsuranceCovered = request.IsInsuranceCovered;
        entity.Description = description;
        entity.IsActive = request.IsActive;

        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadServiceItemAsync(db, entity.ServiceId, cancellationToken);
        var message = isNew
            ? $"Đã thêm dịch vụ mới {item.Code} — {item.Name}."
            : $"Đã cập nhật dịch vụ {item.Code} — {item.Name}.";
        return CatalogOperationResult<ClinicServiceItem>.Success(message, item);
    }

    public async Task<CatalogOperationResult<ClinicServiceItem>> ToggleServiceStatusAsync(
        int serviceId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        await using var db = _dbContextFactory();

        var existing = await db.Services.FirstOrDefaultAsync(s => s.ServiceId == serviceId, cancellationToken);
        if (existing is null)
        {
            return CatalogOperationResult<ClinicServiceItem>.Failure("Không tìm thấy dịch vụ.");
        }

        existing.IsActive = !existing.IsActive;
        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadServiceItemAsync(db, serviceId, cancellationToken);
        var label = item.IsActive ? "mở áp dụng lại" : "ngưng áp dụng";
        return CatalogOperationResult<ClinicServiceItem>.Success(
            $"Đã {label} dịch vụ {item.Code} — {item.Name}.",
            item);
    }

    #endregion

    #region Medicines & Inventory

    public async Task<IReadOnlyList<MedicineInventoryItem>> GetMedicinesAsync(
        MedicineCatalogQuery query,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();

        var source = db.Medicines.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.UnitFilter)
            && !string.Equals(query.UnitFilter, AllFilterLabel, StringComparison.OrdinalIgnoreCase))
        {
            var unit = query.UnitFilter.Trim();
            source = source.Where(m => m.Unit == unit);
        }

        if (query.IsInsuranceCoveredFilter.HasValue)
        {
            source = source.Where(m => m.IsInsuranceCovered == query.IsInsuranceCoveredFilter.Value);
        }

        if (query.IsActiveFilter.HasValue)
        {
            source = source.Where(m => m.IsActive == query.IsActiveFilter.Value);
        }

        source = query.StockFilter switch
        {
            MedicineStockFilter.LowOrOut => source.Where(m => m.StockQuantity <= m.LowStockThreshold),
            MedicineStockFilter.OutOfStock => source.Where(m => m.StockQuantity <= 0),
            MedicineStockFilter.InStock => source.Where(m => m.StockQuantity > m.LowStockThreshold),
            _ => source
        };

        var ordered = source
            .OrderByDescending(m => m.IsActive)
            .ThenBy(m => m.StockQuantity <= m.LowStockThreshold ? 0 : 1)
            .ThenBy(m => m.MedicineId);

        var items = await ProjectMedicines(ordered).ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            items = items.Where(m =>
                    m.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || m.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || m.ActiveIngredient.Contains(term, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return items;
    }

    public async Task<IReadOnlyList<string>> GetMedicineUnitsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();

        return await db.Medicines.AsNoTracking()
            .Where(m => m.Unit != string.Empty)
            .Select(m => m.Unit)
            .Distinct()
            .OrderBy(u => u)
            .ToListAsync(cancellationToken);
    }

    public async Task<MedicineOverviewStats> GetMedicineStatsAsync(CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ViewCatalogAndInventory);

        await using var db = _dbContextFactory();

        var total = await db.Medicines.AsNoTracking().CountAsync(cancellationToken);
        var active = await db.Medicines.AsNoTracking()
            .Where(m => m.IsActive)
            .Select(m => new { m.Price, m.StockQuantity, m.LowStockThreshold })
            .ToListAsync(cancellationToken);

        return new MedicineOverviewStats(
            TotalCount: total,
            ActiveCount: active.Count,
            LowStockCount: active.Count(m => m.StockQuantity > 0 && m.StockQuantity <= m.LowStockThreshold),
            OutOfStockCount: active.Count(m => m.StockQuantity <= 0),
            TotalInventoryValue: active.Sum(m => m.Price * m.StockQuantity));
    }

    public async Task<CatalogOperationResult<MedicineInventoryItem>> SaveMedicineAsync(
        MedicineSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        var name = request.Name?.Trim() ?? string.Empty;
        var activeIngredient = request.ActiveIngredient?.Trim() ?? string.Empty;
        var unit = request.Unit?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(name))
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Vui lòng nhập tên thuốc.");
        }

        if (string.IsNullOrWhiteSpace(unit))
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Vui lòng chọn hoặc nhập đơn vị tính.");
        }

        if (request.Price < 0)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Đơn giá thuốc không được là số âm.");
        }

        if (request.LowStockThreshold < 0)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Ngưỡng cảnh báo tồn kho không được âm.");
        }

        var lengthError = CheckLength(name, 100, "Tên thuốc")
            ?? CheckLength(activeIngredient, 100, "Hoạt chất")
            ?? CheckLength(unit, 20, "Đơn vị tính");
        if (lengthError is not null)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure(lengthError);
        }

        if (!request.MedicineId.HasValue && request.InitialStockQuantity < 0)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Số lượng tồn ban đầu không được âm.");
        }

        await using var db = _dbContextFactory();

        var excludeId = request.MedicineId ?? 0;
        var duplicate = await db.Medicines.AsNoTracking()
            .AnyAsync(m => m.Name == name && m.MedicineId != excludeId, cancellationToken);
        if (duplicate)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure($"Thuốc \"{name}\" đã có trong danh mục.");
        }

        if (request.MedicineId.HasValue)
        {
            var existing = await db.Medicines
                .FirstOrDefaultAsync(m => m.MedicineId == request.MedicineId.Value, cancellationToken);
            if (existing is null)
            {
                return CatalogOperationResult<MedicineInventoryItem>.Failure("Không tìm thấy thuốc cần cập nhật.");
            }

            // StockQuantity is intentionally not editable here — stock only changes via AddStockEntryAsync / prescriptions.
            existing.Name = name;
            existing.ActiveIngredient = activeIngredient;
            existing.Unit = unit;
            existing.Price = request.Price;
            existing.LowStockThreshold = request.LowStockThreshold;
            existing.IsInsuranceCovered = request.IsInsuranceCovered;
            existing.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);

            var updated = await LoadMedicineItemAsync(db, existing.MedicineId, cancellationToken);
            return CatalogOperationResult<MedicineInventoryItem>.Success(
                $"Đã cập nhật thông tin thuốc {updated.Code} — {updated.Name}.",
                updated);
        }

        var now = DateTime.Now;
        var created = new Medicine
        {
            Name = name,
            ActiveIngredient = activeIngredient,
            Unit = unit,
            Price = request.Price,
            StockQuantity = request.InitialStockQuantity,
            LowStockThreshold = request.LowStockThreshold,
            IsInsuranceCovered = request.IsInsuranceCovered,
            IsActive = request.IsActive,
            LastRestockedAt = request.InitialStockQuantity > 0 ? now : null
        };

        if (request.InitialStockQuantity > 0)
        {
            // Inserted together with the medicine in one SaveChanges (EF wraps it in a single transaction).
            created.StockEntries.Add(new StockEntry
            {
                Quantity = request.InitialStockQuantity,
                ReceivedAt = now,
                Note = "Khởi tạo tồn kho ban đầu"
            });
        }

        db.Medicines.Add(created);
        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadMedicineItemAsync(db, created.MedicineId, cancellationToken);
        return CatalogOperationResult<MedicineInventoryItem>.Success(
            $"Đã thêm thuốc mới {item.Code} — {item.Name} (tồn ban đầu: {item.StockQuantity} {item.Unit}).",
            item);
    }

    public async Task<CatalogOperationResult<MedicineInventoryItem>> ToggleMedicineStatusAsync(
        int medicineId,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        await using var db = _dbContextFactory();

        var existing = await db.Medicines.FirstOrDefaultAsync(m => m.MedicineId == medicineId, cancellationToken);
        if (existing is null)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Không tìm thấy thuốc.");
        }

        existing.IsActive = !existing.IsActive;
        await db.SaveChangesAsync(cancellationToken);

        var item = await LoadMedicineItemAsync(db, medicineId, cancellationToken);
        var label = item.IsActive ? "kích hoạt lại" : "ngưng sử dụng";
        return CatalogOperationResult<MedicineInventoryItem>.Success(
            $"Đã {label} thuốc {item.Code} — {item.Name}.",
            item);
    }

    public async Task<CatalogOperationResult<MedicineInventoryItem>> AddStockEntryAsync(
        StockInRequest request,
        CancellationToken cancellationToken = default)
    {
        _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);

        if (request.Quantity <= 0)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Số lượng nhập kho phải lớn hơn 0.");
        }

        var note = string.IsNullOrWhiteSpace(request.Note) ? "Nhập kho bổ sung" : request.Note.Trim();
        var lengthError = CheckLength(note, 200, "Ghi chú");
        if (lengthError is not null)
        {
            return CatalogOperationResult<MedicineInventoryItem>.Failure(lengthError);
        }

        await using var db = _dbContextFactory();

        // Serializable isolation protects Medicine.StockQuantity against a concurrent stock-in / prescription (BR-05).
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var medicine = await db.Medicines.FirstOrDefaultAsync(m => m.MedicineId == request.MedicineId, cancellationToken);
        if (medicine is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return CatalogOperationResult<MedicineInventoryItem>.Failure("Không tìm thấy thuốc cần nhập kho.");
        }

        medicine.StockQuantity += request.Quantity;
        medicine.LastRestockedAt = request.ReceivedAt;
        db.StockEntries.Add(new StockEntry
        {
            MedicineId = medicine.MedicineId,
            Quantity = request.Quantity,
            ReceivedAt = request.ReceivedAt,
            Note = note
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var item = await LoadMedicineItemAsync(db, medicine.MedicineId, cancellationToken);
        return CatalogOperationResult<MedicineInventoryItem>.Success(
            $"Đã nhập thêm +{request.Quantity:N0} {item.Unit} {item.Name}. Tồn hiện tại: {item.StockQuantity:N0} {item.Unit}.",
            item);
    }

    #endregion

    #region Projections & helpers

    private static string FormatSpecialtyCode(int id) => $"CK{id:D2}";
    private static string FormatServiceCode(int id) => $"DV{id:D2}";
    private static string FormatMedicineCode(int id) => $"TH{id:D2}";

    private static string? CheckLength(string value, int maxLength, string label) =>
        value.Length > maxLength ? $"{label} không được vượt quá {maxLength} ký tự." : null;

    // Counts run as SQL subqueries; the Code formatting is client-evaluated in the final projection.
    private static IQueryable<SpecialtyItem> ProjectSpecialties(ClinicDbContext db, IQueryable<Specialty> source) =>
        source.Select(s => new SpecialtyItem(
            s.SpecialtyId,
            FormatSpecialtyCode(s.SpecialtyId),
            s.Name,
            s.ConsultationFee,
            s.LeadDoctorName,
            db.Doctors.Count(d => d.SpecialtyId == s.SpecialtyId),
            db.Visits.Count(v => v.Appointment.Doctor.SpecialtyId == s.SpecialtyId),
            s.Description,
            s.IsActive));

    private static IQueryable<ClinicServiceItem> ProjectServices(ClinicDbContext db, IQueryable<Service> source) =>
        source.Select(s => new ClinicServiceItem(
            s.ServiceId,
            FormatServiceCode(s.ServiceId),
            s.Name,
            s.Category,
            s.Price,
            s.IsInsuranceCovered,
            db.VisitServices.Count(vs => vs.ServiceId == s.ServiceId),
            s.Description,
            s.IsActive));

    private static IQueryable<MedicineInventoryItem> ProjectMedicines(IQueryable<Medicine> source) =>
        source.Select(m => new MedicineInventoryItem(
            m.MedicineId,
            FormatMedicineCode(m.MedicineId),
            m.Name,
            m.ActiveIngredient,
            m.Unit,
            m.Price,
            m.StockQuantity,
            m.LowStockThreshold,
            m.IsInsuranceCovered,
            m.IsActive,
            m.LastRestockedAt,
            m.StockEntries
                .OrderByDescending(e => e.ReceivedAt)
                .ThenByDescending(e => e.EntryId)
                .Take(StockHistoryLimit)
                .Select(e => new StockEntryRecord(e.EntryId, e.MedicineId, e.Quantity, e.ReceivedAt, e.Note))
                .ToList()));

    private static Task<SpecialtyItem> LoadSpecialtyItemAsync(ClinicDbContext db, int id, CancellationToken ct) =>
        ProjectSpecialties(db, db.Specialties.AsNoTracking().Where(s => s.SpecialtyId == id)).FirstAsync(ct);

    private static Task<ClinicServiceItem> LoadServiceItemAsync(ClinicDbContext db, int id, CancellationToken ct) =>
        ProjectServices(db, db.Services.AsNoTracking().Where(s => s.ServiceId == id)).FirstAsync(ct);

    private static Task<MedicineInventoryItem> LoadMedicineItemAsync(ClinicDbContext db, int id, CancellationToken ct) =>
        ProjectMedicines(db.Medicines.AsNoTracking().Where(m => m.MedicineId == id)).FirstAsync(ct);

    #endregion
}
