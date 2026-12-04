START TRANSACTION;
ALTER TABLE `salida` ADD `salida_catalogo_id` varchar(36) NULL;

CREATE UNIQUE INDEX `ux_salida_generada` ON `salida` (`salida_catalogo_id`, `fecha`);

ALTER TABLE `salida` ADD CONSTRAINT `fk_salida_salida_catalogo` FOREIGN KEY (`salida_catalogo_id`) REFERENCES `salida_catalogo` (`salida_id`) ON DELETE RESTRICT;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261204164351_SalidasGeneradas', '10.0.11');

COMMIT;

