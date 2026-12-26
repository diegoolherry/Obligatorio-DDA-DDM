using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    // Con una columna NULL en un índice único que empieza por la columna de la clave foránea, MySQL no comprobaba la
    // referencia. Cada tabla se cambia con un único ALTER TABLE: la unicidad y el índice de la clave no faltan en
    // ningún momento. No se revisan las filas guardadas, así que la migración no falla si hubiera huérfanas.
    public partial class IndicesClavesForaneas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // usuario_id ya tiene su índice propio (IX_intento_compra_usuario_id).
            migrationBuilder.Sql("ALTER TABLE `intento_compra` DROP INDEX `uq_intento_compra_usuario_clave`, "
                + "ADD UNIQUE INDEX `uq_intento_compra_usuario_clave` (`clave_creacion`, `usuario_id`);");
            migrationBuilder.Sql("ALTER TABLE `asignacion_abonos` ADD INDEX `IX_asignacion_abonos_pasajero_id` (`pasajero_id`), "
                + "DROP INDEX `uq_asignacion_abonos_vigente`, "
                + "ADD UNIQUE INDEX `uq_asignacion_abonos_vigente` (`clave_itinerario`, `pasajero_id`, `vigente_desde`, `vigente`);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE `intento_compra` DROP INDEX `uq_intento_compra_usuario_clave`, "
                + "ADD UNIQUE INDEX `uq_intento_compra_usuario_clave` (`usuario_id`, `clave_creacion`);");
            migrationBuilder.Sql("ALTER TABLE `asignacion_abonos` DROP INDEX `uq_asignacion_abonos_vigente`, "
                + "ADD UNIQUE INDEX `uq_asignacion_abonos_vigente` (`pasajero_id`, `clave_itinerario`, `vigente_desde`, `vigente`), "
                + "DROP INDEX `IX_asignacion_abonos_pasajero_id`;");
        }
    }
}
