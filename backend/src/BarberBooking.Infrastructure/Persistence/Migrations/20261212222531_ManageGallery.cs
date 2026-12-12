using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberBooking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManageGallery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_GalleryImages_ShopId",
                table: "GalleryImages");

            migrationBuilder.AlterColumn<string>(
                name: "Url",
                table: "GalleryImages",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500);

            migrationBuilder.AddColumn<string>(
                name: "CreatedBy",
                table: "GalleryImages",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedUtc",
                table: "GalleryImages",
                type: "datetime2",
                nullable: false,
                // Existing rows (seed placeholders) get the migration time; new rows always carry their own value.
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.AddColumn<DateTime>(
                name: "PeoplePermissionConfirmedUtc",
                table: "GalleryImages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UploadedImageId",
                table: "GalleryImages",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_GalleryImages_ShopId_SortOrder",
                table: "GalleryImages",
                columns: new[] { "ShopId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_GalleryImages_UploadedImageId",
                table: "GalleryImages",
                column: "UploadedImageId",
                unique: true,
                filter: "[UploadedImageId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GalleryImages_Source",
                table: "GalleryImages",
                sql: "[Url] IS NOT NULL OR [UploadedImageId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_GalleryImages_UploadedImages_UploadedImageId",
                table: "GalleryImages",
                column: "UploadedImageId",
                principalTable: "UploadedImages",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Url becomes required again: uploaded photos (no Url) cannot stay. Their files remain in the media
            // folder; the image rows are removed too.
            migrationBuilder.Sql("DELETE FROM [GalleryImages] WHERE [Url] IS NULL;");
            migrationBuilder.Sql("DELETE FROM [UploadedImages] WHERE [Purpose] = 'Gallery';");

            migrationBuilder.DropForeignKey(
                name: "FK_GalleryImages_UploadedImages_UploadedImageId",
                table: "GalleryImages");

            migrationBuilder.DropIndex(
                name: "IX_GalleryImages_ShopId_SortOrder",
                table: "GalleryImages");

            migrationBuilder.DropIndex(
                name: "IX_GalleryImages_UploadedImageId",
                table: "GalleryImages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_GalleryImages_Source",
                table: "GalleryImages");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                table: "GalleryImages");

            migrationBuilder.DropColumn(
                name: "CreatedUtc",
                table: "GalleryImages");

            migrationBuilder.DropColumn(
                name: "PeoplePermissionConfirmedUtc",
                table: "GalleryImages");

            migrationBuilder.DropColumn(
                name: "UploadedImageId",
                table: "GalleryImages");

            migrationBuilder.AlterColumn<string>(
                name: "Url",
                table: "GalleryImages",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_GalleryImages_ShopId",
                table: "GalleryImages",
                column: "ShopId");
        }
    }
}
