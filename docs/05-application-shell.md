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

Ba vai trò dùng chung khung. Lễ tân có bốn mục và Bác sĩ có ba mục, trong đó khám bệnh và kê đơn xuất hiện cùng một mục. Admin có mười mục. Màu mục đang chọn của Admin và Lễ tân là `#1971C2`, của Bác sĩ là `#00589E`. Xem [frame Lễ tân](https://www.figma.com/design/kFnXHG8jvkJJEjmDlgmfc0/IT008---Clinic-Management?node-id=12-7349) và [frame Bác sĩ](https://www.figma.com/design/kFnXHG8jvkJJEjmDlgmfc0/IT008---Clinic-Management?node-id=12-4460).

Một số frame Admin có Header 32 hoặc Sidebar bắt đầu ở tọa độ khác. MainWindow giữ kích thước của Tổng quan khi đổi phân hệ để nội dung và vùng điều hướng đứng yên. Cửa sổ mở ở 1280 × 800 DIP, cho phép thu đến 640 × 320 DIP và cuộn riêng danh sách mục. Các kích thước khởi động và tối thiểu là quyết định triển khai. Tên trong thẻ tài khoản lấy từ ViewModel. Đồng hồ dùng giờ cục bộ của máy.

## Mã nguồn và tài nguyên

- `MainWindow` ghép `HeaderView`, `SidebarView`, `FooterView` và `ModuleHost` một lần. `WindowChrome` đảm nhiệm vùng kéo và viền đổi kích thước. Các nút Header gọi lệnh cửa sổ WPF.
- `MainViewModel` dùng `ObservableObject` của CommunityToolkit có sẵn. Mỗi `NavigationItem` có ID ổn định, tiêu đề tiếng Việt và biểu tượng. `ListBox.SelectedItem` liên kết hai chiều với `MainViewModel.SelectedItem`. Chuột và bàn phím cùng đi qua setter này.
- ViewModel cập nhật `CurrentPageTitle` và `CurrentViewModel`. `ContentControl` giãn theo phần còn lại và WPF chọn View qua DataTemplate theo kiểu. Khi chưa có module, nội dung là chính `NavigationItem` và dùng chung `ModulePlaceholderView`.
- View mới dùng lại các style như `Clinic.Text.Heading`, `Clinic.Text.Body`, `Clinic.Button` và `Clinic.TextBox`. Kiểm tra tên khóa trong các dictionary ở `Resources`. Các brush và font `Shell.*` chỉ có phạm vi cửa sổ, phục vụ thiết kế Figma và High Contrast. Font ưu tiên Liberation Serif, dự phòng Times New Roman. Icon trong `Assets/Shell` là bản PNG từ các asset tương ứng của Figma.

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
