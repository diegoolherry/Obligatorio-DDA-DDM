START TRANSACTION;
ALTER TABLE `intento_compra` ADD `clave_creacion` char(36) CHARACTER SET ascii COLLATE ascii_bin NULL;

CREATE UNIQUE INDEX `uq_intento_compra_usuario_clave` ON `intento_compra` (`usuario_id`, `clave_creacion`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261204124624_IntentoClaveCreacion', '10.0.11');

COMMIT;
