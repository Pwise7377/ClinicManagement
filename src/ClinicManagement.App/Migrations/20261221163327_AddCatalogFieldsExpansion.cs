using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicManagement.App.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogFieldsExpansion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "StockEntry",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Specialty",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LeadDoctorName",
                table: "Specialty",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Service",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Service",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastRestockedAt",
                table: "Medicine",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LowStockThreshold",
                table: "Medicine",
                type: "int",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.UpdateData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 1,
                columns: new[] { "LastRestockedAt", "LowStockThreshold" },
                values: new object[] { null, 100 });

            migrationBuilder.UpdateData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 2,
                columns: new[] { "LastRestockedAt", "LowStockThreshold" },
                values: new object[] { null, 50 });

            migrationBuilder.UpdateData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 3,
                columns: new[] { "LastRestockedAt", "LowStockThreshold" },
                values: new object[] { null, 40 });

            migrationBuilder.UpdateData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 4,
                columns: new[] { "LastRestockedAt", "LowStockThreshold" },
                values: new object[] { null, 200 });

            migrationBuilder.UpdateData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 5,
                columns: new[] { "LastRestockedAt", "LowStockThreshold" },
                values: new object[] { null, 40 });

            migrationBuilder.UpdateData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 1,
                columns: new[] { "Category", "Description" },
                values: new object[] { "Xét nghiệm", "" });

            migrationBuilder.UpdateData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 2,
                columns: new[] { "Category", "Description" },
                values: new object[] { "Chẩn đoán hình ảnh", "" });

            migrationBuilder.UpdateData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 3,
                columns: new[] { "Category", "Description" },
                values: new object[] { "Chẩn đoán hình ảnh", "" });

            migrationBuilder.UpdateData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 4,
                columns: new[] { "Category", "Description" },
                values: new object[] { "Chẩn đoán hình ảnh", "" });

            migrationBuilder.UpdateData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 5,
                columns: new[] { "Category", "Description" },
                values: new object[] { "Khám chuyên sâu", "" });

            migrationBuilder.UpdateData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 1,
                columns: new[] { "Description", "LeadDoctorName" },
                values: new object[] { "", "" });

            migrationBuilder.UpdateData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 2,
                columns: new[] { "Description", "LeadDoctorName" },
                values: new object[] { "", "" });

            migrationBuilder.UpdateData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 3,
                columns: new[] { "Description", "LeadDoctorName" },
                values: new object[] { "", "" });

            migrationBuilder.UpdateData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 4,
                columns: new[] { "Description", "LeadDoctorName" },
                values: new object[] { "", "" });

            migrationBuilder.UpdateData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 5,
                columns: new[] { "Description", "LeadDoctorName" },
                values: new object[] { "", "" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Note",
                table: "StockEntry");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Specialty");

            migrationBuilder.DropColumn(
                name: "LeadDoctorName",
                table: "Specialty");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Service");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Service");

            migrationBuilder.DropColumn(
                name: "LastRestockedAt",
                table: "Medicine");

            migrationBuilder.DropColumn(
                name: "LowStockThreshold",
                table: "Medicine");
        }
    }
}
