using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberBooking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReminderHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReminderHours",
                table: "Shops",
                type: "int",
                nullable: false,
                // Existing shops start with reminders 24 hours ahead. Only here, not as a column default in the
                // model: EF would then treat 0 ("reminders off") as "not set" on insert and store 24 instead.
                defaultValue: 24);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReminderHours",
                table: "Shops");
        }
    }
}
