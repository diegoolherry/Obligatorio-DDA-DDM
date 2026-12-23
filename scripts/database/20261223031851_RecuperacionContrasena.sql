START TRANSACTION;
ALTER TABLE `usuario` ADD `version_credencial` int NOT NULL DEFAULT 0;

CREATE TABLE `recuperacion_contrasena` (
    `usuario_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `token_hash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `creado_utc` datetime(6) NOT NULL,
    `vence_utc` datetime(6) NOT NULL,
    `usado_utc` datetime(6) NULL,
    PRIMARY KEY (`usuario_id`),
    CONSTRAINT `fk_recuperacion_contrasena_usuario` FOREIGN KEY (`usuario_id`) REFERENCES `usuario` (`usuario_id`) ON DELETE RESTRICT
);

CREATE UNIQUE INDEX `uq_recuperacion_contrasena_token` ON `recuperacion_contrasena` (`token_hash`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261223031851_RecuperacionContrasena', '10.0.11');

COMMIT;
