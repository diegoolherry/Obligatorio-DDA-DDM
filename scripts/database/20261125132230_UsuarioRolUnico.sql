START TRANSACTION;
CREATE UNIQUE INDEX `ux_usuario_rol_usuario_id` ON `usuario_rol` (`usuario_id`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261125132230_UsuarioRolUnico', '10.0.11');

COMMIT;
