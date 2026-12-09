# MainWindow và điều hướng phân hệ

## Chạy trong Visual Studio

Chọn `ClinicManagement.App` làm startup project, cấu hình Debug. Trong thuộc tính Debug của project, mở launch profile và nhập **một** tham số dòng lệnh rồi nhấn F5. Có thể chạy trực tiếp từ thư mục chứa solution.

```powershell
dotnet run --project src/ClinicManagement.App -c Debug -- --preview=Admin
dotnet run --project src/ClinicManagement.App -c Debug -- --preview=Receptionist
dotnet run --project src/ClinicManagement.App -c Debug -- --preview=Doctor
```

Preview dùng tên “Tài khoản xem thử” và chỉ mở các placeholder. Khởi động bình thường hiển thị “Chưa có phiên đăng nhập”. Trình đọc tham số preview chỉ được biên dịch trong Debug.

## Thiết kế và phạm vi

Khung chính bám theo [Admin – Tổng quan](https://www.figma.com/design/kFnXHG8jvkJJEjmDlgmfc0/IT008---Clinic-Management?node-id=8-3). Frame 1280 × 1024 có Header 44, Aside 240 và Footer 24. Header có logo, tên sản phẩm và ba nút cửa sổ. Footer hiển thị ngày giờ hệ thống. Main bắt đầu ở x = 240 và dành phần trên cho Header. Header/Footer lồng trong bảng Tổng quan thuộc nội dung Dashboard.

Ba vai trò dùng chung khung. Lễ tân có bốn mục và Bác sĩ có ba mục, trong đó khám bệnh và kê đơn xuất hiện cùng một mục. Admin có mười mục. Thiết kế gốc dùng màu chọn khác nhau theo vai trò. Ứng dụng dùng chung `Shell.Active` (#1971C2 trong giao diện thường) cho cả ba. Xem [frame Lễ tân](https://www.figma.com/design/kFnXHG8jvkJJEjmDlgmfc0/IT008---Clinic-Management?node-id=12-7349) và [frame Bác sĩ](https://www.figma.com/design/kFnXHG8jvkJJEjmDlgmfc0/IT008---Clinic-Management?node-id=12-4460).

Một số frame Admin có Header 32 hoặc Sidebar bắt đầu ở tọa độ khác. MainWindow giữ kích thước của Tổng quan khi đổi phân hệ để nội dung và vùng điều hướng đứng yên. Cửa sổ mở ở 1280 × 800 DIP, cho phép thu đến 640 × 320 DIP và cuộn riêng danh sách mục. Các kích thước khởi động và tối thiểu là quyết định triển khai. Tên trong thẻ tài khoản lấy từ ViewModel. Đồng hồ dùng giờ cục bộ của máy.

## Mã nguồn và tài nguyên

- `MainWindow` ghép `HeaderView`, `SidebarView`, `FooterView` và `ModuleHost` một lần. `WindowChrome` đảm nhiệm vùng kéo và viền đổi kích thước. Các nút Header gọi lệnh cửa sổ WPF.
- `MainViewModel` dùng `ObservableObject` của CommunityToolkit có sẵn. Mỗi `NavigationItem` có ID ổn định, tiêu đề tiếng Việt và biểu tượng. `ListBox.SelectedItem` liên kết hai chiều với `MainViewModel.SelectedItem`. Chuột và bàn phím cùng đi qua setter này.
- ViewModel cập nhật `CurrentPageTitle` và `CurrentViewModel`. `ContentControl` giãn theo phần còn lại và WPF chọn View qua DataTemplate theo kiểu. Khi chưa có module, nội dung là chính `NavigationItem` và dùng chung `ModulePlaceholderView`.
- Icon trong `Assets/Shell` là bản PNG từ Figma. Các vai trò dùng chung kiểu chữ, hàng điều hướng và thẻ tài khoản. Danh sách mục, tên, nhãn vai trò và biểu tượng nhận diện lấy theo vai trò.

## Hệ thống thiết kế WPF

**Font.** `Clinic.Font.Family` là FontFamily dùng chung. WPF đọc bốn TTF tĩnh từ pack URI trỏ đến `Assets/Fonts/#Be Vietnam Pro` trong assembly `ClinicManagement.App`, với Segoe UI làm font dự phòng. Bộ font Regular (400), Medium (500), SemiBold (600), Bold (700) và `OFL.txt` đến từ [Google Fonts, bản beb9d301](https://github.com/google/fonts/tree/beb9d301cb48781efa4443109be639bd0615ab8c/ofl/bevietnampro). Project nhúng TTF dưới dạng WPF Resource và phân phối giấy phép SIL Open Font License 1.1 cùng ứng dụng.

**Kiểu chữ.** Mỗi tên trong bảng tương ứng với một style TextBlock có tiền tố `Clinic.Text.` trong `Resources/Typography.xaml`. ControlTemplate dùng cùng các giá trị `Clinic.Font.Size*` và `Clinic.Font.Weight.*` khi cần đặt thuộc tính trên Control. `Clinic.Font.Size` là kích thước Body.

| Style | DIP | Độ đậm |
|---|---:|---|
| PageTitle | 24 | SemiBold |
| SectionTitle | 20 | SemiBold |
| Heading | 18 | SemiBold |
| CardTitle | 16 | Medium |
| Body / BodyStrong | 14 | Regular / SemiBold |
| Navigation / NavigationSelected | 13 | Medium / SemiBold |
| Button | 14 | Medium |
| TableHeader / TableBody | 13 | SemiBold / Regular |
| Caption | 12 | Regular |
| Footer | 11 | Regular |

**Khoảng cách và kích thước.** `Resources/Spacing.xaml` cung cấp Thickness đều bốn cạnh với các khóa `Clinic.Space.XXS/XS/SM/MD/LG/XL/XXL` tương ứng 4/8/12/16/24/32/48 DIP. Hàng menu dùng `Clinic.Padding.Control` (8,4), `Clinic.Margin.NavigationItem` (2,0,2,2), `Clinic.Size.ControlMinHeight` (36) và `Clinic.Size.Icon` (16). Khung dùng `Clinic.Size.Sidebar/Header/Footer` (240/44/24). Avatar là 32, card có padding 8, viền 1, bo góc 2. Viền và khoảng cách 2 DIP giữa các hàng giữ theo shell gốc.

**Màu và trạng thái.** Bộ `Clinic.Color.*` và `Clinic.Brush.*` cung cấp Surface, Text, Border, Action, Hover, Active, OnActive và Muted từ Windows. Danger/OnDanger dùng đỏ đậm và trắng cho thao tác xóa. Shell dùng `Shell.Bar`, `Shell.Canvas`, `Shell.Surface`, `Shell.Panel`, `Shell.Text`, `Shell.Ink`, `Shell.Active`, `Shell.OnActive`, `Shell.Brand`, `Shell.Divider` và cặp Badge/BadgeInk. Trên High Contrast, shell ánh xạ màu sang palette của Windows. Hàng menu có nền hover, nền chọn, phản hồi nhấn và viền focus. Trạng thái chọn chỉ tăng độ đậm chữ. Thẻ tài khoản dùng chung bố cục, màu và kích thước.

**Tạo giao diện mới.** Dùng `Clinic.Window` trên Window dẫn xuất, kể cả dialog WPF. Popup, ContextMenu, ToolTip, thành phần bảng và các control văn bản có style font mặc định. Các nút dùng `Clinic.Button.Primary`, `Clinic.Button.Secondary` hoặc `Clinic.Button.Danger`. Nút thường vẫn có `Clinic.Button`. Dùng `Clinic.TextBox`, `Clinic.PasswordBox`, `Clinic.ComboBox`, `Clinic.DatePicker` cho ô nhập có validation, `Clinic.CheckBox`, `Clinic.RadioButton`, `Clinic.Label`, `Clinic.DataGrid` và `Clinic.Card` cho thành phần tương ứng. Giữ font đặc thù khi một biểu tượng được mã hóa bằng glyph. Dialog hệ điều hành như MessageBox dùng giao diện của Windows.

```xml
<Border Style="{StaticResource Clinic.Card}" Margin="{StaticResource Clinic.Space.SM}">
    <StackPanel>
        <TextBlock Text="Thông tin bệnh nhân" Style="{StaticResource Clinic.Text.SectionTitle}" />
        <TextBox Style="{StaticResource Clinic.TextBox}" />
        <Button Content="Lưu" Command="{Binding SaveCommand}" Style="{StaticResource Clinic.Button.Primary}" />
    </StackPanel>
</Border>
```

**Khác biệt với Figma và phạm vi Login.** Shell giữ kích thước Header, Aside, Footer và icon nhận diện. Be Vietnam Pro thay cho chữ serif trong thiết kế gốc. Admin, Bác sĩ và Lễ tân dùng cùng mật độ menu và thẻ tài khoản. Khi tích hợp `feature/ui-login`, bỏ FontFamily cục bộ che khuất `Clinic.Font.Family` trong `LoginView.xaml`, ánh xạ các cỡ 10/11/12/15 và độ đậm sang token, kiểm tra lại LineHeight 12, nút và ô mật khẩu dưới DPI lớn. Nhánh shell hiện chỉ chứa màn hình khung và placeholder.

## Gắn một View nghiệp vụ

Tạo UserControl và ViewModel của module. View nhận DataContext từ DataTemplate. Ví dụ dưới đây dùng các kiểu minh họa của module Bệnh nhân để thay đúng placeholder có ID `patients`. Các ID còn lại tiếp tục hiển thị placeholder.

```csharp
var shell = new MainViewModel(ShellRole.Receptionist, displayName,
    item => item.Id == "patients" ? new PatientsViewModel(patientService) : item);
var window = new MainWindow(shell);
```

Khai báo namespace của ViewModel và View tương ứng, rồi thêm template sau vào resource của cửa sổ hoặc dictionary của module mà cửa sổ nạp.

```xml
<DataTemplate DataType="{x:Type patientVm:PatientsViewModel}">
    <patientViews:PatientsView />
</DataTemplate>
```

Nếu cần thêm một điểm điều hướng mới, thêm ID, nhãn và icon vào menu của vai trò đã được duyệt rồi bổ sung xử lý ID ở nơi tạo shell. Mỗi lần chọn mục, hàm phân giải được gọi lại. Nơi tích hợp quyết định vòng đời của ViewModel nếu phân hệ cần giữ dữ liệu nhập dở.

## Điểm tích hợp cho PMP

Tại HEAD nền `bd7cc0b`, UI Foundation đã vào main. Login nằm trên nhánh riêng và ứng dụng vẫn mở `MainWindow.xaml`. Khi tích hợp, giữ Login làm cửa sổ đầu vào. Sau khi luồng xác thực trả về phiên hợp lệ, ánh xạ vai trò sang `ShellRole`, truyền tên hiển thị và bộ phân giải module vào `MainViewModel`, gán cửa sổ shell mới cho `Application.Current.MainWindow`, mở shell rồi mới đóng Login. Từ chối vai trò không xác định theo hợp đồng của tầng xác thực.

PMP cần cung cấp hợp đồng phiên, kiểm tra quyền khi truy cập dữ liệu hoặc thực thi nghiệp vụ và lệnh đăng xuất. Nút đăng xuất hiện ở trạng thái vô hiệu hóa đến khi có hợp đồng này. Danh sách menu chỉ điều khiển những mục được trình bày cho người dùng. Khi kết hợp nhánh Login, đối chiếu những thay đổi của hai nhánh ở MainWindow để giữ cả hai giao diện.
