using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveEmailCodeAfterPassword : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A code sent after the password must not become one that replaces it.
            migrationBuilder.Sql("DELETE FROM auth.email_sign_in_codes WHERE \"IsAfterPassword\";");

            migrationBuilder.DropColumn(
                name: "EmailCodeAfterPassword",
                schema: "identity",
                table: "sign_in_policy");

            migrationBuilder.DropColumn(
                name: "IsAfterPassword",
                schema: "auth",
                table: "email_sign_in_codes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EmailCodeAfterPassword",
                schema: "identity",
                table: "sign_in_policy",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsAfterPassword",
                schema: "auth",
                table: "email_sign_in_codes",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
