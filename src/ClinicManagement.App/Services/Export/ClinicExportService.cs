using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using ClinicManagement.App.Services.Catalogs;
using ClinicManagement.App.Services.Dashboard;
using ClinicManagement.App.Services.Finance;
using ClinicManagement.App.Services.Patients;
using ClinicManagement.App.Services.Schedules;
using ClinicManagement.App.Services.Staff;
using Microsoft.Win32;

namespace ClinicManagement.App.Services.Export;

/// <summary>
/// Centralizes all CSV (UTF-8 BOM), iCalendar (.ics), and external URL export workflows
/// so App.xaml.cs remains focused strictly on application lifecycle and composition.
/// </summary>
public sealed class ClinicExportService
{
    private readonly Func<Window?> _getOwnerWindow;

    public ClinicExportService(Func<Window?> getOwnerWindow)
    {
        _getOwnerWindow = getOwnerWindow ?? throw new ArgumentNullException(nameof(getOwnerWindow));
    }

    public string? ExportDashboardToCsv(DashboardSnapshot snapshot)
    {
        var sb = new StringBuilder();
        sb.AppendLine("BÁO CÁO TỔNG QUAN HOẠT ĐỘNG PHÒNG KHÁM MEDCLINIC");
        sb.AppendLine($"Kỳ thống kê,{EscapeCsv(snapshot.PeriodDisplayLabel)}");
        sb.AppendLine($"Xuất lúc,{snapshot.GeneratedAt:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine();

        sb.AppendLine("CHỈ SỐ TỔNG QUAN");
        sb.AppendLine("Lượt khám hôm nay,Hoàn tất hôm nay,Đang khám/chờ,Doanh thu hôm nay (VNĐ),Lịch hẹn sắp tới,Tổng doanh thu kỳ (VNĐ),Tổng lượt khám kỳ");
        var k = snapshot.Kpis;
        sb.AppendLine($"{k.TodayVisitsTotal},{k.TodayVisitsCompleted},{k.TodayVisitsInProgress},{k.TodayRevenue:0},{k.UpcomingAppointmentsCount},{k.PeriodTotalRevenue:0},{k.PeriodTotalVisits}");
        sb.AppendLine();

        sb.AppendLine("XU HƯỚNG DOANH THU & LƯỢT KHÁM");
        sb.AppendLine("Mốc thời gian,Số lượt khám,Doanh thu (VNĐ)");
        foreach (var t in snapshot.TrendPoints)
        {
            sb.AppendLine($"{EscapeCsv(t.FullPeriodLabel)},{t.VisitCount},{t.Revenue:0}");
        }
        sb.AppendLine();

        sb.AppendLine("THỐNG KÊ THEO CHUYÊN KHOA");
        sb.AppendLine("Chuyên khoa,Số lượt khám,Tỷ trọng (%),Doanh thu (VNĐ)");
        foreach (var s in snapshot.SpecialtyStats)
        {
            sb.AppendLine($"{EscapeCsv(s.SpecialtyName)},{s.VisitCount},{s.SharePercent:0.0},{s.Revenue:0}");
        }
        sb.AppendLine();

        sb.AppendLine("THỐNG KÊ THEO BÁC SĨ");
        sb.AppendLine("Bác sĩ,Chuyên khoa,Số lượt khám,Tỷ lệ hoàn thành (%),Doanh thu (VNĐ),Trạng thái ca");
        foreach (var d in snapshot.DoctorStats)
        {
            var rate = d.TotalScheduledAppointments > 0 ? (double)d.CompletedAppointments / d.TotalScheduledAppointments * 100.0 : 100.0;
            sb.AppendLine($"{EscapeCsv(d.DoctorName)},{EscapeCsv(d.SpecialtyName)},{d.VisitCount},{rate:0},{d.Revenue:0},{EscapeCsv(d.ShiftStatus)}");
        }
        sb.AppendLine();

        sb.AppendLine("TOP THUỐC KÊ NHIỀU NHẤT");
        sb.AppendLine("Hạng,Tên thuốc,Hoạt chất,Đơn vị,Số lượng kê,Số đơn,Thành tiền (VNĐ),Tồn kho hiện tại");
        foreach (var m in snapshot.TopMedicines)
        {
            sb.AppendLine($"{m.Rank},{EscapeCsv(m.MedicineName)},{EscapeCsv(m.ActiveIngredient)},{EscapeCsv(m.Unit)},{m.TotalQuantityPrescribed},{m.PrescriptionCount},{m.TotalRevenue:0},{m.CurrentStock}");
        }

        var fileName = SaveTextFile(
            title: "Xuất báo cáo tổng quan phòng khám",
            filter: "Excel CSV (*.csv)|*.csv",
            defaultExt: ".csv",
            defaultFileName: $"BaoCaoTongQuan_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            content: sb.ToString(),
            emitUtf8Bom: true);

        return fileName is null ? null : $"Đã xuất báo cáo tổng quan ra file \"{fileName}\".";
    }

    public string? ExportPatientListToCsv(IReadOnlyList<PatientListItem> patients)
    {
        var builder = new StringBuilder();
        builder.AppendLine("MaBN,HoVaTen,NgaySinh,GioiTinh,SoDienThoai,DiaChi,HangKhachHang,PhanLoai,SoLuotKham,MaTheBHYT,HanBHYT,KhamGanNhat,NgayTaiKham");

        foreach (var p in patients)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(p.PatientCode),
                EscapeCsv(p.FullName),
                EscapeCsv(p.DateOfBirth.ToString("dd/MM/yyyy")),
                EscapeCsv(p.Gender),
                EscapeCsv(p.Phone),
                EscapeCsv(p.Address),
                EscapeCsv(p.TierName),
                EscapeCsv(p.IsReturningPatient ? "Bệnh nhân cũ" : "Bệnh nhân mới"),
                p.VisitCount.ToString(),
                EscapeCsv(p.InsuranceCardNumber ?? string.Empty),
                EscapeCsv(p.InsuranceExpiryDate?.ToString("dd/MM/yyyy") ?? string.Empty),
                EscapeCsv(p.LastVisitDate?.ToString("dd/MM/yyyy") ?? string.Empty),
                EscapeCsv(p.NextFollowUpDate?.ToString("dd/MM/yyyy") ?? string.Empty)));
        }

        var fileName = SaveTextFile(
            title: "Xuất danh sách bệnh nhân",
            filter: "Excel CSV (*.csv)|*.csv",
            defaultExt: ".csv",
            defaultFileName: $"DanhSachBenhNhan_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            content: builder.ToString(),
            emitUtf8Bom: true);

        return fileName is null ? null : $"Đã xuất {patients.Count} hồ sơ bệnh nhân ra file \"{fileName}\".";
    }

    public string? ExportSpecialtiesToCsv(IReadOnlyList<SpecialtyItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Mã CK,Tên chuyên khoa,Phí khám (VNĐ),Bác sĩ phụ trách,Số bác sĩ,Số lượt khám,Trạng thái,Mô tả");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.Name),
                item.ConsultationFee.ToString("0"),
                EscapeCsv(item.LeadDoctorName),
                item.DoctorCount.ToString(),
                item.VisitCount.ToString(),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.Description)));
        }

        return SaveCsvFile("Xuất danh mục chuyên khoa", $"MedClinic_ChuyenKhoa_{DateTime.Now:yyyyMMdd_HHmm}.csv", builder.ToString());
    }

    public string? ExportServicesToCsv(IReadOnlyList<ClinicServiceItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Mã DV,Phân loại,Tên dịch vụ,Đơn giá (VNĐ),BHYT,Lượt dùng,Trạng thái,Mô tả");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.Category),
                EscapeCsv(item.Name),
                item.Price.ToString("0"),
                EscapeCsv(item.InsuranceDisplay),
                item.UsageCount.ToString(),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.Description)));
        }

        return SaveCsvFile("Xuất danh mục dịch vụ kỹ thuật", $"MedClinic_DichVu_{DateTime.Now:yyyyMMdd_HHmm}.csv", builder.ToString());
    }

    public string? ExportMedicinesToCsv(IReadOnlyList<MedicineInventoryItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Mã thuốc,Tên thuốc,Hoạt chất,ĐVT,Đơn giá (VNĐ),Tồn kho,Ngưỡng cảnh báo,Tình trạng kho,Giá trị tồn (VNĐ),BHYT,Trạng thái");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.Name),
                EscapeCsv(item.ActiveIngredient),
                EscapeCsv(item.Unit),
                item.Price.ToString("0"),
                item.StockQuantity.ToString(),
                item.LowStockThreshold.ToString(),
                EscapeCsv(item.StockStatusDisplay),
                item.InventoryValue.ToString("0"),
                EscapeCsv(item.InsuranceDisplay),
                EscapeCsv(item.StatusDisplay)));
        }

        return SaveCsvFile("Xuất danh mục thuốc & tồn kho", $"MedClinic_ThuocTonKho_{DateTime.Now:yyyyMMdd_HHmm}.csv", builder.ToString());
    }

    public string? ExportDoctorsToCsv(IReadOnlyList<DoctorListItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Mã BS,Họ và tên,SĐT,Chuyên khoa,Lương cứng (VNĐ),Chia doanh thu (%),Tài khoản,Trạng thái,Ngày vào làm");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.FullName),
                EscapeCsv(item.Phone),
                EscapeCsv(item.SpecialtyName),
                item.BaseSalary.ToString("0"),
                item.RevenueShareRate.ToString("0.##"),
                EscapeCsv(item.AccountDisplay),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.JoinedAtDisplay)));
        }

        return SaveCsvFile("Xuất danh sách bác sĩ chuyên khoa", $"MedClinic_BacSi_{DateTime.Now:yyyyMMdd_HHmm}.csv", builder.ToString());
    }

    public string? ExportStaffMembersToCsv(IReadOnlyList<StaffMemberListItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Mã NV,Họ và tên,SĐT,Vai trò,Tài khoản,Ghi chú,Trạng thái,Ngày tạo");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.Code),
                EscapeCsv(item.FullName),
                EscapeCsv(item.Phone),
                EscapeCsv(item.RoleDisplay),
                EscapeCsv(item.AccountDisplay),
                EscapeCsv(item.Note),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.CreatedAtDisplay)));
        }

        return SaveCsvFile("Xuất danh sách nhân viên", $"MedClinic_NhanVien_{DateTime.Now:yyyyMMdd_HHmm}.csv", builder.ToString());
    }

    public string? ExportWeeklyScheduleToCsv(WeeklyScheduleMatrix matrix)
    {
        static string FormatDayCell(DayScheduleCell cell) =>
            cell.Shifts.Count == 0
                ? string.Empty
                : string.Join(" | ", cell.Shifts.Select(s => $"{s.TimeRangeDisplay} ({s.Status})"));

        var builder = new StringBuilder();
        builder.AppendLine($"Mã BS,Bác sĩ,Chuyên khoa,{string.Join(",", matrix.Headers.Select(h => EscapeCsv($"{h.DayName} ({h.ShortDate})")))}");
        foreach (var row in matrix.Rows)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(row.DoctorCode),
                EscapeCsv(row.DoctorName),
                EscapeCsv(row.SpecialtyName),
                EscapeCsv(FormatDayCell(row.Mon)),
                EscapeCsv(FormatDayCell(row.Tue)),
                EscapeCsv(FormatDayCell(row.Wed)),
                EscapeCsv(FormatDayCell(row.Thu)),
                EscapeCsv(FormatDayCell(row.Fri)),
                EscapeCsv(FormatDayCell(row.Sat)),
                EscapeCsv(FormatDayCell(row.Sun))));
        }

        return SaveCsvFile("Xuất lịch ca làm việc tuần", $"MedClinic_LichCaTuan_{matrix.WeekStart:yyyyMMdd}.csv", builder.ToString());
    }

    public string? ExportDoctorMonthShiftsToIcs(
        IReadOnlyList<WorkShiftItem> shifts,
        string doctorDisplayName,
        int year,
        int month)
    {
        var icsContent = IcsCalendarExportBuilder.BuildIcs(shifts, doctorDisplayName, year, month);
        return SaveTextFile(
            title: "Xuất lịch trực bác sĩ ra Calendar (.ics)",
            filter: "iCalendar (*.ics)|*.ics",
            defaultExt: ".ics",
            defaultFileName: $"MedClinic_LichTruc_{year}{month:D2}.ics",
            content: icsContent,
            emitUtf8Bom: false);
    }

    public string? ExportDiscountsToCsv(IReadOnlyList<DiscountApprovalItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Mã HĐ,Mã BN,Bệnh nhân,Hạng,Bác sĩ,Chuyên khoa,Tổng gốc (VNĐ),BHYT (VNĐ),Giảm hạng (VNĐ),Giảm đề xuất (VNĐ),Dự kiến BN trả (VNĐ),Lý do đề xuất,Trạng thái duyệt,Trạng thái HĐ,Người đề xuất,Thời điểm đề xuất,Người duyệt,Thời điểm duyệt,Ghi chú duyệt");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(item.InvoiceCode),
                EscapeCsv(item.PatientCode),
                EscapeCsv(item.PatientName),
                EscapeCsv(item.PatientTierName),
                EscapeCsv(item.DoctorName),
                EscapeCsv(item.SpecialtyName),
                item.GrossTotal.ToString("0"),
                item.InsuranceAmount.ToString("0"),
                item.TierDiscount.ToString("0"),
                item.ProposedManualDiscount.ToString("0"),
                item.ProjectedPatientPay.ToString("0"),
                EscapeCsv(item.Reason),
                EscapeCsv(item.StatusDisplay),
                EscapeCsv(item.InvoiceStatusDisplay),
                EscapeCsv(item.RequestedByName),
                EscapeCsv(item.RequestedAtDisplay),
                EscapeCsv(item.ReviewedByName ?? string.Empty),
                EscapeCsv(item.ReviewedAtDisplay),
                EscapeCsv(item.ReviewNote ?? string.Empty)));
        }

        return SaveCsvFile("Xuất danh sách đề xuất giảm giá thủ công", $"MedClinic_DuyetGiamGia_{DateTime.Now:yyyyMMdd_HHmm}.csv", builder.ToString());
    }

    public string? ExportDoctorIncomeToCsv(DoctorIncomeReportSnapshot snapshot)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"BÁO CÁO THU NHẬP BÁC SĨ — {snapshot.MonthDisplay}");
        builder.AppendLine($"Tổng bác sĩ,{snapshot.TotalDoctors},Tổng HĐ đã thanh toán,{snapshot.TotalPaidInvoices},Tổng chi trả (VNĐ),{snapshot.GrandTotalIncome:0}");
        builder.AppendLine();
        builder.AppendLine("Mã BS,Bác sĩ,Chuyên khoa,Số HĐ đã TT,Lương cơ bản (VNĐ),Doanh thu chia sẻ (VNĐ),Tỷ lệ chia (%),Hoa hồng (VNĐ),Tổng thu nhập (VNĐ)");
        foreach (var d in snapshot.Doctors)
        {
            builder.AppendLine(string.Join(",",
                EscapeCsv(d.DoctorCode),
                EscapeCsv(d.DoctorName),
                EscapeCsv(d.SpecialtyName),
                d.PaidInvoiceCount.ToString(),
                d.BaseSalary.ToString("0"),
                d.ShareableRevenue.ToString("0"),
                d.RevenueShareRate.ToString("0.##"),
                d.CommissionAmount.ToString("0"),
                d.TotalIncome.ToString("0")));
        }

        return SaveCsvFile("Xuất báo cáo thu nhập bác sĩ", $"MedClinic_BaoCaoThuNhap_{snapshot.Year}{snapshot.Month:D2}.csv", builder.ToString());
    }

    public void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(url)
        {
            UseShellExecute = true
        });
    }

    private string? SaveCsvFile(string title, string defaultFileName, string content) =>
        SaveTextFile(title, "CSV (Excel UTF-8)|*.csv", ".csv", defaultFileName, content, emitUtf8Bom: true);

    private string? SaveTextFile(
        string title,
        string filter,
        string defaultExt,
        string defaultFileName,
        string content,
        bool emitUtf8Bom)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            DefaultExt = defaultExt,
            FileName = defaultFileName
        };

        if (dialog.ShowDialog(_getOwnerWindow()) != true)
        {
            return null;
        }

        File.WriteAllText(dialog.FileName, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: emitUtf8Bom));
        return Path.GetFileName(dialog.FileName);
    }

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
