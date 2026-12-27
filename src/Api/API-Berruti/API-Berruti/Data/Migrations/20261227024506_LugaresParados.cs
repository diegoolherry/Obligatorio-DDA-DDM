using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Berruti.Data.Migrations
{
    /// <inheritdoc />
    // FIN-048: solo agrega columnas con valor por defecto y restricciones; las filas guardadas no cambian. Un único ALTER
    // TABLE por tabla (cada uno atómico). MySQL no revierte el DDL: si se corta, ver docs/how-to/deploy-railway.md.
    public partial class LugaresParados : Migration
    {
        private const string Asiento = "(numero_asiento IS NULL AND salida_id IS NULL AND orden_embarque IS NULL AND orden_desembarque IS NULL) "
            + "OR (numero_asiento IS NOT NULL AND salida_id IS NOT NULL AND orden_embarque IS NOT NULL AND orden_desembarque IS NOT NULL "
            + "AND orden_embarque < orden_desembarque)";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE `vehiculo` ADD COLUMN `maximo_parados` int NOT NULL DEFAULT 0, "
                + "ADD CONSTRAINT `ck_vehiculo_maximo_parados` CHECK (maximo_parados BETWEEN 0 AND 50);");
            migrationBuilder.Sql("ALTER TABLE `intento_compra` ADD COLUMN `acepta_parados` tinyint(1) NOT NULL DEFAULT 0;");
            // La restricción anterior se reemplaza en la misma sentencia: en ningún momento falta.
            migrationBuilder.Sql("ALTER TABLE `tramo_intento_compra` ADD COLUMN `parado` tinyint(1) NOT NULL DEFAULT 0, "
                + "ADD COLUMN `limite_reservado` int NULL, DROP CHECK `ck_tramo_intento_asiento`, "
                + "ADD CONSTRAINT `ck_tramo_intento_lugar` CHECK ((parado = 0 AND (" + Asiento + ")) "
                + "OR (parado = 1 AND politica_asiento = 'AsignacionAutomatica' AND limite_reservado IS NOT NULL AND numero_asiento IS NULL "
                + "AND salida_id IS NOT NULL AND orden_embarque IS NOT NULL AND orden_desembarque IS NOT NULL AND orden_embarque < orden_desembarque));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revertir perdería qué pasajes van parados. Con alguno guardado falla en este primer paso, antes de cambiar nada.
            migrationBuilder.Sql("ALTER TABLE `tramo_intento_compra` ADD CONSTRAINT `ck_reversa_sin_parados` CHECK (parado = 0);");
            migrationBuilder.Sql("ALTER TABLE `tramo_intento_compra` DROP CHECK `ck_reversa_sin_parados`, DROP CHECK `ck_tramo_intento_lugar`, "
                + "DROP COLUMN `parado`, DROP COLUMN `limite_reservado`, ADD CONSTRAINT `ck_tramo_intento_asiento` CHECK (" + Asiento + ");");
            migrationBuilder.Sql("ALTER TABLE `intento_compra` DROP COLUMN `acepta_parados`;");
            migrationBuilder.Sql("ALTER TABLE `vehiculo` DROP CHECK `ck_vehiculo_maximo_parados`, DROP COLUMN `maximo_parados`;");
        }
    }
}
