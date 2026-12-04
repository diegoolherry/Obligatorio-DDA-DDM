using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditoriaAdministrativa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "auditoria_administrativa",
                columns: table => new
                {
                    auditoria_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    actor_usuario_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    fecha_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    accion = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    recurso = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    identificador_publico_objetivo = table.Column<string>(type: "varchar(43)", maxLength: 43, nullable: false),
                    detalle_seguro = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_auditoria_administrativa", x => x.auditoria_id);
                    table.ForeignKey(
                        name: "fk_auditoria_administrativa_actor",
                        column: x => x.actor_usuario_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_administrativa_actor_usuario_id",
                table: "auditoria_administrativa",
                column: "actor_usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_administrativa_fecha",
                table: "auditoria_administrativa",
                column: "fecha_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "auditoria_administrativa");
        }
    }
}
