using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountDeletionSetting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A saved policy gets the default of a new one: Users can delete their account. Installations that had none
            // get one with it off in AccountDeletionOffForUpgrades.
            migrationBuilder.AddColumn<bool>(
                name: "AllowAccountDeletion",
                schema: "identity",
                table: "registration_policy",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowAccountDeletion",
                schema: "identity",
                table: "registration_policy");
        }
    }
}
