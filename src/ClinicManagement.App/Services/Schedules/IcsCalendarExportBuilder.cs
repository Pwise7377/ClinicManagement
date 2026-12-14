using System.Text;
using ClinicManagement.App.Services.Settings;

namespace ClinicManagement.App.Services.Schedules;

/// <summary>
/// Generates RFC 5545 iCalendar (.ics) files and 1-click Google Calendar template URLs
/// for doctors to sync their approved monthly work shifts (Asia/Ho_Chi_Minh, UTC+7).
/// </summary>
public static class IcsCalendarExportBuilder
{
    private const string TimeZoneId = "Asia/Ho_Chi_Minh";

    public static string BuildIcs(
        IReadOnlyList<WorkShiftItem> shifts,
        string doctorDisplayName,
        int year,
        int month)
    {
        ArgumentNullException.ThrowIfNull(shifts);

        var sb = new StringBuilder();
        var utcNow = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        var clinicLocation = $"{ClinicPrintProfile.ClinicName} - {ClinicPrintProfile.ClinicAddress}";

        AppendLine(sb, "BEGIN:VCALENDAR");
        AppendLine(sb, "VERSION:2.0");
        AppendLine(sb, "PRODID:-//MedClinic//Lich Truc Bac Si//VI");
        AppendLine(sb, "CALSCALE:GREGORIAN");
        AppendLine(sb, "METHOD:PUBLISH");
        AppendLine(sb, $"X-WR-CALNAME:{EscapeText($"MedClinic — Lịch trực {doctorDisplayName} ({month:D2}/{year})")}");
        AppendLine(sb, $"X-WR-TIMEZONE:{TimeZoneId}");

        // Standard Vietnam timezone block (UTC+07:00, no DST)
        AppendLine(sb, "BEGIN:VTIMEZONE");
        AppendLine(sb, $"TZID:{TimeZoneId}");
        AppendLine(sb, "BEGIN:STANDARD");
        AppendLine(sb, "DTSTART:19700101T000000");
        AppendLine(sb, "TZOFFSETFROM:+0700");
        AppendLine(sb, "TZOFFSETTO:+0700");
        AppendLine(sb, "TZNAME:+07");
        AppendLine(sb, "END:STANDARD");
        AppendLine(sb, "END:VTIMEZONE");

        foreach (var shift in shifts.OrderBy(s => s.WorkDate).ThenBy(s => s.StartTime))
        {
            var startLocal = shift.WorkDate.ToDateTime(shift.StartTime);
            var endLocal = shift.WorkDate.ToDateTime(shift.EndTime);
            var summary = $"[MedClinic] {shift.SessionLabel} — {shift.SpecialtyName}";
            var description =
                $"Bác sĩ: {shift.DoctorName} ({shift.DoctorCode})\n" +
                $"Chuyên khoa: {shift.SpecialtyName}\n" +
                $"Trạng thái: {shift.Status}\n" +
                $"Lịch hẹn hiện có: {shift.BookedAppointmentsCount}/{shift.TotalSlotCapacity}\n" +
                $"Duyệt bởi: {shift.ApprovedByName}\n" +
                $"Hotline phòng khám: {ClinicPrintProfile.ClinicPhone}";

            AppendLine(sb, "BEGIN:VEVENT");
            AppendLine(sb, $"UID:medclinic-shift-{shift.ShiftId}-{shift.WorkDate:yyyyMMdd}@medclinic.local");
            AppendLine(sb, $"DTSTAMP:{utcNow}");
            AppendLine(sb, $"DTSTART;TZID={TimeZoneId}:{startLocal:yyyyMMdd'T'HHmmss}");
            AppendLine(sb, $"DTEND;TZID={TimeZoneId}:{endLocal:yyyyMMdd'T'HHmmss}");
            AppendLine(sb, $"SUMMARY:{EscapeText(summary)}");
            AppendLine(sb, $"LOCATION:{EscapeText(clinicLocation)}");
            AppendLine(sb, $"DESCRIPTION:{EscapeText(description)}");
            AppendLine(sb, shift.IsApproved ? "STATUS:CONFIRMED" : "STATUS:TENTATIVE");

            // 30-minute reminder alarm before shift starts
            AppendLine(sb, "BEGIN:VALARM");
            AppendLine(sb, "ACTION:DISPLAY");
            AppendLine(sb, $"DESCRIPTION:{EscapeText($"Nhắc lịch trực MedClinic ({shift.TimeRangeDisplay}) sau 30 phút")}");
            AppendLine(sb, "TRIGGER:-PT30M");
            AppendLine(sb, "END:VALARM");

            AppendLine(sb, "END:VEVENT");
        }

        AppendLine(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    public static string BuildGoogleCalendarUrl(WorkShiftItem shift)
    {
        ArgumentNullException.ThrowIfNull(shift);

        var startLocal = shift.WorkDate.ToDateTime(shift.StartTime);
        var endLocal = shift.WorkDate.ToDateTime(shift.EndTime);
        var dates = $"{startLocal:yyyyMMdd'T'HHmmss}/{endLocal:yyyyMMdd'T'HHmmss}";
        var title = $"[MedClinic] {shift.SessionLabel} — {shift.SpecialtyName}";
        var location = $"{ClinicPrintProfile.ClinicName}, {ClinicPrintProfile.ClinicAddress}";
        var details =
            $"Bác sĩ: {shift.DoctorName} ({shift.DoctorCode})\n" +
            $"Khung giờ: {shift.TimeRangeDisplay} ({shift.DurationDisplay})\n" +
            $"Lịch hẹn hiện có: {shift.BookedAppointmentsCount}/{shift.TotalSlotCapacity}\n" +
            $"Duyệt bởi: {shift.ApprovedByName}";

        return "https://calendar.google.com/calendar/render?action=TEMPLATE" +
               $"&text={Uri.EscapeDataString(title)}" +
               $"&dates={Uri.EscapeDataString(dates)}" +
               $"&ctz={Uri.EscapeDataString(TimeZoneId)}" +
               $"&location={Uri.EscapeDataString(location)}" +
               $"&details={Uri.EscapeDataString(details)}";
    }

    private static void AppendLine(StringBuilder sb, string line)
    {
        sb.Append(line);
        sb.Append("\r\n");
    }

    private static string EscapeText(string value) =>
        (value ?? string.Empty)
            .Replace("\\", "\\\\")
            .Replace(";", "\\;")
            .Replace(",", "\\,")
            .Replace("\r\n", "\\n")
            .Replace("\n", "\\n");
}
