using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtacMonitor.Data.Migrations;

/// <inheritdoc />
public partial class _20261207131421_EtaEvaluations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EtaEvaluations",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                RouteId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                StopId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                PredictedAt = table.Column<long>(type: "INTEGER", nullable: false),
                HorizonSec = table.Column<int>(type: "INTEGER", nullable: false),
                ErrorSec = table.Column<float>(type: "REAL", nullable: false),
                InInterval = table.Column<bool>(type: "INTEGER", nullable: false),
                Live = table.Column<bool>(type: "INTEGER", nullable: false),
                DayType = table.Column<byte>(type: "INTEGER", nullable: false),
                Hour = table.Column<byte>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EtaEvaluations", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EtaEvaluations_PredictedAt",
            table: "EtaEvaluations",
            column: "PredictedAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EtaEvaluations");
    }
}
