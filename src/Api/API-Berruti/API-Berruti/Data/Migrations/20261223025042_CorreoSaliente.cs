using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class CorreoSaliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "correo_saliente",
                columns: table => new
                {
                    correo_saliente_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    tipo = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    pago_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    destinatario = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: false),
                    asunto = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    cuerpo = table.Column<string>(type: "text", nullable: false),
                    estado = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    creado_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_correo_saliente", x => x.correo_saliente_id);
                    table.CheckConstraint("ck_correo_saliente_estado", "estado IN ('Simulado')");
                    table.CheckConstraint("ck_correo_saliente_tipo", "tipo IN ('Compra', 'Devolucion')");
                    table.ForeignKey(
                        name: "fk_correo_saliente_pago",
                        column: x => x.pago_id,
                        principalTable: "pago",
                        principalColumn: "pago_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_correo_saliente_pago_id",
                table: "correo_saliente",
                column: "pago_id");

            migrationBuilder.CreateIndex(
                name: "uq_correo_saliente_tipo_pago",
                table: "correo_saliente",
                columns: new[] { "tipo", "pago_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "correo_saliente");
        }
    }
}
