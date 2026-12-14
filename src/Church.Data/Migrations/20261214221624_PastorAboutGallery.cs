using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Church.Data.Migrations
{
    /// <inheritdoc />
    public partial class PastorAboutGallery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MemberCount",
                table: "SiteSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PastorAbout",
                table: "SiteSettings",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GalleryPhotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ImageKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Caption = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GalleryPhotos", x => x.Id);
                });

            migrationBuilder.UpdateData(
                table: "SiteSettings",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "MemberCount", "PastorAbout" },
                values: new object[] { null, null });

            migrationBuilder.CreateIndex(
                name: "IX_GalleryPhotos_RequestId",
                table: "GalleryPhotos",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GalleryPhotos_SortOrder_CreatedUtc",
                table: "GalleryPhotos",
                columns: new[] { "SortOrder", "CreatedUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GalleryPhotos");

            migrationBuilder.DropColumn(
                name: "MemberCount",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "PastorAbout",
                table: "SiteSettings");
        }
    }
}
