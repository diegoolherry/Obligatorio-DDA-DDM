START TRANSACTION;
ALTER TABLE `vehiculo` ADD COLUMN `maximo_parados` int NOT NULL DEFAULT 0, ADD CONSTRAINT `ck_vehiculo_maximo_parados` CHECK (maximo_parados BETWEEN 0 AND 50);

ALTER TABLE `intento_compra` ADD COLUMN `acepta_parados` tinyint(1) NOT NULL DEFAULT 0;

ALTER TABLE `tramo_intento_compra` ADD COLUMN `parado` tinyint(1) NOT NULL DEFAULT 0, ADD COLUMN `limite_reservado` int NULL, DROP CHECK `ck_tramo_intento_asiento`, ADD CONSTRAINT `ck_tramo_intento_lugar` CHECK ((parado = 0 AND ((numero_asiento IS NULL AND salida_id IS NULL AND orden_embarque IS NULL AND orden_desembarque IS NULL) OR (numero_asiento IS NOT NULL AND salida_id IS NOT NULL AND orden_embarque IS NOT NULL AND orden_desembarque IS NOT NULL AND orden_embarque < orden_desembarque))) OR (parado = 1 AND politica_asiento = 'AsignacionAutomatica' AND limite_reservado IS NOT NULL AND numero_asiento IS NULL AND salida_id IS NOT NULL AND orden_embarque IS NOT NULL AND orden_desembarque IS NOT NULL AND orden_embarque < orden_desembarque));

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261227024506_LugaresParados', '10.0.11');

COMMIT;
