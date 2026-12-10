using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ClinicManagement.App.Migrations
{
    /// <inheritdoc />
    public partial class SeedLookupData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "InsuranceLevel",
                columns: new[] { "LevelId", "CoveragePercent", "Name" },
                values: new object[,]
                {
                    { 1, 100m, "Hạng A" },
                    { 2, 80m, "Hạng B" },
                    { 3, 50m, "Hạng C" }
                });

            migrationBuilder.InsertData(
                table: "Medicine",
                columns: new[] { "MedicineId", "ActiveIngredient", "IsActive", "IsInsuranceCovered", "Name", "Price", "StockQuantity", "Unit" },
                values: new object[,]
                {
                    { 1, "Paracetamol", true, true, "Paracetamol 500mg", 2000m, 1000, "Viên" },
                    { 2, "Amoxicillin", true, true, "Amoxicillin 500mg", 5000m, 500, "Viên" },
                    { 3, "Omeprazole", true, false, "Omeprazole 20mg", 8000m, 300, "Viên" },
                    { 4, "Ascorbic Acid", true, false, "Vitamin C 500mg", 1000m, 2000, "Viên" },
                    { 5, "Loratadine", true, true, "Loratadine 10mg", 3000m, 400, "Viên" }
                });

            migrationBuilder.InsertData(
                table: "PatientTier",
                columns: new[] { "TierId", "DiscountPercent", "Name" },
                values: new object[,]
                {
                    { 1, 0m, "Thường" },
                    { 2, 5m, "VIP" },
                    { 3, 10m, "VVIP" }
                });

            migrationBuilder.InsertData(
                table: "Service",
                columns: new[] { "ServiceId", "IsActive", "IsInsuranceCovered", "Name", "Price" },
                values: new object[,]
                {
                    { 1, true, true, "Xét nghiệm máu tổng quát", 150000m },
                    { 2, true, true, "Siêu âm ổ bụng", 200000m },
                    { 3, true, true, "Chụp X-quang ngực", 180000m },
                    { 4, true, true, "Điện tâm đồ", 100000m },
                    { 5, true, false, "Khám tai mũi họng", 120000m }
                });

            migrationBuilder.InsertData(
                table: "Specialty",
                columns: new[] { "SpecialtyId", "ConsultationFee", "IsActive", "Name" },
                values: new object[,]
                {
                    { 1, 200000m, true, "Nội tổng quát" },
                    { 2, 250000m, true, "Nhi khoa" },
                    { 3, 350000m, true, "Tim mạch" },
                    { 4, 250000m, true, "Răng-Hàm-Mặt" },
                    { 5, 250000m, true, "Mắt" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "InsuranceLevel",
                keyColumn: "LevelId",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "InsuranceLevel",
                keyColumn: "LevelId",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "InsuranceLevel",
                keyColumn: "LevelId",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "Medicine",
                keyColumn: "MedicineId",
                keyValue: 5);

            migrationBuilder.DeleteData(
                table: "PatientTier",
                keyColumn: "TierId",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "PatientTier",
                keyColumn: "TierId",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "PatientTier",
                keyColumn: "TierId",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "Service",
                keyColumn: "ServiceId",
                keyValue: 5);

            migrationBuilder.DeleteData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "Specialty",
                keyColumn: "SpecialtyId",
                keyValue: 5);
        }
    }
}
