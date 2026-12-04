START TRANSACTION;
ALTER TABLE `tarifa` ADD `estimada` tinyint(1) NOT NULL DEFAULT FALSE;

ALTER TABLE `hora_salida` ADD `estimada` tinyint(1) NOT NULL DEFAULT FALSE;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261204165406_TarifasHorasEstimadas', '10.0.11');

COMMIT;

