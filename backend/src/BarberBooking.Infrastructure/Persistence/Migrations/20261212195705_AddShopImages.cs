using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberBooking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddShopImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HeroImageId",
                table: "Shops",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LogoImageId",
                table: "Shops",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LogoMarkImageId",
                table: "Shops",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Shops_HeroImageId",
                table: "Shops",
                column: "HeroImageId");

            migrationBuilder.CreateIndex(
                name: "IX_Shops_LogoImageId",
                table: "Shops",
                column: "LogoImageId");

            migrationBuilder.CreateIndex(
                name: "IX_Shops_LogoMarkImageId",
                table: "Shops",
                column: "LogoMarkImageId");

            migrationBuilder.AddForeignKey(
                name: "FK_Shops_UploadedImages_HeroImageId",
                table: "Shops",
                column: "HeroImageId",
                principalTable: "UploadedImages",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Shops_UploadedImages_LogoImageId",
                table: "Shops",
                column: "LogoImageId",
                principalTable: "UploadedImages",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Shops_UploadedImages_LogoMarkImageId",
                table: "Shops",
                column: "LogoMarkImageId",
                principalTable: "UploadedImages",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Shops_UploadedImages_HeroImageId",
                table: "Shops");

            migrationBuilder.DropForeignKey(
                name: "FK_Shops_UploadedImages_LogoImageId",
                table: "Shops");

            migrationBuilder.DropForeignKey(
                name: "FK_Shops_UploadedImages_LogoMarkImageId",
                table: "Shops");

            migrationBuilder.DropIndex(
                name: "IX_Shops_HeroImageId",
                table: "Shops");

            migrationBuilder.DropIndex(
                name: "IX_Shops_LogoImageId",
                table: "Shops");

            migrationBuilder.DropIndex(
                name: "IX_Shops_LogoMarkImageId",
                table: "Shops");

            migrationBuilder.DropColumn(
                name: "HeroImageId",
                table: "Shops");

            migrationBuilder.DropColumn(
                name: "LogoImageId",
                table: "Shops");

            migrationBuilder.DropColumn(
                name: "LogoMarkImageId",
                table: "Shops");
        }
    }
}
