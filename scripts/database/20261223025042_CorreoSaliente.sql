START TRANSACTION;
CREATE TABLE `correo_saliente` (
    `correo_saliente_id` bigint NOT NULL AUTO_INCREMENT,
    `tipo` varchar(16) NOT NULL,
    `pago_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `destinatario` varchar(254) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `asunto` varchar(150) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `cuerpo` text CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `estado` varchar(16) NOT NULL,
    `creado_utc` datetime(6) NOT NULL,
    PRIMARY KEY (`correo_saliente_id`),
    CONSTRAINT `ck_correo_saliente_estado` CHECK (estado IN ('Simulado')),
    CONSTRAINT `ck_correo_saliente_tipo` CHECK (tipo IN ('Compra', 'Devolucion')),
    CONSTRAINT `fk_correo_saliente_pago` FOREIGN KEY (`pago_id`) REFERENCES `pago` (`pago_id`) ON DELETE RESTRICT
);

CREATE INDEX `IX_correo_saliente_pago_id` ON `correo_saliente` (`pago_id`);

CREATE UNIQUE INDEX `uq_correo_saliente_tipo_pago` ON `correo_saliente` (`tipo`, `pago_id`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261223025042_CorreoSaliente', '10.0.11');

COMMIT;

