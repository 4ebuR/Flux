using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(FluxDbContext))]
    [Migration("20260821190300_SetSendGetBatchMaxObjectsTo50")]
    public partial class SetSendGetBatchMaxObjectsTo50 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE giis_method SET MaxObjects = 50 WHERE MethodName = 'SendGetBatch'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE giis_method SET MaxObjects = 1 WHERE MethodName = 'SendGetBatch'");
        }
    }
}
