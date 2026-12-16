using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Core.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261216025917_AddMcpTasks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "mcp_tasks",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                owner = table.Column<string>(type: "text", nullable: false),
                state = table.Column<string>(type: "jsonb", nullable: false),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_mcp_tasks", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_mcp_tasks_tenant_id_completed_at",
            table: "mcp_tasks",
            columns: new[] { "tenant_id", "completed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_mcp_tasks_tenant_id_owner_id",
            table: "mcp_tasks",
            columns: new[] { "tenant_id", "owner", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "mcp_tasks");
    }
}
