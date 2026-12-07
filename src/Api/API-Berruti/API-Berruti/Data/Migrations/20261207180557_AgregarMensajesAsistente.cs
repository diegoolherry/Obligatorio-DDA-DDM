using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AgregarMensajesAsistente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mensaje_asistente",
                columns: table => new
                {
                    mensaje_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    conversacion_id = table.Column<Guid>(type: "char(36)", nullable: false),
                    pasajero_id = table.Column<string>(type: "varchar(43)", maxLength: 43, nullable: false),
                    rol = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    contenido = table.Column<string>(type: "text", nullable: false),
                    fecha_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mensaje_asistente", x => x.mensaje_id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_mensaje_asistente_conversacion",
                table: "mensaje_asistente",
                columns: new[] { "conversacion_id", "mensaje_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mensaje_asistente");
        }
    }
}
