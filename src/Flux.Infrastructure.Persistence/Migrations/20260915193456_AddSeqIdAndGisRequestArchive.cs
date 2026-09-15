using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flux.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSeqIdAndGisRequestArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_gis_request_plan_step_PlanStepId",
                table: "gis_request");

            migrationBuilder.DropForeignKey(
                name: "FK_plan_step_business_goal_BusinessGoalId",
                table: "plan_step");

            migrationBuilder.DropForeignKey(
                name: "FK_inbound_registry_business_goal_BusinessGoalId",
                table: "inbound_registry");

            migrationBuilder.DropPrimaryKey(
                name: "PK_plan_step",
                table: "plan_step");

            migrationBuilder.DropPrimaryKey(
                name: "PK_gis_request",
                table: "gis_request");

            migrationBuilder.DropPrimaryKey(
                name: "PK_business_goal",
                table: "business_goal");

            migrationBuilder.AddColumn<long>(
                name: "SeqId",
                table: "plan_step",
                type: "bigint",
                nullable: false)
                .Annotation("SqlServer:Identity", "1, 1");

            migrationBuilder.AddColumn<long>(
                name: "SeqId",
                table: "gis_request",
                type: "bigint",
                nullable: false)
                .Annotation("SqlServer:Identity", "1, 1");

            migrationBuilder.AddColumn<long>(
                name: "SeqId",
                table: "business_goal",
                type: "bigint",
                nullable: false)
                .Annotation("SqlServer:Identity", "1, 1");

            migrationBuilder.AddPrimaryKey(
                name: "PK_plan_step",
                table: "plan_step",
                column: "Id")
                .Annotation("SqlServer:Clustered", false);

            migrationBuilder.AddPrimaryKey(
                name: "PK_gis_request",
                table: "gis_request",
                column: "Id")
                .Annotation("SqlServer:Clustered", false);

            migrationBuilder.AddPrimaryKey(
                name: "PK_business_goal",
                table: "business_goal",
                column: "Id")
                .Annotation("SqlServer:Clustered", false);

            migrationBuilder.AddForeignKey(
                name: "FK_plan_step_business_goal_BusinessGoalId",
                table: "plan_step",
                column: "BusinessGoalId",
                principalTable: "business_goal",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_inbound_registry_business_goal_BusinessGoalId",
                table: "inbound_registry",
                column: "BusinessGoalId",
                principalTable: "business_goal",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_gis_request_plan_step_PlanStepId",
                table: "gis_request",
                column: "PlanStepId",
                principalTable: "plan_step",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.CreateTable(
                name: "gis_request_archive",
                columns: table => new
                {
                    SeqId = table.Column<long>(type: "bigint", nullable: false),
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
                    CheckAttemptCount = table.Column<int>(type: "int", nullable: false),
                    CheckDelaySeconds = table.Column<int>(type: "int", nullable: false),
                    NextCheckAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsMutating = table.Column<bool>(type: "bit", nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ErrorInfoJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PlanStepId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ArchivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gis_request_archive", x => x.SeqId)
                        .Annotation("SqlServer:Clustered", true);
                });

            migrationBuilder.CreateIndex(
                name: "IX_plan_step_SeqId",
                table: "plan_step",
                column: "SeqId",
                unique: true)
                .Annotation("SqlServer:Clustered", true);

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_SeqId",
                table: "gis_request",
                column: "SeqId",
                unique: true)
                .Annotation("SqlServer:Clustered", true);

            migrationBuilder.CreateIndex(
                name: "IX_business_goal_SeqId",
                table: "business_goal",
                column: "SeqId",
                unique: true)
                .Annotation("SqlServer:Clustered", true);

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_archive_ArchivedAt",
                table: "gis_request_archive",
                column: "ArchivedAt");

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_archive_Id",
                table: "gis_request_archive",
                column: "Id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gis_request_archive_IdempotencyKey",
                table: "gis_request_archive",
                column: "IdempotencyKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gis_request_archive");

            migrationBuilder.DropForeignKey(
                name: "FK_gis_request_plan_step_PlanStepId",
                table: "gis_request");

            migrationBuilder.DropForeignKey(
                name: "FK_plan_step_business_goal_BusinessGoalId",
                table: "plan_step");

            migrationBuilder.DropForeignKey(
                name: "FK_inbound_registry_business_goal_BusinessGoalId",
                table: "inbound_registry");

            migrationBuilder.DropPrimaryKey(
                name: "PK_plan_step",
                table: "plan_step");

            migrationBuilder.DropIndex(
                name: "IX_plan_step_SeqId",
                table: "plan_step");

            migrationBuilder.DropPrimaryKey(
                name: "PK_gis_request",
                table: "gis_request");

            migrationBuilder.DropIndex(
                name: "IX_gis_request_SeqId",
                table: "gis_request");

            migrationBuilder.DropPrimaryKey(
                name: "PK_business_goal",
                table: "business_goal");

            migrationBuilder.DropIndex(
                name: "IX_business_goal_SeqId",
                table: "business_goal");

            migrationBuilder.DropColumn(
                name: "SeqId",
                table: "plan_step");

            migrationBuilder.DropColumn(
                name: "SeqId",
                table: "gis_request");

            migrationBuilder.DropColumn(
                name: "SeqId",
                table: "business_goal");

            migrationBuilder.AddPrimaryKey(
                name: "PK_plan_step",
                table: "plan_step",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_gis_request",
                table: "gis_request",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_business_goal",
                table: "business_goal",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_plan_step_business_goal_BusinessGoalId",
                table: "plan_step",
                column: "BusinessGoalId",
                principalTable: "business_goal",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_inbound_registry_business_goal_BusinessGoalId",
                table: "inbound_registry",
                column: "BusinessGoalId",
                principalTable: "business_goal",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_gis_request_plan_step_PlanStepId",
                table: "gis_request",
                column: "PlanStepId",
                principalTable: "plan_step",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
