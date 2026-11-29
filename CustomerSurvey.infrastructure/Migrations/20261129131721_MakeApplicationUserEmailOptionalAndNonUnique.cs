using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CustomerSurvey.infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MakeApplicationUserEmailOptionalAndNonUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ApplicationUser_Email",
                table: "ApplicationUser");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "ApplicationUser",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationUser_Email",
                table: "ApplicationUser",
                column: "Email");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Hold the table lock through the rollback transaction so the data cannot change after the checks.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [ApplicationUser] WITH (TABLOCKX, HOLDLOCK) WHERE [Email] IS NULL)
                    THROW 51000, 'Cannot roll back optional email: ApplicationUser contains NULL email addresses.', 1;

                IF EXISTS (SELECT 1 FROM [ApplicationUser] GROUP BY [Email] HAVING COUNT_BIG(*) > 1)
                    THROW 51001, 'Cannot roll back non-unique email: ApplicationUser contains duplicate email addresses.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_ApplicationUser_Email",
                table: "ApplicationUser");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "ApplicationUser",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationUser_Email",
                table: "ApplicationUser",
                column: "Email",
                unique: true);
        }
    }
}
