using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YelG.DAL.Migrations
{
    /// <inheritdoc />
    public partial class CompanyScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Task tracking moves from one evaluation to the company's evaluation round: the scope of work is
            // one per company, built on every evaluation of the round. The column is not renamed, because its
            // values are evaluation ids: each row is moved to its evaluation's round, and where two evaluations
            // of a round tracked the same task, the row changed last is the one kept.
            migrationBuilder.DropForeignKey(
                name: "FK_ScopeItems_Evaluations_EvaluationId",
                table: "ScopeItems");

            migrationBuilder.DropIndex(
                name: "IX_ScopeItems_EvaluationId_TaskTemplateId_IsOptionalService",
                table: "ScopeItems");

            migrationBuilder.AddColumn<long>(
                name: "RoundId",
                table: "ScopeItems",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql(@"
UPDATE s SET s.[RoundId] = e.[RoundId]
FROM [ScopeItems] s
JOIN [Evaluations] e ON e.[Id] = s.[EvaluationId];

DELETE FROM [ScopeItems] WHERE [RoundId] IS NULL;

WITH ranked AS (
    SELECT [Id], ROW_NUMBER() OVER (
        PARTITION BY [RoundId], [TaskTemplateId], [IsOptionalService]
        ORDER BY [Deleted], [LastModifiedDate] DESC, [Id] DESC) AS n
    FROM [ScopeItems])
DELETE FROM [ScopeItems] WHERE [Id] IN (SELECT [Id] FROM ranked WHERE n > 1);");

            migrationBuilder.AlterColumn<long>(
                name: "RoundId",
                table: "ScopeItems",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "EvaluationId",
                table: "ScopeItems");

            migrationBuilder.AddColumn<bool>(
                name: "IsExcluded",
                table: "ScopeItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_ScopeItems_RoundId_TaskTemplateId_IsOptionalService",
                table: "ScopeItems",
                columns: new[] { "RoundId", "TaskTemplateId", "IsOptionalService" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ScopeItems_EvaluationRounds_RoundId",
                table: "ScopeItems",
                column: "RoundId",
                principalTable: "EvaluationRounds",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back gives each round's rows to the first evaluation of the round.
            migrationBuilder.DropForeignKey(
                name: "FK_ScopeItems_EvaluationRounds_RoundId",
                table: "ScopeItems");

            migrationBuilder.DropIndex(
                name: "IX_ScopeItems_RoundId_TaskTemplateId_IsOptionalService",
                table: "ScopeItems");

            migrationBuilder.DropColumn(
                name: "IsExcluded",
                table: "ScopeItems");

            migrationBuilder.AddColumn<long>(
                name: "EvaluationId",
                table: "ScopeItems",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql(@"
UPDATE s SET s.[EvaluationId] = (SELECT MIN(e.[Id]) FROM [Evaluations] e WHERE e.[RoundId] = s.[RoundId])
FROM [ScopeItems] s;

DELETE FROM [ScopeItems] WHERE [EvaluationId] IS NULL;");

            migrationBuilder.AlterColumn<long>(
                name: "EvaluationId",
                table: "ScopeItems",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "RoundId",
                table: "ScopeItems");

            migrationBuilder.CreateIndex(
                name: "IX_ScopeItems_EvaluationId_TaskTemplateId_IsOptionalService",
                table: "ScopeItems",
                columns: new[] { "EvaluationId", "TaskTemplateId", "IsOptionalService" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ScopeItems_Evaluations_EvaluationId",
                table: "ScopeItems",
                column: "EvaluationId",
                principalTable: "Evaluations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
