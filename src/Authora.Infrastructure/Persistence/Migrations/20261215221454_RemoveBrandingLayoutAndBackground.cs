using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveBrandingLayoutAndBackground : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Background",
                schema: "identity",
                table: "branding");

            migrationBuilder.DropColumn(
                name: "BackgroundContentType",
                schema: "identity",
                table: "branding");

            migrationBuilder.DropColumn(
                name: "Layout",
                schema: "identity",
                table: "branding");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "Background",
                schema: "identity",
                table: "branding",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BackgroundContentType",
                schema: "identity",
                table: "branding",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Layout",
                schema: "identity",
                table: "branding",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
