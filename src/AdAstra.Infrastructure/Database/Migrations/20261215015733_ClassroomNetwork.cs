using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdAstra.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class ClassroomNetwork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Attempts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AssessmentId = table.Column<long>(type: "INTEGER", nullable: false),
                    StudentUserId = table.Column<long>(type: "INTEGER", nullable: false),
                    StartedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DeadlineUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    FinishedUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attempts", x => x.Id);
                    table.CheckConstraint("CK_Attempts_Deadline", "\"DeadlineUtc\" IS NULL OR \"DeadlineUtc\" > \"StartedUtc\"");
                    table.CheckConstraint("CK_Attempts_Finished", "(\"Status\" = 'InProgress') = (\"FinishedUtc\" IS NULL) AND (\"FinishedUtc\" IS NULL OR \"FinishedUtc\" >= \"StartedUtc\")");
                    table.CheckConstraint("CK_Attempts_Status", "\"Status\" IN ('InProgress', 'Finished', 'TimedOut')");
                    table.ForeignKey(
                        name: "FK_Attempts_Assessments_AssessmentId",
                        column: x => x.AssessmentId,
                        principalTable: "Assessments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Attempts_Users_StudentUserId",
                        column: x => x.StudentUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LabPcs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    RegisteredUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastSeenUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    IsBlocked = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabPcs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Drafts",
                columns: table => new
                {
                    AttemptId = table.Column<long>(type: "INTEGER", nullable: false),
                    AssessmentQuestionId = table.Column<long>(type: "INTEGER", nullable: false),
                    Code = table.Column<string>(type: "TEXT", nullable: false),
                    SavedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Drafts", x => new { x.AttemptId, x.AssessmentQuestionId });
                    table.ForeignKey(
                        name: "FK_Drafts_AssessmentQuestions_AssessmentQuestionId",
                        column: x => x.AssessmentQuestionId,
                        principalTable: "AssessmentQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Drafts_Attempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "Attempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Submissions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AttemptId = table.Column<long>(type: "INTEGER", nullable: false),
                    AssessmentQuestionId = table.Column<long>(type: "INTEGER", nullable: false),
                    Number = table.Column<int>(type: "INTEGER", nullable: false),
                    Code = table.Column<string>(type: "TEXT", nullable: false),
                    IdempotencyKey = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReceivedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    GradedUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Score = table.Column<decimal>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Submissions", x => x.Id);
                    table.CheckConstraint("CK_Submissions_Graded", "(\"Status\" = 'Graded') = (\"GradedUtc\" IS NOT NULL) AND (\"Status\" = 'Graded') = (\"Score\" IS NOT NULL)");
                    table.CheckConstraint("CK_Submissions_Number", "\"Number\" >= 1");
                    table.CheckConstraint("CK_Submissions_Score", "\"Score\" IS NULL OR CAST(\"Score\" AS REAL) >= 0");
                    table.CheckConstraint("CK_Submissions_Status", "\"Status\" IN ('Queued', 'Grading', 'Graded')");
                    table.ForeignKey(
                        name: "FK_Submissions_AssessmentQuestions_AssessmentQuestionId",
                        column: x => x.AssessmentQuestionId,
                        principalTable: "AssessmentQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Submissions_Attempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "Attempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ClientSessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<long>(type: "INTEGER", nullable: false),
                    LabPcId = table.Column<long>(type: "INTEGER", nullable: false),
                    TokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastUsedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndedUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClientSessions", x => x.Id);
                    table.CheckConstraint("CK_ClientSessions_Expiry", "\"ExpiresUtc\" > \"CreatedUtc\"");
                    table.CheckConstraint("CK_ClientSessions_TokenHash", "length(\"TokenHash\") = 64");
                    table.ForeignKey(
                        name: "FK_ClientSessions_LabPcs_LabPcId",
                        column: x => x.LabPcId,
                        principalTable: "LabPcs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClientSessions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubmissionResults",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SubmissionId = table.Column<long>(type: "INTEGER", nullable: false),
                    AssessmentTestCaseId = table.Column<long>(type: "INTEGER", nullable: false),
                    Outcome = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Verdict = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubmissionResults", x => x.Id);
                    table.CheckConstraint("CK_SubmissionResults_Outcome", "\"Outcome\" IN ('Success', 'CompileError', 'RuntimeError', 'TimedOut', 'OutputLimitExceeded', 'Cancelled', 'InternalError')");
                    table.CheckConstraint("CK_SubmissionResults_Verdict", "\"Verdict\" IN ('Passed', 'Failed', 'NotGraded')");
                    table.ForeignKey(
                        name: "FK_SubmissionResults_AssessmentTestCases_AssessmentTestCaseId",
                        column: x => x.AssessmentTestCaseId,
                        principalTable: "AssessmentTestCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubmissionResults_Submissions_SubmissionId",
                        column: x => x.SubmissionId,
                        principalTable: "Submissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Attempts_AssessmentId_StudentUserId",
                table: "Attempts",
                columns: new[] { "AssessmentId", "StudentUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Attempts_StudentUserId",
                table: "Attempts",
                column: "StudentUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ClientSessions_LabPcId",
                table: "ClientSessions",
                column: "LabPcId");

            migrationBuilder.CreateIndex(
                name: "IX_ClientSessions_TokenHash",
                table: "ClientSessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClientSessions_UserId",
                table: "ClientSessions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Drafts_AssessmentQuestionId",
                table: "Drafts",
                column: "AssessmentQuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_LabPcs_Name",
                table: "LabPcs",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubmissionResults_AssessmentTestCaseId",
                table: "SubmissionResults",
                column: "AssessmentTestCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_SubmissionResults_SubmissionId_AssessmentTestCaseId",
                table: "SubmissionResults",
                columns: new[] { "SubmissionId", "AssessmentTestCaseId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Submissions_AssessmentQuestionId",
                table: "Submissions",
                column: "AssessmentQuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_Submissions_AttemptId_AssessmentQuestionId_Number",
                table: "Submissions",
                columns: new[] { "AttemptId", "AssessmentQuestionId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Submissions_AttemptId_IdempotencyKey",
                table: "Submissions",
                columns: new[] { "AttemptId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Submissions_Status",
                table: "Submissions",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClientSessions");

            migrationBuilder.DropTable(
                name: "Drafts");

            migrationBuilder.DropTable(
                name: "SubmissionResults");

            migrationBuilder.DropTable(
                name: "LabPcs");

            migrationBuilder.DropTable(
                name: "Submissions");

            migrationBuilder.DropTable(
                name: "Attempts");
        }
    }
}
