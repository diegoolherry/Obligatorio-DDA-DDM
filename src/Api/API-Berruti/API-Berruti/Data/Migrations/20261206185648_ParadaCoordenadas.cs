using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class ParadaCoordenadas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "latitud",
                table: "parada",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "longitud",
                table: "parada",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_parada_latitud",
                table: "parada",
                sql: "latitud BETWEEN -90 AND 90");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parada_longitud",
                table: "parada",
                sql: "longitud BETWEEN -180 AND 180");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_parada_latitud",
                table: "parada");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parada_longitud",
                table: "parada");

            migrationBuilder.DropColumn(
                name: "latitud",
                table: "parada");

            migrationBuilder.DropColumn(
                name: "longitud",
                table: "parada");
        }
    }
}
