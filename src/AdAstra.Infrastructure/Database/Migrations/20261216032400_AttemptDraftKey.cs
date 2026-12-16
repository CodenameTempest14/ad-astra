using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdAstra.Infrastructure.Database.Migrations
{
    /// <summary>s103: a per-attempt draft key, made by the host and handed only to the attempt's student (lab drafts).</summary>
    public partial class AttemptDraftKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "DraftKey",
                table: "Attempts",
                type: "BLOB",
                nullable: false,
                defaultValue: new byte[0]);

            // Attempts made before this column get their own random key (s103), so none is left with an empty one.
            migrationBuilder.Sql("UPDATE \"Attempts\" SET \"DraftKey\" = randomblob(32) WHERE length(\"DraftKey\") <> 32;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DraftKey",
                table: "Attempts");
        }
    }
}
