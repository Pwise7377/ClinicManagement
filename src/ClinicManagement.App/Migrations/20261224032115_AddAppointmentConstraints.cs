using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicManagement.App.Migrations
{
    /// <inheritdoc />
    public partial class AddAppointmentConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Appointment_DoctorId",
                table: "Appointment");

            migrationBuilder.DropIndex(
                name: "IX_Appointment_PatientId",
                table: "Appointment");

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_DoctorId_StartTime",
                table: "Appointment",
                columns: new[] { "DoctorId", "StartTime" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_PatientId_StartTime",
                table: "Appointment",
                columns: new[] { "PatientId", "StartTime" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointment_TimeRange",
                table: "Appointment",
                sql: "[EndTime] > [StartTime]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Appointment_DoctorId_StartTime",
                table: "Appointment");

            migrationBuilder.DropIndex(
                name: "IX_Appointment_PatientId_StartTime",
                table: "Appointment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointment_TimeRange",
                table: "Appointment");

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_DoctorId",
                table: "Appointment",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_PatientId",
                table: "Appointment",
                column: "PatientId");
        }
    }
}
