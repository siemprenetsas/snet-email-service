using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Core.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261216024934_AddApiRequestLog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE api_request_log (
                id uuid NOT NULL, occurred_at timestamptz NOT NULL, tenant_id uuid, user_id uuid,
                credential_id text, client_id text, operation text NOT NULL, status integer NOT NULL,
                duration_ms bigint NOT NULL, ip text, correlation_id text,
                PRIMARY KEY (id, occurred_at)
            ) PARTITION BY RANGE (occurred_at);
            CREATE TABLE api_request_log_default PARTITION OF api_request_log DEFAULT;
            CREATE INDEX ix_api_request_log_tenant_date ON api_request_log (tenant_id, occurred_at DESC);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE api_request_log;");
    }
}
