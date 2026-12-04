using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class VehiculosAsientos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "vehiculo_id",
                table: "salida",
                type: "varchar(36)",
                maxLength: 36,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vehiculo_id",
                table: "ruta",
                type: "varchar(36)",
                maxLength: 36,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "vehiculo",
                columns: table => new
                {
                    vehiculo_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    nombre = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    cantidad_asientos = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehiculo", x => x.vehiculo_id);
                    table.CheckConstraint("ck_vehiculo_asientos", "cantidad_asientos IN (22, 28, 42, 46)");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.InsertData(
                table: "vehiculo",
                columns: new[] { "vehiculo_id", "cantidad_asientos", "nombre" },
                values: new object[,]
                {
                    { "VE-22", 22, "Vehículo académico de 22 asientos" },
                    { "VE-28", 28, "Vehículo académico de 28 asientos" },
                    { "VE-42", 42, "Vehículo académico de 42 asientos" },
                    { "VE-46", 46, "Vehículo académico de 46 asientos" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_salida_vehiculo_id",
                table: "salida",
                column: "vehiculo_id");

            migrationBuilder.CreateIndex(
                name: "IX_ruta_vehiculo_id",
                table: "ruta",
                column: "vehiculo_id");

            migrationBuilder.AddForeignKey(
                name: "fk_ruta_vehiculo",
                table: "ruta",
                column: "vehiculo_id",
                principalTable: "vehiculo",
                principalColumn: "vehiculo_id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_salida_vehiculo",
                table: "salida",
                column: "vehiculo_id",
                principalTable: "vehiculo",
                principalColumn: "vehiculo_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_ruta_vehiculo",
                table: "ruta");

            migrationBuilder.DropForeignKey(
                name: "fk_salida_vehiculo",
                table: "salida");

            migrationBuilder.DropTable(
                name: "vehiculo");

            migrationBuilder.DropIndex(
                name: "IX_salida_vehiculo_id",
                table: "salida");

            migrationBuilder.DropIndex(
                name: "IX_ruta_vehiculo_id",
                table: "ruta");

            migrationBuilder.DropColumn(
                name: "vehiculo_id",
                table: "salida");

            migrationBuilder.DropColumn(
                name: "vehiculo_id",
                table: "ruta");
        }
    }
}
