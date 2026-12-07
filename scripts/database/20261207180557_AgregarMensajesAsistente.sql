START TRANSACTION;
CREATE TABLE `mensaje_asistente` (
    `mensaje_id` bigint NOT NULL AUTO_INCREMENT,
    `conversacion_id` char(36) NOT NULL,
    `pasajero_id` varchar(43) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `rol` varchar(10) NOT NULL,
    `contenido` text CHARACTER SET utf8mb4 NOT NULL,
    `fecha_utc` datetime(6) NOT NULL,
    PRIMARY KEY (`mensaje_id`)
);

CREATE INDEX `ix_mensaje_asistente_conversacion` ON `mensaje_asistente` (`conversacion_id`, `mensaje_id`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261207180557_AgregarMensajesAsistente', '10.0.11');

COMMIT;

