using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YomiGassen.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CreateWords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "words",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    surface = table.Column<string>(type: "text", nullable: false),
                    readings = table.Column<string[]>(type: "text[]", nullable: false),
                    meaning_en = table.Column<string>(type: "text", nullable: true),
                    example_ja = table.Column<string>(type: "text", nullable: true),
                    example_author = table.Column<string>(type: "text", nullable: true),
                    category = table.Column<string>(type: "text", nullable: false, defaultValue: "general"),
                    level = table.Column<short>(type: "smallint", nullable: false),
                    frequency = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_words", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_words_category_level_frequency",
                table: "words",
                columns: new[] { "category", "level", "frequency" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "words");
        }
    }
}
