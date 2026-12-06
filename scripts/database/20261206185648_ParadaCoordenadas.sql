START TRANSACTION;
ALTER TABLE `parada` ADD `latitud` decimal(9,6) NULL;

ALTER TABLE `parada` ADD `longitud` decimal(9,6) NULL;

ALTER TABLE `parada` ADD CONSTRAINT `ck_parada_latitud` CHECK (latitud BETWEEN -90 AND 90);

ALTER TABLE `parada` ADD CONSTRAINT `ck_parada_longitud` CHECK (longitud BETWEEN -180 AND 180);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261206185648_ParadaCoordenadas', '10.0.11');

COMMIT;

