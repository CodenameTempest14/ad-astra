using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdAstra.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class AssessmentRunLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxRunsPerQuestion",
                table: "Assessments",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaxRunsPerQuestion",
                table: "Assessments");
        }
    }
}
