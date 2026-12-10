using CommunityToolkit.Mvvm.ComponentModel;

namespace ClinicManagement.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly Func<NavigationItem, object> _resolveContent;
    private NavigationItem? _selectedItem;
    private object? _currentViewModel;

    public MainViewModel() : this(null, string.Empty) { }

    public MainViewModel(ShellRole? role, string displayName, Func<NavigationItem, object>? resolveContent = null)
    {
        Role = role;
        DisplayName = displayName;
        var words = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Initials = (words.Length switch
        {
            0 => string.Empty,
            1 => words[0][0].ToString(),
            _ => $"{words[0][0]}{words[^1][0]}"
        }).ToUpperInvariant();
        _resolveContent = resolveContent ?? (item => item);
        NavigationItems = role switch
        {
            ShellRole.Admin => [
                new("overview", "Tổng quan", "Overview"), new("shifts", "Xếp ca làm việc", "Shifts"),
                new("patients", "Bệnh nhân", "Patients"), new("staff", "Bác sĩ & Nhân viên", "Staff"),
                new("specialties", "Chuyên khoa", "Specialties"), new("medicines", "Thuốc & Tồn kho", "Medicines"),
                new("services", "Dịch vụ", "Services"), new("discounts", "Duyệt giảm giá", "Discounts"),
                new("income", "Báo cáo thu nhập", "Income"), new("accounts", "Tài khoản", "Accounts")],
            ShellRole.Receptionist => [
                new("appointments", "Đặt lịch hẹn", "Appointments"), new("patients", "Bệnh nhân", "ReceptionPatients"),
                new("invoices", "Hóa đơn & Thanh toán", "Invoices"), new("doctor-schedule", "Lịch làm việc bác sĩ", "Shifts")],
            ShellRole.Doctor => [
                new("examination", "Khám bệnh & Kê đơn", "Examination"), new("availability", "Đăng ký lịch rảnh", "Availability"),
                new("my-shifts", "Lịch làm việc của tôi", "MyShifts")],
            _ => []
        };
        SelectedItem = NavigationItems.FirstOrDefault();
    }

    public ShellRole? Role { get; }
    public string DisplayName { get; }
    private string Initials { get; }
    public string AvatarInitials => Role == ShellRole.Admin ? Initials : string.Empty;
    public string RoleName => Role switch
    {
        ShellRole.Admin => "QUẢN TRỊ VIÊN",
        ShellRole.Doctor => "BÁC SĨ",
        ShellRole.Receptionist => "Lễ tân",
        _ => string.Empty
    };
    public string SectionTitle => Role == ShellRole.Admin ? "PHÂN HỆ ADMIN" : $"PHÂN HỆ {RoleName.ToUpperInvariant()}".TrimEnd();
    public IReadOnlyList<NavigationItem> NavigationItems { get; }
    public NavigationItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (value == null || !NavigationItems.Contains(value) || value == _selectedItem)
            {
                return;
            }

            var content = _resolveContent(value);
            SetProperty(ref _selectedItem, value);
            CurrentViewModel = content;
            OnPropertyChanged(nameof(CurrentPageTitle));
        }
    }

    public string CurrentPageTitle => SelectedItem?.Title ?? "Chưa đăng nhập";
    public object? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }
}
