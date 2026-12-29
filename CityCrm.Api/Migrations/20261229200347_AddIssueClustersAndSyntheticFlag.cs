using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CityCrm.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddIssueClustersAndSyntheticFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EmbeddingJson",
                table: "Petitions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmbeddingJson",
                table: "CityIssues",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsSynthetic",
                table: "CityIssues",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "IssueClusters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AutoTitle = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Summary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ClusterType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Centroid = table.Column<Point>(type: "geometry (point, 4326)", nullable: true),
                    LinkedBuildingId = table.Column<int>(type: "integer", nullable: true),
                    PriorityScore = table.Column<double>(type: "double precision", nullable: false),
                    PriorityBreakdownJson = table.Column<string>(type: "jsonb", nullable: false),
                    IncidentsCount = table.Column<int>(type: "integer", nullable: false),
                    PetitionsCount = table.Column<int>(type: "integer", nullable: false),
                    TotalVotes = table.Column<int>(type: "integer", nullable: false),
                    IsSyntheticRun = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IssueClusters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IssueClusters_Buildings_LinkedBuildingId",
                        column: x => x.LinkedBuildingId,
                        principalTable: "Buildings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "IssueClusterMembers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClusterId = table.Column<int>(type: "integer", nullable: false),
                    EntityType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EntityId = table.Column<int>(type: "integer", nullable: false),
                    SimilarityScore = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IssueClusterMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IssueClusterMembers_IssueClusters_ClusterId",
                        column: x => x.ClusterId,
                        principalTable: "IssueClusters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CityIssues_IsSynthetic",
                table: "CityIssues",
                column: "IsSynthetic");

            migrationBuilder.CreateIndex(
                name: "IX_IssueClusterMembers_ClusterId_EntityType_EntityId",
                table: "IssueClusterMembers",
                columns: new[] { "ClusterId", "EntityType", "EntityId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IssueClusterMembers_EntityType_EntityId",
                table: "IssueClusterMembers",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_IssueClusters_Centroid",
                table: "IssueClusters",
                column: "Centroid")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_IssueClusters_ClusterType",
                table: "IssueClusters",
                column: "ClusterType");

            migrationBuilder.CreateIndex(
                name: "IX_IssueClusters_IsSyntheticRun",
                table: "IssueClusters",
                column: "IsSyntheticRun");

            migrationBuilder.CreateIndex(
                name: "IX_IssueClusters_LinkedBuildingId",
                table: "IssueClusters",
                column: "LinkedBuildingId");

            migrationBuilder.CreateIndex(
                name: "IX_IssueClusters_PriorityScore",
                table: "IssueClusters",
                column: "PriorityScore");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IssueClusterMembers");

            migrationBuilder.DropTable(
                name: "IssueClusters");

            migrationBuilder.DropIndex(
                name: "IX_CityIssues_IsSynthetic",
                table: "CityIssues");

            migrationBuilder.DropColumn(
                name: "EmbeddingJson",
                table: "Petitions");

            migrationBuilder.DropColumn(
                name: "EmbeddingJson",
                table: "CityIssues");

            migrationBuilder.DropColumn(
                name: "IsSynthetic",
                table: "CityIssues");
        }
    }
}
