START TRANSACTION;
ALTER TABLE `intento_compra` DROP INDEX `uq_intento_compra_usuario_clave`, ADD UNIQUE INDEX `uq_intento_compra_usuario_clave` (`clave_creacion`, `usuario_id`);

ALTER TABLE `asignacion_abonos` ADD INDEX `IX_asignacion_abonos_pasajero_id` (`pasajero_id`), DROP INDEX `uq_asignacion_abonos_vigente`, ADD UNIQUE INDEX `uq_asignacion_abonos_vigente` (`clave_itinerario`, `pasajero_id`, `vigente_desde`, `vigente`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261226232715_IndicesClavesForaneas', '10.0.11');

COMMIT;
