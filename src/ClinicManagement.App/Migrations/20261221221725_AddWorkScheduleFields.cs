using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicManagement.App.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkScheduleFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WorkShift_DoctorId",
                table: "WorkShift");

            migrationBuilder.DropIndex(
                name: "IX_DoctorAvailability_DoctorId",
                table: "DoctorAvailability");

            migrationBuilder.AddColumn<string>(
                name: "ChangeRequestReason",
                table: "WorkShift",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "DoctorAvailability",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RejectReason",
                table: "DoctorAvailability",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            // Model cũ khởi tạo DoctorAvailability.Status = "Pending"; chuẩn mới dùng AvailabilityStatuses.Pending ("Chờ duyệt").
            migrationBuilder.Sql("UPDATE [DoctorAvailability] SET [Status] = N'Chờ duyệt' WHERE [Status] = N'Pending';");

            migrationBuilder.CreateIndex(
                name: "IX_WorkShift_DoctorId_WorkDate",
                table: "WorkShift",
                columns: new[] { "DoctorId", "WorkDate" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkShift_TimeRange",
                table: "WorkShift",
                sql: "[EndTime] > [StartTime]");

            migrationBuilder.CreateIndex(
                name: "IX_DoctorAvailability_DoctorId_WorkDate",
                table: "DoctorAvailability",
                columns: new[] { "DoctorId", "WorkDate" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_DoctorAvailability_TimeRange",
                table: "DoctorAvailability",
                sql: "[EndTime] > [StartTime]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [DoctorAvailability] SET [Status] = N'Pending' WHERE [Status] = N'Chờ duyệt';");

            migrationBuilder.DropIndex(
                name: "IX_WorkShift_DoctorId_WorkDate",
                table: "WorkShift");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkShift_TimeRange",
                table: "WorkShift");

            migrationBuilder.DropIndex(
                name: "IX_DoctorAvailability_DoctorId_WorkDate",
                table: "DoctorAvailability");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DoctorAvailability_TimeRange",
                table: "DoctorAvailability");

            migrationBuilder.DropColumn(
                name: "ChangeRequestReason",
                table: "WorkShift");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "DoctorAvailability");

            migrationBuilder.DropColumn(
                name: "RejectReason",
                table: "DoctorAvailability");

            migrationBuilder.CreateIndex(
                name: "IX_WorkShift_DoctorId",
                table: "WorkShift",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_DoctorAvailability_DoctorId",
                table: "DoctorAvailability",
                column: "DoctorId");
        }
    }
}
