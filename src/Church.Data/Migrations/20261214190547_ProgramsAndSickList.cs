using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Church.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProgramsAndSickList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SickListEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PersonName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    SendCardsTo = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ReviewOn = table.Column<DateOnly>(type: "date", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    PersonKey = table.Column<string>(type: "nvarchar(460)", maxLength: 460, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SickListEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WeeklyPrograms",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Theme = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Speaker = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OrderOfService = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: true),
                    Announcements = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: true),
                    IsDraft = table.Column<bool>(type: "bit", nullable: false),
                    PdfKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    PdfBytes = table.Column<long>(type: "bigint", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklyPrograms", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SickListEntries_IsActive_ReviewOn",
                table: "SickListEntries",
                columns: new[] { "IsActive", "ReviewOn" });

            migrationBuilder.CreateIndex(
                name: "IX_SickListEntries_PersonKey",
                table: "SickListEntries",
                column: "PersonKey",
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_SickListEntries_RequestId",
                table: "SickListEntries",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyPrograms_IsDraft_ServiceDate",
                table: "WeeklyPrograms",
                columns: new[] { "IsDraft", "ServiceDate" });

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyPrograms_RequestId",
                table: "WeeklyPrograms",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyPrograms_ServiceDate",
                table: "WeeklyPrograms",
                column: "ServiceDate",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SickListEntries");

            migrationBuilder.DropTable(
                name: "WeeklyPrograms");
        }
    }
}
