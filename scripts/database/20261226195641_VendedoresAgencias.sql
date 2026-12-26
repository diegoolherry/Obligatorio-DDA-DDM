START TRANSACTION;
ALTER TABLE `rol` DROP CONSTRAINT `ck_rol_nombre`;

CREATE TABLE `agencia` (
    `agencia_id` varchar(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `nombre` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
    PRIMARY KEY (`agencia_id`)
);

CREATE TABLE `vendedor_agencia` (
    `usuario_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `agencia_id` varchar(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    PRIMARY KEY (`usuario_id`),
    CONSTRAINT `fk_vendedor_agencia_agencia` FOREIGN KEY (`agencia_id`) REFERENCES `agencia` (`agencia_id`) ON DELETE RESTRICT,
    CONSTRAINT `fk_vendedor_agencia_usuario` FOREIGN KEY (`usuario_id`) REFERENCES `usuario` (`usuario_id`) ON DELETE RESTRICT
);

ALTER TABLE `rol` ADD CONSTRAINT `ck_rol_nombre` CHECK (nombre IN ('Pasajero', 'Cobrador', 'Administrador', 'Vendedor'));

CREATE UNIQUE INDEX `uq_agencia_nombre` ON `agencia` (`nombre`);

CREATE INDEX `IX_vendedor_agencia_agencia_id` ON `vendedor_agencia` (`agencia_id`);

INSERT INTO rol (rol_id, nombre) SELECT CONCAT('RO-', GREATEST(c.ultimo, COALESCE((SELECT MAX(CAST(SUBSTRING(rol_id, 4) AS UNSIGNED)) FROM rol), 0)) + 1), 'Vendedor' FROM contador_entidad c WHERE c.prefijo = 'RO-' AND NOT EXISTS (SELECT 1 FROM rol WHERE nombre = 'Vendedor');

UPDATE contador_entidad SET ultimo = GREATEST(ultimo, COALESCE((SELECT MAX(CAST(SUBSTRING(rol_id, 4) AS UNSIGNED)) FROM rol), 0)) WHERE prefijo = 'RO-';

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261226195641_VendedoresAgencias', '10.0.11');

COMMIT;
