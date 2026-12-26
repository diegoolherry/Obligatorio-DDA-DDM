using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class VentaMostrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "usuario_id",
                table: "intento_compra",
                type: "varchar(8)",
                maxLength: 8,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(8)",
                oldMaxLength: 8);

            migrationBuilder.AddColumn<string>(
                name: "canal",
                table: "intento_compra",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                // Las compras guardadas, y las altas de la versión anterior durante el despliegue, son web.
                defaultValue: "Web");

            migrationBuilder.CreateTable(
                name: "venta_mostrador",
                columns: table => new
                {
                    compra_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    vendedor_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    agencia_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    medio_pago = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    clave_venta = table.Column<Guid>(type: "char(36)", nullable: false),
                    huella = table.Column<string>(type: "char(64)", nullable: false),
                    nombre_pasajero = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    contacto_pasajero = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_venta_mostrador", x => x.compra_id);
                    table.CheckConstraint("ck_venta_mostrador_medio", "medio_pago IN ('Efectivo')");
                    table.ForeignKey(
                        name: "fk_venta_mostrador_agencia",
                        column: x => x.agencia_id,
                        principalTable: "agencia",
                        principalColumn: "agencia_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_venta_mostrador_compra",
                        column: x => x.compra_id,
                        principalTable: "compra",
                        principalColumn: "compra_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_venta_mostrador_vendedor",
                        column: x => x.vendedor_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.AddCheckConstraint(
                name: "ck_intento_compra_canal",
                table: "intento_compra",
                sql: "(canal = 'Web' AND usuario_id IS NOT NULL) OR (canal = 'Mostrador' AND usuario_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_venta_mostrador_agencia_id",
                table: "venta_mostrador",
                column: "agencia_id");

            migrationBuilder.CreateIndex(
                name: "uq_venta_mostrador_vendedor_clave",
                table: "venta_mostrador",
                columns: new[] { "vendedor_id", "clave_venta" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revertir perdería quién vendió y en qué agencia. Con ventas de mostrador falla en este primer paso, antes de
            // cambiar nada; no se borra ninguna venta.
            migrationBuilder.Sql("ALTER TABLE intento_compra ADD CONSTRAINT ck_reversa_sin_ventas CHECK (canal = 'Web');");
            migrationBuilder.Sql("ALTER TABLE intento_compra DROP CONSTRAINT ck_reversa_sin_ventas;");

            migrationBuilder.DropTable(
                name: "venta_mostrador");

            migrationBuilder.DropCheckConstraint(
                name: "ck_intento_compra_canal",
                table: "intento_compra");

            migrationBuilder.DropColumn(
                name: "canal",
                table: "intento_compra");

            // MySQL no vuelve NOT NULL una columna con clave foránea: se quita y se recrea igual.
            migrationBuilder.DropForeignKey(
                name: "fk_intento_compra_usuario",
                table: "intento_compra");

            migrationBuilder.AlterColumn<string>(
                name: "usuario_id",
                table: "intento_compra",
                type: "varchar(8)",
                maxLength: 8,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(8)",
                oldMaxLength: 8,
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "fk_intento_compra_usuario",
                table: "intento_compra",
                column: "usuario_id",
                principalTable: "usuario",
                principalColumn: "usuario_id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
