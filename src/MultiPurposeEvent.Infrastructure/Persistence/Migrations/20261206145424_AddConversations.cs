using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MultiPurposeEvent.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261206145424_AddConversations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Conversations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: true),
                Version = table.Column<Guid>(type: "uuid", nullable: false),
                MessagesJson = table.Column<string>(type: "text", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Conversations", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Conversations_ExpiresAt",
            table: "Conversations",
            column: "ExpiresAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Conversations");
    }
}
