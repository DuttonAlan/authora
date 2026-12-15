using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConsentAttributes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

            migrationBuilder.CreateIndex(
                name: "IX_consent_attributes_UserAttributeId",
                schema: "auth",
                table: "consent_attributes",
                column: "UserAttributeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "consent_attributes",
                schema: "auth");
        }
    }
}
