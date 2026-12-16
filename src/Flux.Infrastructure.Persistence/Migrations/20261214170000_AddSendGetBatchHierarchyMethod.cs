using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(FluxDbContext))]
    [Migration("20261214170000_AddSendGetBatchHierarchyMethod")]
    public class AddSendGetBatchHierarchyMethod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO giis_method (MethodName, IsMutating, MaxObjects, MaxXmlSize, ConstraintsJson)
                VALUES
                    ('SendGetBatchHierarchy', 0, NULL, NULL, N'{"source":"documented","keys":["UIN_INP"],"relation":["child","parent"]}'),
                    ('CheckGetBatchHierarchy', 0, NULL, NULL, N'{"source":"documented"}');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM giis_method
                WHERE MethodName IN ('SendGetBatchHierarchy', 'CheckGetBatchHierarchy');
                """);
        }
    }
}
