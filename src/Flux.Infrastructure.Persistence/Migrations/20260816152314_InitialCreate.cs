using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Flux.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "batch",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceDocument = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_batch", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "business_goal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GoalType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TargetParamsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SourceDocument = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_goal", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "giis_method",
                columns: table => new
                {
                    MethodName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    IsMutating = table.Column<bool>(type: "bit", nullable: false),
                    MaxObjects = table.Column<int>(type: "int", nullable: true),
                    MaxXmlSize = table.Column<int>(type: "int", nullable: true),
                    ConstraintsJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_giis_method", x => x.MethodName);
                });

            migrationBuilder.CreateTable(
                name: "batch_version",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Inp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false),
                    ProducedByStepId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CharacteristicsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FetchedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_batch_version", x => x.Id);
                    table.ForeignKey(
                        name: "FK_batch_version_batch_BatchId",
                        column: x => x.BatchId,
                        principalTable: "batch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inbound_registry",
                columns: table => new
                {
                    SourceSystem = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ExternalId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    BusinessGoalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbound_registry", x => new { x.SourceSystem, x.ExternalId });
                    table.ForeignKey(
                        name: "FK_inbound_registry_business_goal_BusinessGoalId",
                        column: x => x.BusinessGoalId,
                        principalTable: "business_goal",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "plan_step",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessGoalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WaveNumber = table.Column<int>(type: "int", nullable: false),
                    MethodName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PlannedParamsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ObservedResultJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    GisRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plan_step", x => x.Id);
                    table.ForeignKey(
                        name: "FK_plan_step_business_goal_BusinessGoalId",
                        column: x => x.BusinessGoalId,
                        principalTable: "business_goal",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "batch_lineage",
                columns: table => new
                {
                    ParentVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChildVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_batch_lineage", x => new { x.ParentVersionId, x.ChildVersionId });
                    table.ForeignKey(
                        name: "FK_batch_lineage_batch_version_ChildVersionId",
                        column: x => x.ChildVersionId,
                        principalTable: "batch_version",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_batch_lineage_batch_version_ParentVersionId",
                        column: x => x.ParentVersionId,
                        principalTable: "batch_version",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gis_request",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MethodName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SourceDocument = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    RequestId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GiisStatus = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SendRequestXml = table.Column<string>(type: "xml", nullable: true),
                    SendResponseXml = table.Column<string>(type: "xml", nullable: true),
                    CheckResponseXml = table.Column<string>(type: "xml", nullable: true),
                    RetryCount = table.Column<int>(type: "int", nullable: false),
                    CheckDelaySeconds = table.Column<int>(type: "int", nullable: false),
                    NextCheckAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsMutating = table.Column<bool>(type: "bit", nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ErrorInfoJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PlanStepId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gis_request", x => x.Id);
                    table.ForeignKey(
                        name: "FK_gis_request_plan_step_PlanStepId",
                        column: x => x.PlanStepId,
                        principalTable: "plan_step",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "giis_method",
                columns: new[] { "MethodName", "ConstraintsJson", "IsMutating", "MaxObjects", "MaxXmlSize" },
                values: new object[,]
                {
                    { "CheckBatch", "{\"source\":\"documented\"}", false, null, null },
                    { "CheckGetBatch", "{\"source\":\"documented\"}", false, null, null },
                    { "SendBatch", "{\"weight_unit_multiplier\":20000,\"unit\":\"CTM\",\"supports_parentList\":true,\"source\":\"documented+empirical\"}", true, 100, 524000 },
                    { "SendGetBatch", "{\"weight_unit_multiplier\":20000,\"unit\":\"CTM\",\"source\":\"empirical\",\"purpose\":\"preflight_parent_weight\"}", false, 1, null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_batch_SourceDocument",
                table: "batch",
                column: "SourceDocument");

            migrationBuilder.CreateIndex(
                name: "IX_batch_lineage_ChildVersionId",
                table: "batch_lineage",
                column: "ChildVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_batch_version_BatchId",
                table: "batch_version",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_batch_version_Inp",
                table: "batch_version",
                column: "Inp",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_batch_version_IsCurrent",
                table: "batch_version",
                column: "IsCurrent");

            migrationBuilder.CreateIndex(
                name: "IX_business_goal_SourceDocument",
                table: "business_goal",
                column: "SourceDocument");

            migrationBuilder.CreateIndex(
                name: "IX_business_goal_Status",
                table: "business_goal",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_IdempotencyKey",
                table: "gis_request",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_MessageId",
                table: "gis_request",
                column: "MessageId");

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_NextCheckAt",
                table: "gis_request",
                column: "NextCheckAt");

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_PlanStepId",
                table: "gis_request",
                column: "PlanStepId",
                unique: true,
                filter: "[PlanStepId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_Status",
                table: "gis_request",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_inbound_registry_BusinessGoalId",
                table: "inbound_registry",
                column: "BusinessGoalId");

            migrationBuilder.CreateIndex(
                name: "IX_plan_step_BusinessGoalId",
                table: "plan_step",
                column: "BusinessGoalId");

            migrationBuilder.CreateIndex(
                name: "IX_plan_step_Status",
                table: "plan_step",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_plan_step_WaveNumber",
                table: "plan_step",
                column: "WaveNumber");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "batch_lineage");

            migrationBuilder.DropTable(
                name: "giis_method");

            migrationBuilder.DropTable(
                name: "gis_request");

            migrationBuilder.DropTable(
                name: "inbound_registry");

            migrationBuilder.DropTable(
                name: "batch_version");

            migrationBuilder.DropTable(
                name: "plan_step");

            migrationBuilder.DropTable(
                name: "batch");

            migrationBuilder.DropTable(
                name: "business_goal");
        }
    }
}
