using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "workflow_definitions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    document_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workflow_definitions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "approval_instances",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workflow_definition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    submitted_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submitted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_approval_instances", x => x.id);
                    table.ForeignKey(
                        name: "fk_approval_instances_workflow_definition_workflow_definition_",
                        column: x => x.workflow_definition_id,
                        principalTable: "workflow_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workflow_steps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workflow_definition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_no = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    approver_role_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    approver_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workflow_steps", x => x.id);
                    table.CheckConstraint("ck_workflow_steps_approver", "(approver_role_code IS NULL) <> (approver_user_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_workflow_steps_workflow_definitions_workflow_definition_id",
                        column: x => x.workflow_definition_id,
                        principalTable: "workflow_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "approval_instance_steps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workflow_step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_no = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    completed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_approval_instance_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_approval_instance_steps_approval_instances_approval_instanc",
                        column: x => x.approval_instance_id,
                        principalTable: "approval_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_approval_instance_steps_workflow_step_workflow_step_id",
                        column: x => x.workflow_step_id,
                        principalTable: "workflow_steps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "approval_step_approvers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    approval_instance_step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_approval_step_approvers", x => x.id);
                    table.ForeignKey(
                        name: "fk_approval_step_approvers_approval_instance_steps_approval_in",
                        column: x => x.approval_instance_step_id,
                        principalTable: "approval_instance_steps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_approval_step_approvers_user_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "workflow_definitions",
                columns: new[] { "id", "document_type", "is_active", "name" },
                values: new object[] { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000001"), "Contract", true, "Quy trình phê duyệt Hợp đồng" });

            migrationBuilder.InsertData(
                table: "workflow_steps",
                columns: new[] { "id", "approver_role_code", "approver_user_id", "name", "order_no", "workflow_definition_id" },
                values: new object[,]
                {
                    { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000011"), "NV_PHAP_CHE", null, "Pháp chế", 1, new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000001") },
                    { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000012"), "GIAM_DOC", null, "Ban Giám đốc", 2, new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000001") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_approval_instance_steps_approval_instance_id_order_no",
                table: "approval_instance_steps",
                columns: new[] { "approval_instance_id", "order_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_approval_instance_steps_workflow_step_id",
                table: "approval_instance_steps",
                column: "workflow_step_id");

            migrationBuilder.CreateIndex(
                name: "ix_approval_instances_submitted_by_user_id",
                table: "approval_instances",
                column: "submitted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_approval_instances_workflow_definition_id",
                table: "approval_instances",
                column: "workflow_definition_id");

            migrationBuilder.CreateIndex(
                name: "ux_approval_instances_running_document",
                table: "approval_instances",
                columns: new[] { "document_type", "document_id" },
                unique: true,
                filter: "status = 'Running'");

            migrationBuilder.CreateIndex(
                name: "ix_approval_step_approvers_approval_instance_step_id_user_id",
                table: "approval_step_approvers",
                columns: new[] { "approval_instance_step_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_approval_step_approvers_user_id",
                table: "approval_step_approvers",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_workflow_definitions_document_type",
                table: "workflow_definitions",
                column: "document_type",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_workflow_steps_workflow_definition_id_order_no",
                table: "workflow_steps",
                columns: new[] { "workflow_definition_id", "order_no" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_step_approvers");

            migrationBuilder.DropTable(
                name: "approval_instance_steps");

            migrationBuilder.DropTable(
                name: "approval_instances");

            migrationBuilder.DropTable(
                name: "workflow_steps");

            migrationBuilder.DropTable(
                name: "workflow_definitions");
        }
    }
}
