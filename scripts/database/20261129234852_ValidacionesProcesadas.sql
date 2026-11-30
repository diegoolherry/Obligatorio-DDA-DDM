START TRANSACTION;
CREATE TABLE `validacion_procesada` (
    `id_validacion` varchar(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `cobrador_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `creada_utc` datetime(6) NOT NULL,
    `respuesta_json` longtext NOT NULL,
    PRIMARY KEY (`id_validacion`),
    CONSTRAINT `fk_validacion_procesada_cobrador` FOREIGN KEY (`cobrador_id`) REFERENCES `usuario` (`usuario_id`) ON DELETE RESTRICT
);

CREATE INDEX `IX_validacion_procesada_cobrador_id` ON `validacion_procesada` (`cobrador_id`);

CREATE INDEX `ix_validacion_procesada_creada` ON `validacion_procesada` (`creada_utc`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261129234852_ValidacionesProcesadas', '10.0.11');

COMMIT;

