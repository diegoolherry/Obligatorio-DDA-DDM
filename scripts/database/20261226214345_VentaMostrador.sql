START TRANSACTION;
ALTER TABLE `intento_compra` MODIFY `usuario_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NULL;

ALTER TABLE `intento_compra` ADD `canal` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL DEFAULT 'Web';

CREATE TABLE `venta_mostrador` (
    `compra_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `vendedor_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `agencia_id` varchar(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `medio_pago` varchar(16) NOT NULL,
    `clave_venta` char(36) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `huella` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `nombre_pasajero` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL,
    `contacto_pasajero` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL,
    PRIMARY KEY (`compra_id`),
    CONSTRAINT `ck_venta_mostrador_medio` CHECK (medio_pago IN ('Efectivo')),
    CONSTRAINT `fk_venta_mostrador_agencia` FOREIGN KEY (`agencia_id`) REFERENCES `agencia` (`agencia_id`) ON DELETE RESTRICT,
    CONSTRAINT `fk_venta_mostrador_compra` FOREIGN KEY (`compra_id`) REFERENCES `compra` (`compra_id`) ON DELETE RESTRICT,
    CONSTRAINT `fk_venta_mostrador_vendedor` FOREIGN KEY (`vendedor_id`) REFERENCES `usuario` (`usuario_id`) ON DELETE RESTRICT
);

ALTER TABLE `intento_compra` ADD CONSTRAINT `ck_intento_compra_canal` CHECK ((canal = 'Web' AND usuario_id IS NOT NULL) OR (canal = 'Mostrador' AND usuario_id IS NULL));

CREATE INDEX `IX_venta_mostrador_agencia_id` ON `venta_mostrador` (`agencia_id`);

CREATE UNIQUE INDEX `uq_venta_mostrador_vendedor_clave` ON `venta_mostrador` (`vendedor_id`, `clave_venta`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261226214345_VentaMostrador', '10.0.11');

COMMIT;
