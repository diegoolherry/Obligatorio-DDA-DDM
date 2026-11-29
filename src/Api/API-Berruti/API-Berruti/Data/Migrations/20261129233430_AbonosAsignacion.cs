using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AbonosAsignacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "asignacion_abonos",
                columns: table => new
                {
                    asignacion_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    pasajero_id = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    origen_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    destino_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    clave_itinerario = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    vigente_desde = table.Column<DateTime>(type: "date", nullable: false),
                    vigente_hasta = table.Column<DateTime>(type: "date", nullable: false),
                    generacion = table.Column<int>(type: "int", nullable: false),
                    suspendida = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    vigente = table.Column<bool>(type: "tinyint(1)", nullable: true),
                    creado_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    reemplazada_utc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asignacion_abonos", x => x.asignacion_id);
                    table.CheckConstraint("ck_asignacion_abonos_extremos", "origen_id <> destino_id");
                    table.CheckConstraint("ck_asignacion_abonos_generacion", "generacion >= 1");
                    table.CheckConstraint("ck_asignacion_abonos_vigencia", "vigente_hasta >= vigente_desde");
                    table.CheckConstraint("ck_asignacion_abonos_vigente", "(vigente IS NOT NULL AND vigente = 1 AND reemplazada_utc IS NULL) OR (vigente IS NULL AND reemplazada_utc IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_asignacion_abonos_destino",
                        column: x => x.destino_id,
                        principalTable: "parada",
                        principalColumn: "parada_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asignacion_abonos_origen",
                        column: x => x.origen_id,
                        principalTable: "parada",
                        principalColumn: "parada_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asignacion_abonos_pasajero",
                        column: x => x.pasajero_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "abono",
                columns: table => new
                {
                    abono_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    asignacion_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    orden = table.Column<int>(type: "int", nullable: false),
                    extremo_a_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    extremo_b_id = table.Column<string>(type: "varchar(36)", maxLength: 36, nullable: false),
                    iniciales = table.Column<int>(type: "int", nullable: false),
                    saldo = table.Column<int>(type: "int", nullable: false),
                    qr_opaco = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_abono", x => x.abono_id);
                    table.CheckConstraint("ck_abono_extremos", "extremo_a_id <> extremo_b_id");
                    table.CheckConstraint("ck_abono_iniciales", "iniciales >= 1 AND iniciales <= 60");
                    table.CheckConstraint("ck_abono_orden", "orden >= 1");
                    table.CheckConstraint("ck_abono_saldo", "saldo >= 0 AND saldo <= iniciales");
                    table.ForeignKey(
                        name: "fk_abono_asignacion",
                        column: x => x.asignacion_id,
                        principalTable: "asignacion_abonos",
                        principalColumn: "asignacion_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_abono_extremo_a",
                        column: x => x.extremo_a_id,
                        principalTable: "parada",
                        principalColumn: "parada_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_abono_extremo_b",
                        column: x => x.extremo_b_id,
                        principalTable: "parada",
                        principalColumn: "parada_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_abono_extremo_a_id",
                table: "abono",
                column: "extremo_a_id");

            migrationBuilder.CreateIndex(
                name: "IX_abono_extremo_b_id",
                table: "abono",
                column: "extremo_b_id");

            migrationBuilder.CreateIndex(
                name: "uq_abono_asignacion_orden",
                table: "abono",
                columns: new[] { "asignacion_id", "orden" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_abono_qr_opaco",
                table: "abono",
                column: "qr_opaco",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_asignacion_abonos_destino_id",
                table: "asignacion_abonos",
                column: "destino_id");

            migrationBuilder.CreateIndex(
                name: "IX_asignacion_abonos_origen_id",
                table: "asignacion_abonos",
                column: "origen_id");

            migrationBuilder.CreateIndex(
                name: "uq_asignacion_abonos_vigente",
                table: "asignacion_abonos",
                columns: new[] { "pasajero_id", "clave_itinerario", "vigente_desde", "vigente" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abono");

            migrationBuilder.DropTable(
                name: "asignacion_abonos");
        }
    }
}
