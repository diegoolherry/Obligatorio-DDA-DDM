using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class VendedoresAgencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rol_nombre",
                table: "rol");

            migrationBuilder.CreateTable(
                name: "agencia",
                columns: table => new
                {
                    agencia_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    nombre = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agencia", x => x.agencia_id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "vendedor_agencia",
                columns: table => new
                {
                    usuario_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    agencia_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vendedor_agencia", x => x.usuario_id);
                    table.ForeignKey(
                        name: "fk_vendedor_agencia_agencia",
                        column: x => x.agencia_id,
                        principalTable: "agencia",
                        principalColumn: "agencia_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vendedor_agencia_usuario",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rol_nombre",
                table: "rol",
                sql: "nombre IN ('Pasajero', 'Cobrador', 'Administrador', 'Vendedor')");

            migrationBuilder.CreateIndex(
                name: "uq_agencia_nombre",
                table: "agencia",
                column: "nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vendedor_agencia_agencia_id",
                table: "vendedor_agencia",
                column: "agencia_id");

            // Una base ya sembrada no vuelve a correr la siembra: el rol se agrega acá, con el id siguiente del contador.
            // En una base vacía no hay contador RO- y no se inserta nada (lo crea la siembra).
            migrationBuilder.Sql(
                "INSERT INTO rol (rol_id, nombre) " +
                "SELECT CONCAT('RO-', GREATEST(c.ultimo, COALESCE((SELECT MAX(CAST(SUBSTRING(rol_id, 4) AS UNSIGNED)) FROM rol), 0)) + 1), 'Vendedor' " +
                "FROM contador_entidad c WHERE c.prefijo = 'RO-' AND NOT EXISTS (SELECT 1 FROM rol WHERE nombre = 'Vendedor');");
            migrationBuilder.Sql(
                "UPDATE contador_entidad SET ultimo = GREATEST(ultimo, COALESCE((SELECT MAX(CAST(SUBSTRING(rol_id, 4) AS UNSIGNED)) FROM rol), 0)) " +
                "WHERE prefijo = 'RO-';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revertir borra las agencias y los vínculos. Con cuentas vendedoras falla en este primer paso (fk_usuario_rol_rol),
            // antes de borrar nada; sin ellas, las agencias creadas se pierden igual.
            migrationBuilder.Sql("DELETE FROM rol WHERE nombre = 'Vendedor';");

            migrationBuilder.DropTable(
                name: "vendedor_agencia");

            migrationBuilder.DropTable(
                name: "agencia");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rol_nombre",
                table: "rol");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rol_nombre",
                table: "rol",
                sql: "nombre IN ('Pasajero', 'Cobrador', 'Administrador')");
        }
    }
}
