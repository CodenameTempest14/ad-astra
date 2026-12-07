using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdAstra.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class Assessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Assessments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OwnerUserId = table.Column<long>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Instructions = table.Column<string>(type: "TEXT", nullable: false),
                    Mode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    MaxSubmissions = table.Column<int>(type: "INTEGER", nullable: true),
                    PenaltyPercent = table.Column<decimal>(type: "TEXT", nullable: false),
                    FeedbackRelease = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PublishedUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assessments", x => x.Id);
                    table.CheckConstraint("CK_Assessments_FeedbackRelease", "\"FeedbackRelease\" IN ('Immediately', 'AfterClose', 'Never')");
                    table.CheckConstraint("CK_Assessments_MaxSubmissions", "\"MaxSubmissions\" IS NULL OR \"MaxSubmissions\" >= 1");
                    table.CheckConstraint("CK_Assessments_Mode", "\"Mode\" IN ('Practice', 'Assignment', 'Exam')");
                    table.CheckConstraint("CK_Assessments_Penalty", "CAST(\"PenaltyPercent\" AS REAL) >= 0 AND CAST(\"PenaltyPercent\" AS REAL) <= 100");
                    table.CheckConstraint("CK_Assessments_Status", "\"Status\" IN ('Draft', 'Published', 'Closed')");
                    table.ForeignKey(
                        name: "FK_Assessments_Users_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Questions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OwnerUserId = table.Column<long>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Statement = table.Column<string>(type: "TEXT", nullable: false),
                    StarterCode = table.Column<string>(type: "TEXT", nullable: false),
                    Language = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Difficulty = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Tags = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    IsShared = table.Column<bool>(type: "INTEGER", nullable: false),
                    ScoringMode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ReferenceSolution = table.Column<string>(type: "TEXT", nullable: false),
                    IsReady = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Questions", x => x.Id);
                    table.CheckConstraint("CK_Questions_Difficulty", "\"Difficulty\" IN ('Easy', 'Medium', 'Hard')");
                    table.CheckConstraint("CK_Questions_ScoringMode", "\"ScoringMode\" IN ('PartialCredit', 'AllOrNothing')");
                    table.ForeignKey(
                        name: "FK_Questions_Users_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Accommodations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AssessmentId = table.Column<long>(type: "INTEGER", nullable: false),
                    StudentUserId = table.Column<long>(type: "INTEGER", nullable: false),
                    ExtraMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    OpensUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosesUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Accommodations", x => x.Id);
                    table.CheckConstraint("CK_Accommodations_ExtraMinutes", "\"ExtraMinutes\" >= 0");
                    table.CheckConstraint("CK_Accommodations_Window", "\"OpensUtc\" IS NULL OR \"ClosesUtc\" IS NULL OR \"OpensUtc\" < \"ClosesUtc\"");
                    table.ForeignKey(
                        name: "FK_Accommodations_Assessments_AssessmentId",
                        column: x => x.AssessmentId,
                        principalTable: "Assessments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Accommodations_Users_StudentUserId",
                        column: x => x.StudentUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssessmentSections",
                columns: table => new
                {
                    AssessmentId = table.Column<long>(type: "INTEGER", nullable: false),
                    SectionId = table.Column<long>(type: "INTEGER", nullable: false),
                    OpensUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosesUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    TimeLimitMinutes = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssessmentSections", x => new { x.AssessmentId, x.SectionId });
                    table.CheckConstraint("CK_AssessmentSections_TimeLimit", "\"TimeLimitMinutes\" IS NULL OR \"TimeLimitMinutes\" >= 1");
                    table.CheckConstraint("CK_AssessmentSections_Window", "\"OpensUtc\" IS NULL OR \"ClosesUtc\" IS NULL OR \"OpensUtc\" < \"ClosesUtc\"");
                    table.ForeignKey(
                        name: "FK_AssessmentSections_Assessments_AssessmentId",
                        column: x => x.AssessmentId,
                        principalTable: "Assessments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssessmentSections_Sections_SectionId",
                        column: x => x.SectionId,
                        principalTable: "Sections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssessmentQuestions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AssessmentId = table.Column<long>(type: "INTEGER", nullable: false),
                    QuestionId = table.Column<long>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Points = table.Column<decimal>(type: "TEXT", nullable: false),
                    FrozenTitle = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    FrozenStatement = table.Column<string>(type: "TEXT", nullable: true),
                    FrozenStarterCode = table.Column<string>(type: "TEXT", nullable: true),
                    FrozenLanguage = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    FrozenScoringMode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssessmentQuestions", x => x.Id);
                    table.CheckConstraint("CK_AssessmentQuestions_Points", "CAST(\"Points\" AS REAL) > 0");
                    table.ForeignKey(
                        name: "FK_AssessmentQuestions_Assessments_AssessmentId",
                        column: x => x.AssessmentId,
                        principalTable: "Assessments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssessmentQuestions_Questions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "Questions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TestCases",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    QuestionId = table.Column<long>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Input = table.Column<string>(type: "TEXT", nullable: false),
                    ExpectedOutput = table.Column<string>(type: "TEXT", nullable: false),
                    IsHidden = table.Column<bool>(type: "INTEGER", nullable: false),
                    ComparisonKind = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    AbsoluteTolerance = table.Column<double>(type: "REAL", nullable: false),
                    RelativeTolerance = table.Column<double>(type: "REAL", nullable: false),
                    Weight = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestCases", x => x.Id);
                    table.CheckConstraint("CK_TestCases_ComparisonKind", "\"ComparisonKind\" IN ('Exact', 'IgnoreTrailingWhitespace', 'NumericTolerance')");
                    table.CheckConstraint("CK_TestCases_Weight", "CAST(\"Weight\" AS REAL) > 0");
                    table.ForeignKey(
                        name: "FK_TestCases_Questions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "Questions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssessmentTestCases",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AssessmentQuestionId = table.Column<long>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Input = table.Column<string>(type: "TEXT", nullable: false),
                    ExpectedOutput = table.Column<string>(type: "TEXT", nullable: false),
                    IsHidden = table.Column<bool>(type: "INTEGER", nullable: false),
                    ComparisonKind = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    AbsoluteTolerance = table.Column<double>(type: "REAL", nullable: false),
                    RelativeTolerance = table.Column<double>(type: "REAL", nullable: false),
                    Weight = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssessmentTestCases", x => x.Id);
                    table.CheckConstraint("CK_AssessmentTestCases_ComparisonKind", "\"ComparisonKind\" IN ('Exact', 'IgnoreTrailingWhitespace', 'NumericTolerance')");
                    table.CheckConstraint("CK_AssessmentTestCases_Weight", "CAST(\"Weight\" AS REAL) > 0");
                    table.ForeignKey(
                        name: "FK_AssessmentTestCases_AssessmentQuestions_AssessmentQuestionId",
                        column: x => x.AssessmentQuestionId,
                        principalTable: "AssessmentQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Accommodations_AssessmentId_StudentUserId",
                table: "Accommodations",
                columns: new[] { "AssessmentId", "StudentUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Accommodations_StudentUserId",
                table: "Accommodations",
                column: "StudentUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentQuestions_AssessmentId_Position",
                table: "AssessmentQuestions",
                columns: new[] { "AssessmentId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentQuestions_AssessmentId_QuestionId",
                table: "AssessmentQuestions",
                columns: new[] { "AssessmentId", "QuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentQuestions_QuestionId",
                table: "AssessmentQuestions",
                column: "QuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_Assessments_OwnerUserId_Status",
                table: "Assessments",
                columns: new[] { "OwnerUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentSections_SectionId",
                table: "AssessmentSections",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentTestCases_AssessmentQuestionId_Position",
                table: "AssessmentTestCases",
                columns: new[] { "AssessmentQuestionId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Questions_OwnerUserId_Title",
                table: "Questions",
                columns: new[] { "OwnerUserId", "Title" });

            migrationBuilder.CreateIndex(
                name: "IX_TestCases_QuestionId_Position",
                table: "TestCases",
                columns: new[] { "QuestionId", "Position" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Accommodations");

            migrationBuilder.DropTable(
                name: "AssessmentSections");

            migrationBuilder.DropTable(
                name: "AssessmentTestCases");

            migrationBuilder.DropTable(
                name: "TestCases");

            migrationBuilder.DropTable(
                name: "AssessmentQuestions");

            migrationBuilder.DropTable(
                name: "Assessments");

            migrationBuilder.DropTable(
                name: "Questions");
        }
    }
}
