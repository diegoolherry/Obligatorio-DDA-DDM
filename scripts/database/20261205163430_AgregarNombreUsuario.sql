START TRANSACTION;
ALTER TABLE `usuario` ADD `nombre` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL DEFAULT '';

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261205163430_AgregarNombreUsuario', '10.0.11');

COMMIT;

