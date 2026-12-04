using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class SalidasGeneradas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "salida_catalogo_id",
                table: "salida",
                type: "varchar(36)",
                maxLength: 36,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_salida_generada",
                table: "salida",
                columns: new[] { "salida_catalogo_id", "fecha" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_salida_salida_catalogo",
                table: "salida",
                column: "salida_catalogo_id",
                principalTable: "salida_catalogo",
                principalColumn: "salida_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_salida_salida_catalogo",
                table: "salida");

            migrationBuilder.DropIndex(
                name: "ux_salida_generada",
                table: "salida");

            migrationBuilder.DropColumn(
                name: "salida_catalogo_id",
                table: "salida");
        }
    }
}
