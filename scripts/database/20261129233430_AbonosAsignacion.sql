START TRANSACTION;
CREATE TABLE `asignacion_abonos` (
    `asignacion_id` varchar(36) NOT NULL,
    `pasajero_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `origen_id` varchar(36) NOT NULL,
    `destino_id` varchar(36) NOT NULL,
    `clave_itinerario` varchar(120) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `vigente_desde` date NOT NULL,
    `vigente_hasta` date NOT NULL,
    `generacion` int NOT NULL,
    `suspendida` tinyint(1) NOT NULL,
    `vigente` tinyint(1) NULL,
    `creado_utc` datetime(6) NOT NULL,
    `reemplazada_utc` datetime(6) NULL,
    PRIMARY KEY (`asignacion_id`),
    CONSTRAINT `ck_asignacion_abonos_extremos` CHECK (origen_id <> destino_id),
    CONSTRAINT `ck_asignacion_abonos_generacion` CHECK (generacion >= 1),
    CONSTRAINT `ck_asignacion_abonos_vigencia` CHECK (vigente_hasta >= vigente_desde),
    CONSTRAINT `ck_asignacion_abonos_vigente` CHECK ((vigente IS NOT NULL AND vigente = 1 AND reemplazada_utc IS NULL) OR (vigente IS NULL AND reemplazada_utc IS NOT NULL)),
    CONSTRAINT `fk_asignacion_abonos_destino` FOREIGN KEY (`destino_id`) REFERENCES `parada` (`parada_id`) ON DELETE RESTRICT,
    CONSTRAINT `fk_asignacion_abonos_origen` FOREIGN KEY (`origen_id`) REFERENCES `parada` (`parada_id`) ON DELETE RESTRICT,
    CONSTRAINT `fk_asignacion_abonos_pasajero` FOREIGN KEY (`pasajero_id`) REFERENCES `usuario` (`usuario_id`) ON DELETE RESTRICT
);

CREATE TABLE `abono` (
    `abono_id` varchar(36) NOT NULL,
    `asignacion_id` varchar(36) NOT NULL,
    `orden` int NOT NULL,
    `extremo_a_id` varchar(36) NOT NULL,
    `extremo_b_id` varchar(36) NOT NULL,
    `iniciales` int NOT NULL,
    `saldo` int NOT NULL,
    `qr_opaco` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    PRIMARY KEY (`abono_id`),
    CONSTRAINT `ck_abono_extremos` CHECK (extremo_a_id <> extremo_b_id),
    CONSTRAINT `ck_abono_iniciales` CHECK (iniciales >= 1 AND iniciales <= 60),
    CONSTRAINT `ck_abono_orden` CHECK (orden >= 1),
    CONSTRAINT `ck_abono_saldo` CHECK (saldo >= 0 AND saldo <= iniciales),
    CONSTRAINT `fk_abono_asignacion` FOREIGN KEY (`asignacion_id`) REFERENCES `asignacion_abonos` (`asignacion_id`) ON DELETE RESTRICT,
    CONSTRAINT `fk_abono_extremo_a` FOREIGN KEY (`extremo_a_id`) REFERENCES `parada` (`parada_id`) ON DELETE RESTRICT,
    CONSTRAINT `fk_abono_extremo_b` FOREIGN KEY (`extremo_b_id`) REFERENCES `parada` (`parada_id`) ON DELETE RESTRICT
);

CREATE INDEX `IX_abono_extremo_a_id` ON `abono` (`extremo_a_id`);

CREATE INDEX `IX_abono_extremo_b_id` ON `abono` (`extremo_b_id`);

CREATE UNIQUE INDEX `uq_abono_asignacion_orden` ON `abono` (`asignacion_id`, `orden`);

CREATE UNIQUE INDEX `uq_abono_qr_opaco` ON `abono` (`qr_opaco`);

CREATE INDEX `IX_asignacion_abonos_destino_id` ON `asignacion_abonos` (`destino_id`);

CREATE INDEX `IX_asignacion_abonos_origen_id` ON `asignacion_abonos` (`origen_id`);

CREATE UNIQUE INDEX `uq_asignacion_abonos_vigente` ON `asignacion_abonos` (`pasajero_id`, `clave_itinerario`, `vigente_desde`, `vigente`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261129233430_AbonosAsignacion', '10.0.11');

COMMIT;

