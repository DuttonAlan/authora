using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveUserAttributes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "consent_attributes",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "scope_released_attributes",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_attributes",
                schema: "identity");

            migrationBuilder.DropColumn(
                name: "Attributes",
                schema: "identity",
                table: "users");

            // The seeding at startup only adds Permissions, so the removed ones would stay in the list and in Roles.
            // Their rows in role_permissions are deleted with them (ON DELETE CASCADE). The user-attribute.* audit
            // events stay: they are part of the hash chain.
            migrationBuilder.Sql(
                """
                DELETE FROM identity.permissions WHERE "Name" IN ('user-attributes.read', 'user-attributes.manage');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The deleted definitions, values, releases and approvals are lost. The previous version adds the
            // Permissions again when it starts, and gives them to the administrator Role.
            migrationBuilder.AddColumn<string>(
                name: "Attributes",
                schema: "identity",
                table: "users",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.CreateTable(
                name: "user_attributes",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DisplayName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsUserEditable = table.Column<bool>(type: "boolean", nullable: false),
                    MaxLength = table.Column<int>(type: "integer", nullable: true),
                    ModifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Pattern = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Type = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_attributes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "consent_attributes",
                schema: "auth",
                columns: table => new
                {
                    ConsentId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserAttributeId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consent_attributes", x => new { x.ConsentId, x.UserAttributeId });
                    table.ForeignKey(
                        name: "FK_consent_attributes_consents_ConsentId",
                        column: x => x.ConsentId,
                        principalSchema: "auth",
                        principalTable: "consents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_consent_attributes_user_attributes_UserAttributeId",
                        column: x => x.UserAttributeId,
                        principalSchema: "identity",
                        principalTable: "user_attributes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "scope_released_attributes",
                schema: "identity",
                columns: table => new
                {
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserAttributeId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scope_released_attributes", x => new { x.ScopeId, x.UserAttributeId });
                    table.ForeignKey(
                        name: "FK_scope_released_attributes_scopes_ScopeId",
                        column: x => x.ScopeId,
                        principalSchema: "identity",
                        principalTable: "scopes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_scope_released_attributes_user_attributes_UserAttributeId",
                        column: x => x.UserAttributeId,
                        principalSchema: "identity",
                        principalTable: "user_attributes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_consent_attributes_UserAttributeId",
                schema: "auth",
                table: "consent_attributes",
                column: "UserAttributeId");

            migrationBuilder.CreateIndex(
                name: "IX_scope_released_attributes_UserAttributeId",
                schema: "identity",
                table: "scope_released_attributes",
                column: "UserAttributeId");

            migrationBuilder.CreateIndex(
                name: "IX_user_attributes_Name",
                schema: "identity",
                table: "user_attributes",
                column: "Name",
                unique: true);
        }
    }
}
