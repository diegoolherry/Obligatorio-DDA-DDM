using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class RecuperacionContrasena : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "version_credencial",
                table: "usuario",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "recuperacion_contrasena",
                columns: table => new
                {
                    usuario_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    token_hash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: false),
                    creado_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    vence_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    usado_utc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recuperacion_contrasena", x => x.usuario_id);
                    table.ForeignKey(
                        name: "fk_recuperacion_contrasena_usuario",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "uq_recuperacion_contrasena_token",
                table: "recuperacion_contrasena",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recuperacion_contrasena");

            migrationBuilder.DropColumn(
                name: "version_credencial",
                table: "usuario");
        }
    }
}
