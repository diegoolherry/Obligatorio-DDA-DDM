START TRANSACTION;
CREATE TABLE `auditoria_administrativa` (
    `auditoria_id` bigint NOT NULL AUTO_INCREMENT,
    `actor_usuario_id` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `fecha_utc` datetime(6) NOT NULL,
    `accion` varchar(40) NOT NULL,
    `recurso` varchar(40) NOT NULL,
    `identificador_publico_objetivo` varchar(43) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    `detalle_seguro` varchar(64) NOT NULL,
    PRIMARY KEY (`auditoria_id`),
    CONSTRAINT `fk_auditoria_administrativa_actor` FOREIGN KEY (`actor_usuario_id`) REFERENCES `usuario` (`usuario_id`) ON DELETE RESTRICT
);

CREATE INDEX `IX_auditoria_administrativa_actor_usuario_id` ON `auditoria_administrativa` (`actor_usuario_id`);

CREATE INDEX `ix_auditoria_administrativa_fecha` ON `auditoria_administrativa` (`fecha_utc`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261204203920_AuditoriaAdministrativa', '10.0.11');

COMMIT;

