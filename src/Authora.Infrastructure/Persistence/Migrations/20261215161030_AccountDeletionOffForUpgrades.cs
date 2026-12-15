using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountDeletionOffForUpgrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Deleting an account cannot be undone, so Users of an existing installation only get it once an
            // administrator turns it on. Without a saved policy the default of a new installation applies (on), so one
            // is saved here. A new installation has no Users yet when it is migrated. A policy saved before stays.
            migrationBuilder.Sql(
                """
                INSERT INTO identity.registration_policy ("Id", "Enabled", "RequireApproval", "AllowAccountDeletion", "CreatedAt")
                SELECT '00000000-0000-0000-0000-000000000002', false, false, false, now()
                WHERE EXISTS (SELECT 1 FROM identity.users)
                ON CONFLICT ("Id") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The saved policy stays: it may have been changed since, and nothing in the schema depends on it.
        }
    }
}
