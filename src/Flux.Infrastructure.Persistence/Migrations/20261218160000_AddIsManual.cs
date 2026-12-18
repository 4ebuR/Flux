using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(FluxDbContext))]
[Migration("20261218160000_AddIsManual")]
public class AddIsManual : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsManual",
            table: "business_goal",
            type: "bit",
            nullable: false,
            defaultValue: true);
        migrationBuilder.AddColumn<bool>(
            name: "IsManual",
            table: "giis_request",
            type: "bit",
            nullable: false,
            defaultValue: true);
        migrationBuilder.AddColumn<bool>(
            name: "IsManual",
            table: "giis_request_archive",
            type: "bit",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "IsManual", table: "business_goal");
        migrationBuilder.DropColumn(name: "IsManual", table: "giis_request");
        migrationBuilder.DropColumn(name: "IsManual", table: "giis_request_archive");
    }
}
