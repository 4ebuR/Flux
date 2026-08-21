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
            migrationBuilder.UpdateData(
                table: "giis_method",
                keyColumn: "MethodName",
                keyValue: "SendGetBatch",
                column: "MaxObjects",
                value: 50);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "giis_method",
                keyColumn: "MethodName",
                keyValue: "SendGetBatch",
                column: "MaxObjects",
                value: 1);
        }
    }
}
