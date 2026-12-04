using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class IntentoClaveCreacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "clave_creacion",
                table: "intento_compra",
                type: "char(36)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_intento_compra_usuario_clave",
                table: "intento_compra",
                columns: new[] { "usuario_id", "clave_creacion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_intento_compra_usuario_clave",
                table: "intento_compra");

            migrationBuilder.DropColumn(
                name: "clave_creacion",
                table: "intento_compra");
        }
    }
}
