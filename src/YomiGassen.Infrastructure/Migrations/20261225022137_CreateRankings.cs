using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YomiGassen.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CreateRankings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "season_id",
                table: "matches",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "rating_after",
                table: "match_players",
                type: "real",
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "rating_before",
                table: "match_players",
                type: "real",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "seasons",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seasons", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ratings",
                columns: table => new
                {
                    season_id = table.Column<int>(type: "integer", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rating = table.Column<double>(type: "double precision", nullable: false),
                    deviation = table.Column<double>(type: "double precision", nullable: false),
                    volatility = table.Column<double>(type: "double precision", nullable: false),
                    visible = table.Column<double>(type: "double precision", nullable: false, computedColumnSql: "rating - 2 * deviation", stored: true),
                    games = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ratings", x => new { x.season_id, x.player_id });
                    table.ForeignKey(
                        name: "FK_ratings_players_player_id",
                        column: x => x.player_id,
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ratings_seasons_season_id",
                        column: x => x.season_id,
                        principalTable: "seasons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_matches_ended_at",
                table: "matches",
                column: "ended_at",
                filter: "season_id is not null");

            migrationBuilder.CreateIndex(
                name: "IX_matches_season_id",
                table: "matches",
                column: "season_id");

            migrationBuilder.CreateIndex(
                name: "IX_match_events_match_id",
                table: "match_events",
                column: "match_id",
                filter: "type = 'round_ended'");

            migrationBuilder.CreateIndex(
                name: "IX_ratings_player_id",
                table: "ratings",
                column: "player_id");

            migrationBuilder.AddForeignKey(
                name: "FK_matches_seasons_season_id",
                table: "matches",
                column: "season_id",
                principalTable: "seasons",
                principalColumn: "id");

            // Los puestos se calculan al refrescarla. El índice único por jugador permite «refresh concurrently».
            migrationBuilder.Sql("""
                create materialized view leaderboard as
                select r.season_id, r.player_id, p.display_name as name, round(r.visible)::int as points, r.games,
                       rank() over (partition by r.season_id order by round(r.visible) desc)::int as position,
                       row_number() over (partition by r.season_id order by round(r.visible) desc, r.player_id)::int as row
                from ratings r
                join players p on p.id = r.player_id;
                create unique index on leaderboard (season_id, player_id);
                create index on leaderboard (season_id, row);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop materialized view leaderboard");

            migrationBuilder.DropForeignKey(
                name: "FK_matches_seasons_season_id",
                table: "matches");

            migrationBuilder.DropTable(
                name: "ratings");

            migrationBuilder.DropTable(
                name: "seasons");

            migrationBuilder.DropIndex(
                name: "IX_matches_ended_at",
                table: "matches");

            migrationBuilder.DropIndex(
                name: "IX_matches_season_id",
                table: "matches");

            migrationBuilder.DropIndex(
                name: "IX_match_events_match_id",
                table: "match_events");

            migrationBuilder.DropColumn(
                name: "season_id",
                table: "matches");

            migrationBuilder.DropColumn(
                name: "rating_after",
                table: "match_players");

            migrationBuilder.DropColumn(
                name: "rating_before",
                table: "match_players");
        }
    }
}
