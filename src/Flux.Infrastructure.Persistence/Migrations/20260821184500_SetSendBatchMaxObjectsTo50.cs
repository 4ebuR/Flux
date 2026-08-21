using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(FluxDbContext))]
    [Migration("20260821184500_SetSendBatchMaxObjectsTo50")]
    public partial class SetSendBatchMaxObjectsTo50 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "giis_method",
                keyColumn: "MethodName",
                keyValue: "SendBatch",
                column: "MaxObjects",
                value: 50);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "giis_method",
                keyColumn: "MethodName",
                keyValue: "SendBatch",
                column: "MaxObjects",
                value: 100);
        }
    }
}
