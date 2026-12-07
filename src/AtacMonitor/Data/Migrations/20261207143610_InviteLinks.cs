using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtacMonitor.Data.Migrations;

/// <summary>
/// Inviti validi per più persone, inviti via email e storico delle registrazioni.
/// Scritta a mano: EF scambiava le colonne rimosse (UsedById, UsedAt) per colonne rinominate,
/// mentre i loro dati vanno spostati nella nuova tabella InviteRedemptions.
/// </summary>
public partial class _20261207143610_InviteLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "MaxUses",
            table: "Invites",
            type: "INTEGER",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "UseCount",
            table: "Invites",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "Email",
            table: "Invites",
            type: "TEXT",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MailingList",
            table: "Invites",
            type: "TEXT",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "RevokedAt",
            table: "Invites",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "EmailSentAt",
            table: "Invites",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EmailError",
            table: "Invites",
            type: "TEXT",
            maxLength: 300,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "InviteRedemptions",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                InviteCode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                UserId = table.Column<string>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                RedeemedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InviteRedemptions", x => x.Id);
                table.ForeignKey(
                    name: "FK_InviteRedemptions_Invites_InviteCode",
                    column: x => x.InviteCode,
                    principalTable: "Invites",
                    principalColumn: "Code",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InviteRedemptions_InviteCode",
            table: "InviteRedemptions",
            column: "InviteCode");

        // Gli inviti già usati diventano registrazioni (l'email è quella attuale dell'account, se esiste ancora).
        migrationBuilder.Sql("""
            INSERT INTO "InviteRedemptions" ("InviteCode", "UserId", "Email", "RedeemedAt")
            SELECT i."Code", i."UsedById", COALESCE(u."Email", ''), COALESCE(i."UsedAt", i."CreatedAt")
            FROM "Invites" AS i LEFT JOIN "AspNetUsers" AS u ON u."Id" = i."UsedById"
            WHERE i."UsedById" IS NOT NULL;
            """);
        migrationBuilder.Sql("""UPDATE "Invites" SET "UseCount" = 1 WHERE "UsedById" IS NOT NULL;""");

        // DROP COLUMN nativo (SQLite 3.35+) invece della ricostruzione della tabella che EF userebbe:
        // così tutta la migrazione resta in un'unica transazione.
        migrationBuilder.Sql("""ALTER TABLE "Invites" DROP COLUMN "UsedById";""");
        migrationBuilder.Sql("""ALTER TABLE "Invites" DROP COLUMN "UsedAt";""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "UsedById",
            table: "Invites",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "UsedAt",
            table: "Invites",
            type: "TEXT",
            nullable: true);

        // Torna al modello "un invito, una persona": si conserva la prima registrazione di ogni invito.
        migrationBuilder.Sql("""
            UPDATE "Invites" SET
                "UsedById" = (SELECT r."UserId" FROM "InviteRedemptions" AS r WHERE r."InviteCode" = "Invites"."Code" ORDER BY r."RedeemedAt" LIMIT 1),
                "UsedAt" = (SELECT r."RedeemedAt" FROM "InviteRedemptions" AS r WHERE r."InviteCode" = "Invites"."Code" ORDER BY r."RedeemedAt" LIMIT 1);
            """);

        migrationBuilder.DropTable(
            name: "InviteRedemptions");

        foreach (var column in new[] { "MaxUses", "UseCount", "Email", "MailingList", "RevokedAt", "EmailSentAt", "EmailError" })
            migrationBuilder.Sql($"""ALTER TABLE "Invites" DROP COLUMN "{column}";""");
    }
}
