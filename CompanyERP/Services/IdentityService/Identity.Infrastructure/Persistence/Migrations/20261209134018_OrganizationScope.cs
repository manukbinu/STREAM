using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "default_branch_id",
                schema: "identity",
                table: "users",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "default_company_id",
                schema: "identity",
                table: "users",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "has_all_companies_access",
                schema: "identity",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "org_companies",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_source_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    source_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_companies", x => x.id);
                    table.ForeignKey(
                        name: "fk_org_companies_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_companies_users_deleted_by",
                        column: x => x.deleted_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_companies_users_modified_by",
                        column: x => x.modified_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_branches",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    org_company_id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_source_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    source_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_branches", x => x.id);
                    table.UniqueConstraint("ak_org_branches_id_org_company_id", x => new { x.id, x.org_company_id });
                    table.ForeignKey(
                        name: "fk_org_branches_org_companies_org_company_id",
                        column: x => x.org_company_id,
                        principalSchema: "identity",
                        principalTable: "org_companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_branches_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_branches_users_deleted_by",
                        column: x => x.deleted_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_branches_users_modified_by",
                        column: x => x.modified_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_org_access",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    org_company_id = table.Column<long>(type: "bigint", nullable: false),
                    org_branch_id = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_org_access", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_org_access_org_branches_org_branch_id_org_company_id",
                        columns: x => new { x.org_branch_id, x.org_company_id },
                        principalSchema: "identity",
                        principalTable: "org_branches",
                        principalColumns: new[] { "id", "org_company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_org_access_org_companies_org_company_id",
                        column: x => x.org_company_id,
                        principalSchema: "identity",
                        principalTable: "org_companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_org_access_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_org_access_users_deleted_by",
                        column: x => x.deleted_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_org_access_users_modified_by",
                        column: x => x.modified_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_org_access_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_users_default_branch_id_default_company_id",
                schema: "identity",
                table: "users",
                columns: new[] { "default_branch_id", "default_company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_users_default_company_id",
                schema: "identity",
                table: "users",
                column: "default_company_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_default_branch_has_company",
                schema: "identity",
                table: "users",
                sql: "default_branch_id IS NULL OR default_company_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_org_branches_created_by",
                schema: "identity",
                table: "org_branches",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_org_branches_deleted_by",
                schema: "identity",
                table: "org_branches",
                column: "deleted_by");

            migrationBuilder.CreateIndex(
                name: "ix_org_branches_modified_by",
                schema: "identity",
                table: "org_branches",
                column: "modified_by");

            migrationBuilder.CreateIndex(
                name: "ix_org_branches_org_company_id",
                schema: "identity",
                table: "org_branches",
                column: "org_company_id");

            migrationBuilder.CreateIndex(
                name: "ix_org_companies_created_by",
                schema: "identity",
                table: "org_companies",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_org_companies_deleted_by",
                schema: "identity",
                table: "org_companies",
                column: "deleted_by");

            migrationBuilder.CreateIndex(
                name: "ix_org_companies_modified_by",
                schema: "identity",
                table: "org_companies",
                column: "modified_by");

            migrationBuilder.CreateIndex(
                name: "ix_user_org_access_created_by",
                schema: "identity",
                table: "user_org_access",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_user_org_access_deleted_by",
                schema: "identity",
                table: "user_org_access",
                column: "deleted_by");

            migrationBuilder.CreateIndex(
                name: "ix_user_org_access_modified_by",
                schema: "identity",
                table: "user_org_access",
                column: "modified_by");

            migrationBuilder.CreateIndex(
                name: "ix_user_org_access_org_branch_id_org_company_id",
                schema: "identity",
                table: "user_org_access",
                columns: new[] { "org_branch_id", "org_company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_user_org_access_org_company_id",
                schema: "identity",
                table: "user_org_access",
                column: "org_company_id");

            migrationBuilder.CreateIndex(
                name: "ux_user_org_access_user_company",
                schema: "identity",
                table: "user_org_access",
                columns: new[] { "user_id", "org_company_id" },
                unique: true,
                filter: "is_deleted = false AND org_branch_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_user_org_access_user_company_branch",
                schema: "identity",
                table: "user_org_access",
                columns: new[] { "user_id", "org_company_id", "org_branch_id" },
                unique: true,
                filter: "is_deleted = false AND org_branch_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_users_org_branches_default_branch_id_default_company_id",
                schema: "identity",
                table: "users",
                columns: new[] { "default_branch_id", "default_company_id" },
                principalSchema: "identity",
                principalTable: "org_branches",
                principalColumns: new[] { "id", "org_company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_users_org_companies_default_company_id",
                schema: "identity",
                table: "users",
                column: "default_company_id",
                principalSchema: "identity",
                principalTable: "org_companies",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_users_org_branches_default_branch_id_default_company_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropForeignKey(
                name: "fk_users_org_companies_default_company_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropTable(
                name: "user_org_access",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "org_branches",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "org_companies",
                schema: "identity");

            migrationBuilder.DropIndex(
                name: "ix_users_default_branch_id_default_company_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_users_default_company_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_default_branch_has_company",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "default_branch_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "default_company_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "has_all_companies_access",
                schema: "identity",
                table: "users");
        }
    }
}
