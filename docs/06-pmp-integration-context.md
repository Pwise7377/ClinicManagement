# MEDCLINIC — Tài liệu Ngữ cảnh Tích hợp & Quy chuẩn Đồng bộ (Dành cho PMP)

> **Mục đích:** Cung cấp đầy đủ ngữ cảnh kỹ thuật, bộ quy chuẩn thiết kế giao diện WPF/MVVM đã được triển khai và bộ quy tắc nối **Backend ↔ Database ↔ UI** để **PMP** (và AI coding agent của PMP) có thể phát triển tiếp các module còn lại, cắm backend EF Core vào UI của **NTP** và **merge vào `main` không phát sinh conflict**.
>
> **Cập nhật tại:** `main` (sau PR #19 `feature/ui-dashboard`) + nhánh `feature/dashboard-backend` (commit `4d1c632`).
> **Lưu ý bảo mật:** Tài liệu này **không** chứa mật khẩu plaintext, connection string thật hay API key. Luôn đọc cấu hình cục bộ qua `appsettings.json` / `appsettings.Local.json` (đã `.gitignore`).

---

## 1. Bức tranh Hiện trạng Dự án & Ranh giới Tránh Merge Conflict

### 1.1. Công nghệ & Nguyên tắc nền tảng
- **Framework:** C# / `.NET 8` WPF (`net8.0-windows`), `Nullable=enable`, `ImplicitUsings=enable`.
- **MVVM:** `CommunityToolkit.Mvvm` (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`).
- **ORM / CSDL:** Entity Framework Core 8 + SQL Server (LocalDB khi dev), Code First (19 entities).
- **Solution:** `ClinicManagement.slnx` (1 project duy nhất: `src/ClinicManagement.App/ClinicManagement.App.csproj`).
- **Không cài thêm thư viện UI NuGet bên ngoài** (chart, icon, in ấn, export CSV đều dùng thuần WPF + BCL).

### 1.2. Hiện trạng các phân hệ (NTP đã hoàn thành vs. PMP cần triển khai/nối)

| Phân hệ / Module | Navigation ID | Role | UI | Backend SQL Server | Chủ sở hữu phần còn lại |
| :--- | :--- | :--- | :---: | :---: | :--- |
| Đăng nhập, Đổi MK, Quản lý tài khoản (`AUTH-01..05`) | `accounts` | Admin / All | Xong (NTP) | Xong (`AuthService`, `AccountManagementService`) | Đã hoàn thiện |
| Hồ sơ bệnh án & Khám bệnh (`REC-01..07`) | `examination` | Doctor (+ Admin xem chi tiết) | Xong (NTP) | Xong (`EfCoreMedicalRecordService` + `Smart*`) | Tự bật SQL khi DB có `Appointment`/`Visit` |
| Kê đơn thuốc & In đơn (`RX-01..06`) | `examination` (Tab 2) | Doctor | Xong (NTP) | Xong (`EfCorePrescriptionService` + `Smart*`) | Tự bật SQL khi DB có `Appointment`/`Visit` |
| Dashboard thống kê (`DSH-01..06`) | `overview` | Admin | Xong (NTP) | Xong (`EfCoreDashboardService` + `Smart*`) | Tự bật SQL khi DB có `Visit`/`Invoice`/`Appointment` |
| **Quản lý bệnh nhân (`PAT-01..09`)** | `patients` | Admin, Lễ tân | **Xong (NTP)** | Đang dùng `InMemoryPatientService` | **PMP viết `EfCorePatientService` theo `IPatientService`** |
| **Lịch hẹn (`APT-01..09`)** | `appointments` | Lễ tân | **Xong (NTP)** | Đang dùng `InMemoryAppointmentService` | **PMP viết `EfCoreAppointmentService` + luồng đặt lịch mới** |
| **Hóa đơn & Thanh toán (`INV-01..11`)** | `invoices` | Lễ tân | **Xong (NTP)** | Đang dùng `InMemoryBillingService` | **PMP viết `EfCoreBillingService` theo `IBillingService`** |
| Xếp ca làm việc | `shifts` | Admin | Placeholder | Chưa | **PMP (Fullstack)** |
| Bác sĩ & Nhân viên | `staff` | Admin | Placeholder | Chưa | **PMP (Fullstack)** |
| Chuyên khoa | `specialties` | Admin | Placeholder | Chưa | **PMP (Fullstack)** |
| Thuốc & Tồn kho (`MED-01..04`) | `medicines` | Admin | Placeholder | Seed 5 thuốc | **PMP (Fullstack)** |
| Dịch vụ kỹ thuật (`INV-10`) | `services` | Admin | Placeholder | Seed 5 dịch vụ | **PMP (Fullstack)** |
| Duyệt giảm giá (`INV-03`) | `discounts` | Admin | Placeholder | Chưa | **PMP (Fullstack)** |
| Báo cáo thu nhập bác sĩ (`BR-17`) | `income` | Admin | Placeholder | Chưa | **PMP (Fullstack)** |
| Lịch làm việc bác sĩ (xem) | `doctor-schedule` | Lễ tân | Placeholder | Chưa | **PMP (Fullstack)** |
| Đăng ký lịch rảnh / Lịch của tôi | `availability`, `my-shifts` | Doctor | Placeholder | Chưa | **PMP (Fullstack)** |

### 1.3. Bản đồ quyền sở hữu file & Quy tắc tránh Merge Conflict

#### A. Vùng NTP đã hoàn thành — **KHÔNG sửa / ghi đè / refactor ngoài phạm vi**
- `src/ClinicManagement.App/Resources/**` và `src/ClinicManagement.App/Controls/**`
- `src/ClinicManagement.App/Views/Layout/**`, `Views/Authentication/**`, `Views/Admin/**`, `Views/Patients/**`, `Views/Appointments/**`, `Views/Billing/**`, `Views/MedicalRecords/**`, `Views/Prescriptions/**`, `Views/Dashboard/**`
- `src/ClinicManagement.App/ViewModels/MainViewModel.cs`, `NavigationItem.cs`, `ShellRole.cs` và toàn bộ ViewModel trong các thư mục module đã liệt kê ở trên
- `src/ClinicManagement.App/Services/Authentication/**`, `Services/Authorization/**`, `Services/MedicalRecords/**`, `Services/Prescriptions/**`, `Services/Dashboard/**`
- Các file hợp đồng interface & DTO đã chốt: `IPatientService.cs`, `PatientModels.cs`, `IInsuranceLookupService.cs`, `IAppointmentService.cs`, `AppointmentModels.cs`, `IBillingService.cs`, `BillingModels.cs` *(nếu PMP cần thêm method mới như `CreateAsync`, hãy **chỉ bổ sung thêm** method hoặc interface mở rộng — tuyệt đối không đổi chữ ký / đổi tên property của các method và record đang có vì View/ViewModel của NTP đang bind trực tiếp vào chúng)*.
- **Tuyệt đối không sửa `LoginView.xaml` và không đổi các `NavigationItem.Id` hiện có** (`overview`, `shifts`, `patients`, `staff`, `specialties`, `medicines`, `services`, `discounts`, `income`, `accounts`, `appointments`, `invoices`, `doctor-schedule`, `examination`, `availability`, `my-shifts`).

#### B. Vùng thuộc phạm vi PMP
- `src/ClinicManagement.App/Models/**`, `Data/**`, `Migrations/**`, `appsettings.json`, `ClinicManagement.App.csproj`
- Tạo mới các file backend EF Core cho 3 module đã có UI:
  - `Services/Patients/EfCorePatientService.cs` (+ tùy chọn `SmartPatientService.cs`)
  - `Services/Appointments/EfCoreAppointmentService.cs` (+ tùy chọn `SmartAppointmentService.cs`)
  - `Services/Billing/EfCoreBillingService.cs` (+ tùy chọn `SmartBillingService.cs`)
- Tạo mới trọn bộ `Services/<Module>/`, `ViewModels/<Module>/`, `Views/<Module>/` cho các phân hệ placeholder của PMP (`Medicines`, `Staff`, `WorkShifts`, `Specialties`, `ServicesCatalog`, `Discounts`, `IncomeReport`, ...).

#### C. Hai điểm giao nhau duy nhất cần cẩn thận khi merge
1. **`src/ClinicManagement.App/App.xaml.cs`:**
   - Chỉ thay đúng dòng khởi tạo service trong constructor `App()` (`_patientService`, `_appointmentService`, `_billingService`) hoặc bổ sung nhánh `if (string.Equals(item.Id, "<module-id>", StringComparison.Ordinal))` trong `ResolveAuthorizedModule(NavigationItem item)`.
   - Không format lại toàn file, không sắp xếp lại các method có sẵn của NTP.
   - Giữ nguyên khối `#if DEBUG` `--preview=Admin|Doctor|Receptionist` chạy độc lập bằng `InMemory*Service` để không phá chế độ xem thử giao diện.
2. **`src/ClinicManagement.App/MainWindow.xaml`:**
   - Chỉ thêm cặp `xmlns:<mod>Vm` / `xmlns:<mod>Views` và `<DataTemplate DataType="{x:Type ...}">` nối tiếp ngay sau dòng `DashboardViewModel` hiện có.

#### D. Quy trình Git bắt buộc để 0 conflict
1. Trước khi tạo mỗi nhánh mới: luôn `git checkout main` → `git pull origin main` (đảm bảo đã nhận PR #19 `feature/ui-dashboard` và PR `feature/dashboard-backend`).
2. Mỗi tính năng làm trên 1 nhánh `feature/<tên-ngắn>` riêng; tuyệt đối không push thẳng lên `main`.
3. Trước khi mở PR: `git fetch origin` → `git rebase origin/main` (hoặc merge `origin/main` vào nhánh feature) rồi chạy build cả **Debug** và **Release** phải đạt **0 lỗi**.

---

## 2. Bộ Quy tắc Thiết kế Giao diện UI Đồng bộ (WPF Design System)

Mọi màn hình mới do PMP xây dựng (`Thuốc & Tồn kho`, `Bác sĩ & Nhân viên`, `Xếp ca làm việc`, `Chuyên khoa`, `Dịch vụ`, `Duyệt giảm giá`, `Báo cáo thu nhập`, `Đăng ký lịch rảnh`, `Lịch làm việc`...) cần tuân thủ chính xác các quy chuẩn dưới đây để đồng bộ 100% với các trang NTP đã dựng (`Patients`, `Appointments`, `Billing`, `Examination`, `Prescriptions`, `Dashboard`).

### 2.1. Font chữ & Ngôn ngữ (Bắt buộc)
- **Font duy nhất toàn ứng dụng:** `Be Vietnam Pro` (đã nhúng sẵn qua `Clinic.Font.Family` trong `Resources/Typography.xaml`, fallback `Segoe UI`).
- Mọi `UserControl` và `Window` phải có `Language="vi-VN"`.
- Mọi `Style` tự định nghĩa cho `TextBlock`, `Button`, `DataGridColumnHeader`, `Control` phải kế thừa `BasedOn="{StaticResource Clinic.FontDefaults}"` (hoặc `Clinic.Text.*` / `Clinic.Button.*`) để không bị rơi về font hệ thống.

### 2.2. Hệ màu chuẩn (Shared Shell Palette + Modern Clinical Tokens)

#### A. DynamicResource đã đăng ký sẵn (ưu tiên dùng cho nền shell & viền chuẩn)
- `Shell.Canvas` (`#F8F9FF`): nền tổng thể của mọi trang (gán cho container gốc `DockPanel` / `Grid`).
- `Shell.Surface` (`#FFFFFF`): nền card, nền DataGrid, nền header panel sáng.
- `Shell.Panel` (`#EFF4FF`): nền thanh tab / header bảng / footer tổng kết.
- `Shell.Bar` (`#DCE9FF`): nền pill nhẹ / thanh tiêu đề nổi bật.
- `Shell.Ink` (`#0B1C30`): chữ tiêu đề chính đậm.
- `Shell.Text` (`#414751`): chữ nội dung thường.
- `Shell.Brand` (`#00589E`): xanh thương hiệu (tiêu đề nhóm, tổng tiền, active tab, keycap phím tắt).
- `Shell.Active` (`#1971C2`): xanh tương tác chính (Primary button, icon badge).
- `Shell.Divider` (`#C1C7D3`): đường kẻ phân tách lớn.

#### B. Bảng màu ngữ nghĩa hiện đại dùng xuyên suốt các trang NTP
| Vai trò ngữ nghĩa | Mã màu chính (Text/Border/Fill) | Màu nền nhẹ (Badge/Banner) | Màu chữ trên nền nhẹ |
| :--- | :--- | :--- | :--- |
| **Primary / Brand** | `#00589E` / `#1971C2` | `#EFF4FF` / `#DCE9FF` | `#00589E` |
| **Success / Đang hoạt động / Đã thanh toán / Đang trực** | `#006C4C` / `#10B981` | `#DCFCE7` / `#D1FAE5` | `#065F46` |
| **Warning / Chờ duyệt / Tái khám / Sắp hết kho** | `#B45309` | `#FEF3C7` | `#92400E` |
| **Danger / Lỗi / Đã hủy / Khóa / Dị ứng** | `#BA1A1A` / `#A32228` | `#FEE2E2` / `#FCE7F3` | `#991B1B` |
| **Neutral / Text & Label** | `#0B1C30` (Heading), `#334155` (Label), `#475569` / `#64748B` (Muted) | `#F8FAFC` / `#F1F5F9` | `#475569` |
| **Card & Table Borders** | `#CBD5E1` (viền card/header), `#E2E8F0` (viền dòng/divider nhẹ) | — | — |

### 2.3. Mật độ, Kích thước & Bố cục chuẩn của một Trang nghiệp vụ

```text
┌──────────────────────────────────────────────────────────────────────────────┐
│ Top Header Bar (DockPanel, bg #FFFFFF hoặc Shell.Panel, border đáy 1px)     │
│ [Icon 28x28 #1971C2] Tiêu đề (15.5 Bold) [Badge trạng thái] [Mock Pill]     │
│   Mô tả ngắn / thời điểm cập nhật (11.5 #64748B)          [?] [Phụ] [Chính] │
├──────────────────────────────────────────────────────────────────────────────┤
│ Optional StatusToastBar (ẩn khi StatusMessage rỗng; xanh #006C4C / đỏ lỗi)  │
├──────────────────────────────────────────────────────────────────────────────┤
│ Filter / KPI Strip (Card CornerRadius=6, Border #CBD5E1, Padding 12-14)      │
├──────────────────────────────────────────────────────────────────────────────┤
│ Main Content (DataGrid / Master-Detail 2 cột / TabControl)                   │
│   - Card Border="#CBD5E1" CornerRadius="6" Background="#FFFFFF"              │
│   - DataGrid Header: Height=34, bg=#EFF4FF, FontSize=10.5 Bold UPPERCASE    │
│   - DataGrid Row: Height=38..42, border đáy #E2E8F0, hover #F8FAFC           │
│   - Footer summary strip: bg=#EFF4FF, border trên #CBD5E1, Padding="14,8"    │
└──────────────────────────────────────────────────────────────────────────────┘
```

- **Chiều cao control đồng nhất:** Các input/filter/button trên thanh công cụ dùng `Height="30" MinHeight="30"`, `FontSize="12"` đến `12.5`, `VerticalContentAlignment="Center"`.
- **Bo góc:** `CornerRadius="4"` cho button, input, pill/badge; `CornerRadius="6"` cho card và popup.
- **Nhãn nguồn dữ liệu mẫu:** Nếu ViewModel đọc từ service có `IsMockDataSource`, hiển thị pill nhỏ `"Dữ liệu mẫu UI"` bind `Visibility="{Binding IsMockDataSource, Converter={StaticResource WhenTrue}}"` và nhớ gọi `OnPropertyChanged(nameof(IsMockDataSource))` sau khi load dữ liệu từ `Smart*Service`.
- **Nút hành động (Button Hierarchy):**
  - Chính (`+ Thêm mới`, `Lưu`, `Làm mới`): `Style="{StaticResource Clinic.Button.Primary}"` (hoặc `EmeraldButton` `#006C4C` cho hành động xác nhận/lưu lâm sàng/thu tiền).
  - Phụ (`Xuất Excel`, `In báo cáo`, `Xóa lọc`, `Đóng`): `Style="{StaticResource Clinic.Button.Secondary}"`.
  - Nguy hiểm (`Khóa`, `Hủy lịch`, `Xóa`): `Style="{StaticResource Clinic.Button.Danger}"`.
- **DataGrid bắt buộc căn giữa theo chiều dọc:**
  - Dùng style `DataGridCell` với `<ContentPresenter VerticalAlignment="Center" />` (xem mẫu `CenteredCell` trong `DashboardView.xaml` hoặc `BillingView.xaml`) để mọi cột chữ, số, badge và nút thao tác thẳng hàng tuyệt đối.
  - Nếu `DataGrid` nằm trong một `ScrollViewer` cha, bắt sự kiện `PreviewMouseWheel` để đẩy sự kiện cuộn lên `ScrollViewer` cha (tránh bị kẹt chuột khi cuộn trang).
- **Dialog (Modal Window):**
  - Kế thừa `Style="{StaticResource Clinic.Window}"`, `Language="vi-VN"`, `WindowStartupLocation="CenterOwner"`, `Owner = MainWindow`, `ResizeMode="NoResize"` (hoặc `CanResize` nếu là Print Preview).

### 2.4. Quy chuẩn Phím tắt A + C (Bắt buộc — đồng bộ sau `refactor/ui-shortcuts-polish`)
1. **Nhãn nút sạch (Option A):** **KHÔNG** chèn `[F2]`, `[F5]`, `(Ctrl+P)` vào chữ hiển thị trên `Button.Content`. Phím tắt vẫn hoạt động đầy đủ qua `<UserControl.InputBindings>` / `PreviewKeyDown`, đồng thời ghi chú phím tắt vào `ToolTip` (VD: `ToolTip="Thêm thuốc mới (F2)"`).
2. **Nút trợ giúp phím tắt dùng chung (Option C):** Đặt `<controls:ShortcutHelpButton>` trên thanh công cụ bên phải và mở bằng phím `F1` trong `OnPreviewKeyDown`:
   ```xml
   <controls:ShortcutHelpButton x:Name="ModuleShortcutHelp"
                                Margin="0,0,6,0"
                                VerticalAlignment="Center"
                                PopupHorizontalOffset="-260"
                                HeaderTitle="Phím tắt <Tên phân hệ>">
       <controls:ShortcutHelpButton.Shortcuts>
           <controls:ShortcutHelpItem KeyGesture="F2" Description="Thêm mới..." />
           <controls:ShortcutHelpItem KeyGesture="F3" Description="Tìm kiếm nhanh" />
           <controls:ShortcutHelpItem KeyGesture="F5" Description="Làm mới dữ liệu" />
       </controls:ShortcutHelpButton.Shortcuts>
   </controls:ShortcutHelpButton>
   ```

### 2.5. Quy chuẩn In ấn (`NFR-08`) & Xuất CSV
- **In / Xuất PDF:** Dùng WPF `FlowDocument` + `PrintDialog` (xem mẫu `PrescriptionPrintDocumentBuilder.cs` và `DashboardPrintDocumentBuilder.cs`).
  - **Quy tắc chống lỗi bóp cột dọc khi in:**
    - Đặt `ColumnWidth = double.PositiveInfinity` và `PageWidth = 793.7` (A4 @ 96 DPI) trên `FlowDocument`.
    - Mọi `TableColumn` trong `FlowDocument` **bắt buộc dùng toàn bộ `GridUnitType.Star`** (tuyệt đối không trộn `Pixel` và `Auto`).
- **Xuất Excel (CSV):** Dùng `new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)` (UTF-8 có BOM) và escape chuỗi chứa dấu `,`, `"`, `\n` để Excel mở tiếng Việt có dấu chuẩn xác.

### 2.6. Các bẫy WPF/XAML đã kiểm chứng — Phải tránh
- **Không đặt `Padding` trên `<Grid>`:** WPF `Grid` không có thuộc tính `Padding` (sẽ lỗi biên dịch XAML); luôn bọc trong `<Border Padding="...">`.
- **Không khai báo đồng thời `Style="..."` và `<Control.Style>`** trên cùng một phần tử XAML; gộp vào `<Control.Style>` với `BasedOn="{StaticResource ...}"`.
- **ComboBox trong TabControl:** Luôn dùng `BasedOn="{StaticResource Clinic.ComboBox}"` (đã gắn sẵn `controls:ComboBoxOutline.ShowOutline="True"` xử lý tự động gỡ adorner khi đổi tab).
- **Khoảng trắng trong `<TextBlock>` có nhiều `<Run>`:** Viết các `<Run>` sát nhau trên cùng dòng nếu nằm trong ngoặc (VD: `(<Run Text="{Binding Code}" />)`) để tránh bị thừa dấu cách `( BN0001 )`.

---

## 3. Bộ Quy tắc Nối Backend ↔ Database ↔ UI

### 3.1. Vòng đời `ClinicDbContext` & Truy vấn EF Core
- **Factory theo từng thao tác (Per-Operation DbContext):** Mọi service EF Core nhận `Func<ClinicDbContext> dbContextFactory` (từ `App.CreateDbContext`) và tạo context ngắn hạn cho từng method:
  ```csharp
  await using var db = _dbContextFactory();
  ```
  *(Không giữ một `ClinicDbContext` sống suốt vòng đời của WPF Window để tránh lỗi tracking cũ và xung đột đa luồng.)*
- **Truy vấn đọc:** Luôn dùng `.AsNoTracking()` và `.Select(...)` chiếu sang DTO cần thiết thay vì load cả entity graph thừa.
- **Giao dịch đồng thời (`NFR-10`, `BR-01`, `BR-05`):** Các thao tác kiểm tra trùng lịch đặt hẹn hoặc cập nhật tồn kho phải bọc trong transaction (`IsolationLevel.Serializable`) và khi `catch` gọi `RollbackAsync(CancellationToken.None)`.
- **Không dùng hàm C# tùy chỉnh hoặc `DateOnly.FromDateTime(...)` bên trong `.Where(...)` của EF Core:** Lọc cột `DateTime` theo biên `DateTime` (`>= start && < endExclusive`) và lọc cột `DateOnly` (`WorkDate`, `FollowUpDate`, `ExpiryDate`) theo `DateOnly`.
- **Đọc cấu hình DB:** Dùng `appsettings.json` + ghi đè tùy chọn bởi `appsettings.Local.json` (key `ConnectionStrings:Default`). Không hardcode connection string vào code C#.

### 3.2. Phân quyền tầng Service (RBAC — Bắt buộc theo `NFR` & Security Rules)
- Menu theo role trong `MainViewModel` **chỉ phục vụ hiển thị**, không thay thế kiểm tra quyền.
- Mọi service EF Core **bắt buộc** inject `IAuthorizationService` (và `ISessionContext` nếu cần `AccountId`/`DoctorId`) và gọi `_authorizationService.EnsureAuthorized(...)` **trước khi chạm vào DB**.
- Bảng quyền `ClinicPermission` đã được định nghĩa sẵn trong `Services/Authorization/ClinicPermission.cs` và ánh xạ sẵn cho 3 role (`Admin`, `Doctor`, `Receptionist`) trong `AuthorizationService.cs`:

| Module PMP | Quyền bắt buộc kiểm tra ở Service Layer | Role được phép |
| :--- | :--- | :--- |
| Bệnh nhân (xem/tìm/xuất) | `ClinicPermission.ViewPatientSummary` | Admin, Doctor, Receptionist |
| Bệnh nhân (thêm/sửa/xóa mềm) | `ClinicPermission.ManagePatients` | Admin, Receptionist |
| Bệnh nhân (đổi hạng VIP `TierId`) | `ClinicPermission.ManagePatientTiers` | **Chỉ Admin** |
| Lịch hẹn (tạo/đổi/hủy/cập nhật trạng thái) | `ClinicPermission.ManageAppointments` | Admin, Receptionist |
| Hóa đơn & Thanh toán (lập/xem/thu tiền/đề xuất giảm giá) | `ClinicPermission.ManageInvoices` | Admin, Receptionist |
| Duyệt giảm giá thủ công (`INV-03`, `BR-08`) | `ClinicPermission.ApproveManualDiscount` | **Chỉ Admin** |
| Danh mục thuốc & Tồn kho (`MED-01..04`) | Xem: `ViewCatalogAndInventory` · Sửa/Nhập kho: `ManageCatalogAndInventory` | Xem: All · Sửa: **Admin** |
| Danh mục dịch vụ (`INV-10`) | Xem: `ViewCatalogAndInventory` · Sửa: `ManageCatalogAndInventory` | Xem: All · Sửa: **Admin** |
| Chuyên khoa | Xem: `ViewSpecialties` · Sửa: `ManageSpecialties` | Xem: All · Sửa: **Admin** |
| Bác sĩ & Nhân viên | `ClinicPermission.ManageStaff` | **Chỉ Admin** |
| Xếp & duyệt ca làm việc (`BR-16`) | Xem: `ViewWorkShifts` · Xếp/duyệt: `ManageWorkShifts` | Xem: All · Duyệt: **Admin** |
| Bác sĩ đăng ký lịch rảnh | `ClinicPermission.RegisterAvailability` | **Chỉ Doctor** (kiểm tra đúng `session.DoctorId`) |
| Báo cáo thu nhập bác sĩ (`BR-17`) | `ClinicPermission.ViewDoctorIncomeReport` | **Chỉ Admin** |

- **Ràng buộc `BR-13` (Tối quan trọng):** `Receptionist` **không có** `ClinicPermission.ViewClinicalDetails`. Trong `IPatientService`, `PatientVisitSummary` chỉ được trả về thông tin hành chính (`VisitId`, `VisitDate`, `DoctorName`, `SpecialtyName`, `FollowUpDate`) — tuyệt đối không lộ triệu chứng, chẩn đoán hay chi tiết đơn thuốc.

### 3.3. Quy ước Chuỗi Trạng thái Thống nhất Toàn Cơ sở dữ liệu
Các service của NTP (`EfCoreMedicalRecordService`, `EfCorePrescriptionService`, `EfCoreDashboardService`) đang đọc/ghi theo các giá trị chuẩn dưới đây. **PMP cần dùng đúng các giá trị này khi viết CRUD & Seed Data** để toàn hệ thống liên thông trơn tru:

| Bảng.Cột | Giá trị chuẩn ưu tiên (Canonical) | Hằng số đã có trong code | Ghi chú tương thích |
| :--- | :--- | :--- | :--- |
| `Account.Role` | `"Admin"`, `"Doctor"`, `"Receptionist"` | `AccountRoles.*` | **Chính xác tuyệt đối** (case-sensitive); role lạ bị `AuthService` từ chối. |
| `Appointment.Status` | `"Đã đặt"`, `"Đã đến"`, `"Đã khám"`, `"Đã hủy"`, `"Vắng mặt"` | `AppointmentStatuses.*` | Dùng tiếng Việt để khớp trực tiếp UI lịch hẹn, hàng đợi bác sĩ và Dashboard. |
| `Invoice.Status` | `"Unpaid"`, `"Paid"` | `InvoiceStatuses.*` | `EfCorePrescriptionService` khóa sửa đơn khi `"Paid"` (`BR-09`); Dashboard hỗ trợ cả `"Paid"` và `"Đã thanh toán"`. |
| `Invoice.ManualDiscountStatus` | `"None"`, `"Pending"`, `"Approved"`, `"Rejected"` | `ManualDiscountStatuses.*` | Phải khớp với model `Invoice` default `"None"` và UI Billing. |
| `Invoice.PaymentMethod` | `"Tiền mặt"`, `"Chuyển khoản"` | `PaymentMethods.*` | Chuỗi rỗng `""` khi chưa thanh toán. |
| `WorkShift.Status` | `"Chờ duyệt"`, `"Đã duyệt"`, `"Từ chối"` *(hoặc `"Approved"`)* | — | Theo `BR-16`, Dashboard chỉ tính ca trực hôm nay cho `WorkShift` đã duyệt (`"Đã duyệt"` / `"Approved"` hoặc có `ApprovedBy != null` và không bị từ chối/chờ duyệt). |

### 3.4. Seed Data (`NFR-06`) & Cơ chế Kích hoạt `Smart*Service` của NTP

1. **Liên kết `AccountSeeder` ↔ `Doctor`:**
   - Khi app mở `LoginWindow`, `AccountSeeder.EnsureSeededAsync()` tự seed 4 tài khoản mẫu (`admin`, `doctor`, `receptionist`, `locked`) bằng `Pbkdf2PasswordHasher` nếu bảng `Account` đang rỗng.
   - **Quan trọng khi PMP seed bảng `Doctor`:**
     - Gắn một bản ghi `Doctor` với `AccountId` của tài khoản `doctor` (tìm theo `Username == "doctor"`), và nếu tạo thêm các bác sĩ khác thì tạo `Account` đi kèm bằng `IPasswordHasher.HashPassword(...)` (tuyệt đối không lưu password plaintext).
     - Lý do: `AuthService` đọc `Doctor.DoctorId` từ `AccountId` để gán vào `UserSession.DoctorId`. `EfCoreMedicalRecordService` và `EfCorePrescriptionService` dùng `UserSession.DoctorId` để hiển thị đúng hàng đợi bệnh nhân và kiểm tra quyền sở hữu lượt khám (`REC-03`).
2. **Cách 3 `Smart*Service` của NTP tự động chuyển sang SQL Server thật:**
   - `SmartMedicalRecordService` & `SmartPrescriptionService`: tự chuyển sang EF Core ngay khi `db.Appointments.AnyAsync() || db.Visits.AnyAsync()` là `true`.
   - `SmartDashboardService`: tự chuyển sang EF Core ngay khi `db.Visits.AnyAsync() || db.Invoices.AnyAsync() || db.Appointments.AnyAsync()` là `true`.
   - Khuyến nghị: Khi PMP cài đặt `EfCorePatientService`, `EfCoreAppointmentService`, `EfCoreBillingService`, đặt `IsMockDataSource => false` (hoặc bọc bằng `Smart*Service` tương tự nếu muốn fallback khi DB chưa seed).

### 3.5. Đặc tả Chi tiết 3 Hợp đồng Backend PMP cần cắm vào UI của NTP

#### (1) Quản lý Bệnh nhân — `IPatientService` (`Services/Patients/IPatientService.cs`)
- **Điểm nối trong `App.xaml.cs`:** Thay dòng `_patientService = new InMemoryPatientService(_authorizationService);`.
- **Các method bắt buộc:**
  - `GetLookupsAsync()`: đọc `PatientTiers` và `InsuranceLevels` từ DB (`AsNoTracking`).
  - `GetOverviewStatsAsync()`: đếm `Patients` có `!IsDeleted` và số bệnh nhân sắp đến hạn tái khám (từ `Visits.FollowUpDate` chưa xóa mềm).
  - `SearchAsync(PatientQuery)` & `ExportAsync(PatientQuery)`: lọc theo `SearchTerm` (tên, SĐT, mã `BNxxxx`), `TierId`, `IsReturning` (có >= 1 `Visit`), `Gender`, `BirthYearFrom..To`, `OnlyFollowUpDue`; phân trang `PagedResult<PatientListItem>`.
  - `GetByIdAsync(patientId)`: trả về đầy đủ `PatientListItem` kèm `Allergies`, thẻ BHYT mới nhất (`InsuranceCards`) và `RecentVisits` (chỉ thông tin hành chính `PatientVisitSummary` theo `BR-13`).
  - `SaveAsync(PatientSaveRequest)`: tạo mới hoặc cập nhật `Patient`, đồng bộ `InsuranceCard` (nếu có số thẻ) và `PatientAllergies`. **Kiểm tra:** chỉ cho phép thay đổi `TierId` khác mặc định khi `_authorizationService.HasPermission(ClinicPermission.ManagePatientTiers)`.
  - `SoftDeleteAsync(patientId)`: **xóa mềm** (`IsDeleted = true`, `BR-11`), không xóa cứng.
- **Quy ước mã hiển thị:** `PatientCode = $"BN{patient.PatientId:D4}"` (đồng bộ với `EfCoreMedicalRecordService`).
- **Lưu ý `IInsuranceLookupService`:** Đã có `MockInsuranceLookupService` đáp ứng `PAT-09` & `NFR-11`; giữ nguyên đăng ký `_insuranceLookupService`.

#### (2) Quản lý Lịch hẹn — `IAppointmentService` (`Services/Appointments/IAppointmentService.cs`)
- **Điểm nối trong `App.xaml.cs`:** Thay dòng `_appointmentService = new InMemoryAppointmentService(_authorizationService);`.
- **Các method hiện có mà `AppointmentsView` đang gọi:**
  - `GetLookupsAsync()`: trả về `Specialties` và `Doctors` (join `Account.FullName` & `Specialty.Name`, chỉ bác sĩ `Account.IsActive`).
  - `GetAppointmentsAsync(AppointmentQuery)`: lọc theo khoảng `StartDate..EndDate`, `SpecialtyId`, `DoctorId`, `Status`, `SearchTerm`; join thông tin bệnh nhân (`PatientTier`, thẻ BHYT còn hạn, `IsReturningPatient`, `IsFollowUp`/`FollowUpDate`).
  - `RescheduleAsync(RescheduleAppointmentRequest)`: **bắt buộc kiểm tra `BR-01` (không trùng giờ bác sĩ trong transaction `Serializable`), `BR-02` (nằm trong `WorkShift` đã duyệt của bác sĩ và không đặt trong quá khứ)**; chỉ cho đổi lịch ở trạng thái `Đã đặt` / `Đã đến`.
  - `CancelAsync(CancelAppointmentRequest)`: bắt buộc có `CancelReason` không rỗng (`BR-12`), không cho hủy lịch `Đã khám`.
  - `UpdateStatusAsync(appointmentId, newStatus)`: kiểm tra chuyển trạng thái hợp lệ theo `APT-07` (`Đã đặt → Đã đến → Đã khám / Đã hủy / Vắng mặt`).
- **Mở rộng luồng đặt lịch mới (task Fullstack GĐ4 của PMP):** Có thể thêm method `CreateAppointmentAsync(...)` vào `IAppointmentService` (và implement thêm ở `InMemoryAppointmentService` để `--preview=Receptionist` vẫn build) rồi bổ sung dialog đặt lịch mới mà không làm vỡ các method hiện có.
- **Quy ước mã hiển thị:** `AppointmentCode = $"LH-{startTime:yyyyMMdd}-{appointmentId:D3}"`.

#### (3) Hóa đơn & Thanh toán — `IBillingService` (`Services/Billing/IBillingService.cs`)
- **Điểm nối trong `App.xaml.cs`:** Thay dòng `_billingService = new InMemoryBillingService(_authorizationService);`.
- **Các method hiện có mà `BillingView` đang gọi:**
  - `SearchInvoicesAsync(InvoiceQuery)` & `GetByIdAsync(invoiceId)`: trả về `InvoiceDetail` đầy đủ kèm `LineItems` (Phí khám theo `Specialty.ConsultationFee`, các dòng `VisitServices`, các dòng `PrescriptionDetails`), trạng thái thẻ BHYT còn hạn tại ngày khám (`BR-07`), tính toán chi tiết theo `BR-06`, `BR-14`, `BR-15`.
  - `ProcessPaymentAsync(ProcessPaymentRequest)`: kiểm tra `Invoice.Status != InvoiceStatuses.Paid` (`BR-09`), kiểm tra `PaymentMethod` hợp lệ (`Tiền mặt` / `Chuyển khoản`), cập nhật `Status = InvoiceStatuses.Paid`, `PaidAt = DateTime.Now`, `PaymentMethod`, không cho sửa sau khi thanh toán.
  - `ProposeManualDiscountAsync(ProposeManualDiscountRequest)`: kiểm tra hóa đơn chưa thanh toán (`BR-09`), `Amount > 0`, bắt buộc có `Reason` (`BR-08`), lưu `ManualDiscount`, `ManualDiscountReason`, đặt `ManualDiscountStatus = ManualDiscountStatuses.Pending` để Admin duyệt ở màn hình `discounts`.
- **Điểm liên thông quan trọng với `EfCorePrescriptionService` của NTP (`RX-05` & `BR-09`):**
  - Khi bác sĩ lưu đơn thuốc trên một `Visit` đã có `Invoice` ở trạng thái `"Unpaid"`, `EfCorePrescriptionService` đã tự động cộng lại `Invoice.MedicineTotal` và đồng bộ `Invoice.PatientPay` trong cùng transaction.
  - Ngược lại, khi lễ tân thu tiền xong (`Invoice.Status = "Paid"`), `EfCorePrescriptionService` sẽ tự động khóa không cho bác sĩ sửa đơn thuốc của lượt khám đó nữa (`BR-09`).
  - Khi PMP viết luồng **lập hóa đơn mới từ lượt khám (`INV-01`)**, hãy tính lại đầy đủ `ConsultationFee` (từ `Specialty`), `ServiceTotal` (từ `VisitServices`), `MedicineTotal` (từ `PrescriptionDetails`), `InsuranceAmount` (`BR-07`, `BR-14`), `TierDiscount` (`BR-15`: tính trên phần bệnh nhân tự trả sau BHYT), `ManualDiscount` (chỉ trừ khi `ManualDiscountStatus == "Approved"`), và `PatientPay = Math.Max(0, Gross - Insurance - TierDiscount - ApprovedManualDiscount)` (`BR-06`).

### 3.6. Cách gắn thêm Module mới của PMP vào Shell (3 bước tối giản diff)
Ví dụ khi PMP hoàn thành module `Thuốc & Tồn kho` (ID = `"medicines"`):
1. Tạo mới độc lập trong 3 thư mục:
   - `Services/Medicines/` (`IMedicineService.cs`, `EfCoreMedicineService.cs`, `MedicineModels.cs`)
   - `ViewModels/Medicines/` (`MedicinesViewModel.cs`, ...)
   - `Views/Medicines/` (`MedicinesView.xaml(.cs)`, ...)
2. Trong `MainWindow.xaml`, thêm 2 namespace và 1 `<DataTemplate>`:
   ```xml
   <DataTemplate DataType="{x:Type medicineVm:MedicinesViewModel}"><medicineViews:MedicinesView /></DataTemplate>
   ```
3. Trong `App.xaml.cs`:
   - Đăng ký field service trong constructor `App()`.
   - Thêm 1 nhánh trong `ResolveAuthorizedModule(NavigationItem item)`:
     ```csharp
     if (string.Equals(item.Id, "medicines", StringComparison.Ordinal))
     {
         _authorizationService.EnsureAuthorized(ClinicPermission.ManageCatalogAndInventory);
         return new MedicinesViewModel(_medicineService, ...);
     }
     ```
   - *(Khuyến nghị)* Bổ sung tương ứng trong `#if DEBUG` `--preview=Admin` để có thể preview UI nhanh không cần đăng nhập.

---

## 4. Checklist Kiểm tra Bắt buộc Trước Khi Mở PR

- [ ] Đã đồng bộ `main` mới nhất trước khi tạo PR; không sửa file thuộc vùng NTP ngoài 2 điểm nối (`App.xaml.cs`, `MainWindow.xaml`).
- [ ] `dotnet build ClinicManagement.slnx --configuration Debug -v:m` → **0 lỗi, 0 cảnh báo mã nguồn C#/XAML/MVVMTK**.
- [ ] `dotnet build ClinicManagement.slnx --configuration Release -v:m` → **0 lỗi, 0 cảnh báo mã nguồn**.
- [ ] Kiểm tra 3 chế độ xem thử (`--preview=Admin`, `--preview=Doctor`, `--preview=Receptionist`) vẫn khởi chạy sạch không văng ngoại lệ.
- [ ] Mọi method trong `EfCore*Service` đều có `_authorizationService.EnsureAuthorized(...)` và đã test từ chối role không hợp lệ.
- [ ] UI tuân thủ Font `Be Vietnam Pro`, nhãn nút sạch + `<controls:ShortcutHelpButton>`, không lỗi binding trong Output window, bảng in PDF (nếu có) dùng 100% cột `Star`.
- [ ] Không commit `appsettings.Local.json`, file `.mdf`/`.ldf`, mật khẩu plaintext hay connection string cá nhân (`git status` và `git diff` sạch).
