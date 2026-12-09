using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberBooking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowWalkInsWithoutPhone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Customers_ShopId_Phone",
                table: "Customers");

            migrationBuilder.AlterColumn<string>(
                name: "Phone",
                table: "Customers",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);

            migrationBuilder.CreateIndex(
                name: "IX_Customers_ShopId_Phone",
                table: "Customers",
                columns: new[] { "ShopId", "Phone" },
                unique: true,
                filter: "[Phone] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Walk-ins without a phone would all become "" and break the unique index: give each its own placeholder.
            migrationBuilder.Sql("UPDATE [Customers] SET [Phone] = CONCAT('walk-in-', [Id]) WHERE [Phone] IS NULL;");

            migrationBuilder.DropIndex(
                name: "IX_Customers_ShopId_Phone",
                table: "Customers");

            migrationBuilder.AlterColumn<string>(
                name: "Phone",
                table: "Customers",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Customers_ShopId_Phone",
                table: "Customers",
                columns: new[] { "ShopId", "Phone" },
                unique: true);
        }
    }
}
