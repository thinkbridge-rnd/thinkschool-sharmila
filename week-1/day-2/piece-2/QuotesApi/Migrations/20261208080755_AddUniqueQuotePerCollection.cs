using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuotesApi.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueQuotePerCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CollectionItem_CollectionId",
                table: "CollectionItem");

            migrationBuilder.CreateIndex(
                name: "IX_CollectionItem_CollectionId_QuoteId",
                table: "CollectionItem",
                columns: new[] { "CollectionId", "QuoteId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CollectionItem_CollectionId_QuoteId",
                table: "CollectionItem");

            migrationBuilder.CreateIndex(
                name: "IX_CollectionItem_CollectionId",
                table: "CollectionItem",
                column: "CollectionId");
        }
    }
}
