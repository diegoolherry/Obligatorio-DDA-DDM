START TRANSACTION;
ALTER TABLE `salida` ADD `vehiculo_id` varchar(36) NULL;

ALTER TABLE `ruta` ADD `vehiculo_id` varchar(36) NULL;

CREATE TABLE `vehiculo` (
    `vehiculo_id` varchar(36) NOT NULL,
    `nombre` varchar(100) NOT NULL,
    `cantidad_asientos` int NOT NULL,
    PRIMARY KEY (`vehiculo_id`),
    CONSTRAINT `ck_vehiculo_asientos` CHECK (cantidad_asientos IN (22, 28, 42, 46))
);

INSERT INTO `vehiculo` (`vehiculo_id`, `cantidad_asientos`, `nombre`)
VALUES ('VE-22', 22, 'Vehículo académico de 22 asientos');
SELECT ROW_COUNT();

INSERT INTO `vehiculo` (`vehiculo_id`, `cantidad_asientos`, `nombre`)
VALUES ('VE-28', 28, 'Vehículo académico de 28 asientos');
SELECT ROW_COUNT();

INSERT INTO `vehiculo` (`vehiculo_id`, `cantidad_asientos`, `nombre`)
VALUES ('VE-42', 42, 'Vehículo académico de 42 asientos');
SELECT ROW_COUNT();

INSERT INTO `vehiculo` (`vehiculo_id`, `cantidad_asientos`, `nombre`)
VALUES ('VE-46', 46, 'Vehículo académico de 46 asientos');
SELECT ROW_COUNT();


CREATE INDEX `IX_salida_vehiculo_id` ON `salida` (`vehiculo_id`);

CREATE INDEX `IX_ruta_vehiculo_id` ON `ruta` (`vehiculo_id`);

ALTER TABLE `ruta` ADD CONSTRAINT `fk_ruta_vehiculo` FOREIGN KEY (`vehiculo_id`) REFERENCES `vehiculo` (`vehiculo_id`) ON DELETE RESTRICT;

ALTER TABLE `salida` ADD CONSTRAINT `fk_salida_vehiculo` FOREIGN KEY (`vehiculo_id`) REFERENCES `vehiculo` (`vehiculo_id`) ON DELETE RESTRICT;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261203233919_VehiculosAsientos', '10.0.11');

COMMIT;

