using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgentConductor.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Verification-aware planning: the planner declares each subtask's named output fields and the pass/fail
    /// criteria its result is checked against. Both are JSON arrays; existing rows get an empty array.
    /// </summary>
    [DbContext(typeof(AgentConductorDbContext))]
    [Migration("20261021120000_AddSubtaskVerification")]
    public partial class AddSubtaskVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OutputFields",
                table: "Subtasks",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "VerificationCriteria",
                table: "Subtasks",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OutputFields",
                table: "Subtasks");

            migrationBuilder.DropColumn(
                name: "VerificationCriteria",
                table: "Subtasks");
        }
    }
}
