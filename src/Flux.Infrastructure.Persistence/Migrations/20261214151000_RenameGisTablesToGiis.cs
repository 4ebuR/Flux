using Flux.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(FluxDbContext))]
    [Migration("20261214151000_RenameGisTablesToGiis")]
    public class RenameGisTablesToGiis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                EXEC sp_rename N'dbo.gis_request.IX_gis_request_IdempotencyKey', N'IX_giis_request_IdempotencyKey', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_gis_request_MessageId', N'IX_giis_request_MessageId', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_gis_request_NextCheckAt', N'IX_giis_request_NextCheckAt', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_gis_request_PlanStepId', N'IX_giis_request_PlanStepId', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_gis_request_SeqId', N'IX_giis_request_SeqId', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_gis_request_Status', N'IX_giis_request_Status', N'INDEX';
                EXEC sp_rename N'PK_gis_request', N'PK_giis_request', N'OBJECT';
                EXEC sp_rename N'FK_gis_request_plan_step_PlanStepId', N'FK_giis_request_plan_step_PlanStepId', N'OBJECT';

                EXEC sp_rename N'dbo.gis_request_archive.IX_gis_request_archive_ArchivedAt', N'IX_giis_request_archive_ArchivedAt', N'INDEX';
                EXEC sp_rename N'dbo.gis_request_archive.IX_gis_request_archive_Id', N'IX_giis_request_archive_Id', N'INDEX';
                EXEC sp_rename N'dbo.gis_request_archive.IX_gis_request_archive_IdempotencyKey', N'IX_giis_request_archive_IdempotencyKey', N'INDEX';
                EXEC sp_rename N'PK_gis_request_archive', N'PK_giis_request_archive', N'OBJECT';

                EXEC sp_rename N'dbo.plan_step.GisRequestId', N'GiisRequestId', N'COLUMN';
                EXEC sp_rename N'dbo.gis_request', N'giis_request';
                EXEC sp_rename N'dbo.gis_request_archive', N'giis_request_archive';
                """);

            migrationBuilder.CreateTable(
                name: "giis_request_error",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeqId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GiisRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptNo = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    GiisStatus = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_giis_request_error", x => x.Id)
                        .Annotation("SqlServer:Clustered", false);
                });

            migrationBuilder.CreateIndex(
                name: "IX_giis_request_error_SeqId",
                table: "giis_request_error",
                column: "SeqId",
                unique: true)
                .Annotation("SqlServer:Clustered", true);

            migrationBuilder.CreateIndex(
                name: "IX_giis_request_error_GiisRequestId_AttemptNo",
                table: "giis_request_error",
                columns: new[] { "GiisRequestId", "AttemptNo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "giis_request_error");

            migrationBuilder.Sql(
                """
                EXEC sp_rename N'dbo.giis_request', N'gis_request';
                EXEC sp_rename N'dbo.giis_request_archive', N'gis_request_archive';
                EXEC sp_rename N'dbo.plan_step.GiisRequestId', N'GisRequestId', N'COLUMN';

                EXEC sp_rename N'dbo.gis_request.IX_giis_request_IdempotencyKey', N'IX_gis_request_IdempotencyKey', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_giis_request_MessageId', N'IX_gis_request_MessageId', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_giis_request_NextCheckAt', N'IX_gis_request_NextCheckAt', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_giis_request_PlanStepId', N'IX_gis_request_PlanStepId', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_giis_request_SeqId', N'IX_gis_request_SeqId', N'INDEX';
                EXEC sp_rename N'dbo.gis_request.IX_giis_request_Status', N'IX_gis_request_Status', N'INDEX';
                EXEC sp_rename N'PK_giis_request', N'PK_gis_request', N'OBJECT';
                EXEC sp_rename N'FK_giis_request_plan_step_PlanStepId', N'FK_gis_request_plan_step_PlanStepId', N'OBJECT';

                EXEC sp_rename N'dbo.gis_request_archive.IX_giis_request_archive_ArchivedAt', N'IX_gis_request_archive_ArchivedAt', N'INDEX';
                EXEC sp_rename N'dbo.gis_request_archive.IX_giis_request_archive_Id', N'IX_gis_request_archive_Id', N'INDEX';
                EXEC sp_rename N'dbo.gis_request_archive.IX_giis_request_archive_IdempotencyKey', N'IX_gis_request_archive_IdempotencyKey', N'INDEX';
                EXEC sp_rename N'PK_giis_request_archive', N'PK_gis_request_archive', N'OBJECT';
                """);
        }
    }
}
