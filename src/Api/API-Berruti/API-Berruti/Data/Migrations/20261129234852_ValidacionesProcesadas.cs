using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class ValidacionesProcesadas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "validacion_procesada",
                columns: table => new
                {
                    id_validacion = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    cobrador_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    creada_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    respuesta_json = table.Column<string>(type: "longtext", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_validacion_procesada", x => x.id_validacion);
                    table.ForeignKey(
                        name: "fk_validacion_procesada_cobrador",
                        column: x => x.cobrador_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_validacion_procesada_cobrador_id",
                table: "validacion_procesada",
                column: "cobrador_id");

            migrationBuilder.CreateIndex(
                name: "ix_validacion_procesada_creada",
                table: "validacion_procesada",
                column: "creada_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "validacion_procesada");
        }
    }
}
