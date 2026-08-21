using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(FluxDbContext))]
    [Migration("20260821154400_RenameRetryCountToCheckAttemptCount")]
    public partial class RenameRetryCountToCheckAttemptCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "RetryCount",
                table: "gis_request",
                newName: "CheckAttemptCount");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "CheckAttemptCount",
                table: "gis_request",
                newName: "RetryCount");
        }
    }
}
