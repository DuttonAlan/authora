using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveBrandingToneAndCorners : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CornerStyle",
                schema: "identity",
                table: "branding");

            migrationBuilder.DropColumn(
                name: "NeutralTone",
                schema: "identity",
                table: "branding");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CornerStyle",
                schema: "identity",
                table: "branding",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "NeutralTone",
                schema: "identity",
                table: "branding",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
