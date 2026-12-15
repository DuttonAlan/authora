using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveRegistrationApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Users who wait for approval (State 4) become deactivated (State 2), never active: nobody approved them.
            // An administrator can activate or delete them.
            migrationBuilder.Sql(
                """
                UPDATE identity.users SET "State" = 2, "ModifiedAt" = now() WHERE "State" = 4;
                """);

            // Without approval, registration would let anyone in who was held back before, so it is turned off where
            // approval was required. An administrator can turn it on again.
            migrationBuilder.Sql(
                """
                UPDATE identity.registration_policy SET "Enabled" = false, "ModifiedAt" = now() WHERE "Enabled" AND "RequireApproval";
                """);

            migrationBuilder.DropColumn(
                name: "RequireApproval",
                schema: "identity",
                table: "registration_policy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Users who waited for approval stay deactivated, and registration stays off where approval was required.
            migrationBuilder.AddColumn<bool>(
                name: "RequireApproval",
                schema: "identity",
                table: "registration_policy",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
