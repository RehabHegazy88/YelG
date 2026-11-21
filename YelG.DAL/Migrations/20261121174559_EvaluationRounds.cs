using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YelG.DAL.Migrations
{
    /// <inheritdoc />
    public partial class EvaluationRounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Evaluations_CompanyId_ReviewerId",
                table: "Evaluations");

            migrationBuilder.AddColumn<long>(
                name: "RoundId",
                table: "Evaluations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "EvaluationRounds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<long>(type: "bigint", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AddedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastModifiedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Deleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleteDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AddedBy_PersonID = table.Column<long>(type: "bigint", nullable: false),
                    ModifiedBy_PersonID = table.Column<long>(type: "bigint", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EvaluationRounds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EvaluationRounds_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EvaluationRounds_Users_AddedBy_PersonID",
                        column: x => x.AddedBy_PersonID,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EvaluationRounds_Users_ModifiedBy_PersonID",
                        column: x => x.ModifiedBy_PersonID,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Everything evaluated so far is each company's first round: give every company its round 1 and put
            // its evaluations (deleted ones too, the foreign key needs them) in it, before the key and index exist.
            migrationBuilder.Sql(@"
INSERT INTO [EvaluationRounds] ([CompanyId], [Number], [Title], [OpenedAt], [AddedDate], [LastModifiedDate], [Deleted], [AddedBy_PersonID], [Notes])
SELECT c.[Id], 1, N'التقييم الأولي', TODATETIMEOFFSET(c.[AddedDate], 0), c.[AddedDate], c.[AddedDate], 0, c.[AddedBy_PersonID], N''
FROM [Companies] c;

UPDATE e SET e.[RoundId] = r.[Id]
FROM [Evaluations] e
JOIN [EvaluationRounds] r ON r.[CompanyId] = e.[CompanyId] AND r.[Number] = 1;");

            migrationBuilder.CreateIndex(
                name: "IX_Evaluations_CompanyId_ReviewerId",
                table: "Evaluations",
                columns: new[] { "CompanyId", "ReviewerId" });

            migrationBuilder.CreateIndex(
                name: "IX_Evaluations_RoundId_ReviewerId",
                table: "Evaluations",
                columns: new[] { "RoundId", "ReviewerId" },
                unique: true,
                filter: "[Deleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_EvaluationRounds_AddedBy_PersonID",
                table: "EvaluationRounds",
                column: "AddedBy_PersonID");

            migrationBuilder.CreateIndex(
                name: "IX_EvaluationRounds_CompanyId_Number",
                table: "EvaluationRounds",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EvaluationRounds_ModifiedBy_PersonID",
                table: "EvaluationRounds",
                column: "ModifiedBy_PersonID");

            migrationBuilder.AddForeignKey(
                name: "FK_Evaluations_EvaluationRounds_RoundId",
                table: "Evaluations",
                column: "RoundId",
                principalTable: "EvaluationRounds",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Evaluations_EvaluationRounds_RoundId",
                table: "Evaluations");

            migrationBuilder.DropTable(
                name: "EvaluationRounds");

            migrationBuilder.DropIndex(
                name: "IX_Evaluations_CompanyId_ReviewerId",
                table: "Evaluations");

            migrationBuilder.DropIndex(
                name: "IX_Evaluations_RoundId_ReviewerId",
                table: "Evaluations");

            migrationBuilder.DropColumn(
                name: "RoundId",
                table: "Evaluations");

            migrationBuilder.CreateIndex(
                name: "IX_Evaluations_CompanyId_ReviewerId",
                table: "Evaluations",
                columns: new[] { "CompanyId", "ReviewerId" },
                unique: true,
                filter: "[Deleted] = 0");
        }
    }
}
