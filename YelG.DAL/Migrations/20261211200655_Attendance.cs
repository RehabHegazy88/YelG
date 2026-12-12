using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YelG.DAL.Migrations
{
    /// <inheritdoc />
    public partial class Attendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AttendanceRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    WorkDay = table.Column<DateOnly>(type: "date", nullable: false),
                    Place = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<long>(type: "bigint", nullable: true),
                    PlaceName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    CheckInAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CheckInLatitude = table.Column<double>(type: "float", nullable: true),
                    CheckInLongitude = table.Column<double>(type: "float", nullable: true),
                    CheckInAccuracy = table.Column<double>(type: "float", nullable: true),
                    CheckOutAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CheckOutLatitude = table.Column<double>(type: "float", nullable: true),
                    CheckOutLongitude = table.Column<double>(type: "float", nullable: true),
                    CheckOutAccuracy = table.Column<double>(type: "float", nullable: true),
                    CorrectedById = table.Column<long>(type: "bigint", nullable: true),
                    CorrectedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CorrectionReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    AddedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastModifiedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Deleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleteDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AddedBy_PersonID = table.Column<long>(type: "bigint", nullable: false),
                    ModifiedBy_PersonID = table.Column<long>(type: "bigint", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_Users_AddedBy_PersonID",
                        column: x => x.AddedBy_PersonID,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_Users_CorrectedById",
                        column: x => x.CorrectedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_Users_ModifiedBy_PersonID",
                        column: x => x.ModifiedBy_PersonID,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_AddedBy_PersonID",
                table: "AttendanceRecords",
                column: "AddedBy_PersonID");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_CompanyId",
                table: "AttendanceRecords",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_CorrectedById",
                table: "AttendanceRecords",
                column: "CorrectedById");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_ModifiedBy_PersonID",
                table: "AttendanceRecords",
                column: "ModifiedBy_PersonID");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_WorkDay_UserId",
                table: "AttendanceRecords",
                columns: new[] { "WorkDay", "UserId" });

            migrationBuilder.CreateIndex(
                name: "UX_AttendanceRecords_OpenPerDay",
                table: "AttendanceRecords",
                columns: new[] { "UserId", "WorkDay" },
                unique: true,
                filter: "[CheckOutAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceRecords");
        }
    }
}
