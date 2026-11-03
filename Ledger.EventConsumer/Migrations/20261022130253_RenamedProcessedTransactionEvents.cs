using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ledger.EventConsumer.Migrations
{
    /// <inheritdoc />
    public partial class RenamedProcessedTransactionEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ProcessedTransactionEventSet",
                table: "ProcessedTransactionEventSet");

            migrationBuilder.RenameTable(
                name: "ProcessedTransactionEventSet",
                newName: "ProcessedTransactionEvents");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ProcessedTransactionEvents",
                table: "ProcessedTransactionEvents",
                column: "MessageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ProcessedTransactionEvents",
                table: "ProcessedTransactionEvents");

            migrationBuilder.RenameTable(
                name: "ProcessedTransactionEvents",
                newName: "ProcessedTransactionEventSet");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ProcessedTransactionEventSet",
                table: "ProcessedTransactionEventSet",
                column: "MessageId");
        }
    }
}
