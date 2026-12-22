using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(FluxDbContext))]
[Migration("20261218190000_AddBatchEditAndReclassificationMethods")]
public class AddBatchEditAndReclassificationMethods : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            INSERT INTO giis_method (MethodName, IsMutating, MaxObjects, MaxXmlSize, ConstraintsJson)
            VALUES
                ('SendBatchEdit', 1, 100, 524000, N'{"source":"documented","keeps_uin":true}'),
                ('CheckBatchEdit', 0, NULL, NULL, N'{"source":"documented"}'),
                ('SendBatchReclassification', 1, 100, 524000, N'{"source":"documented","new_uin":true,"parent_terminal":true}'),
                ('CheckBatchReclassification', 0, NULL, NULL, N'{"source":"documented"}');
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DELETE FROM giis_method
            WHERE MethodName IN (
                'SendBatchEdit',
                'CheckBatchEdit',
                'SendBatchReclassification',
                'CheckBatchReclassification');
            """);
    }
}
