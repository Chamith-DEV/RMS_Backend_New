BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211052932_AddVoidSlipAndSystemAudit'
)
BEGIN
    DROP INDEX [IX_PrintJobs_Type_KOTID] ON [PrintJobs];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211052932_AddVoidSlipAndSystemAudit'
)
BEGIN
    ALTER TABLE [PrintJobs] ADD [OrderItemID] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211052932_AddVoidSlipAndSystemAudit'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[AuditLogs]') AND [c].[name] = N'StaffID');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [AuditLogs] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [AuditLogs] ALTER COLUMN [StaffID] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211052932_AddVoidSlipAndSystemAudit'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PrintJobs_OrderItemID_KOTID] ON [PrintJobs] ([OrderItemID], [KOTID]) WHERE [OrderItemID] IS NOT NULL AND [IsReprint] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211052932_AddVoidSlipAndSystemAudit'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PrintJobs_Type_KOTID] ON [PrintJobs] ([Type], [KOTID]) WHERE [KOTID] IS NOT NULL AND [IsReprint] = 0 AND [OrderItemID] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211052932_AddVoidSlipAndSystemAudit'
)
BEGIN
    ALTER TABLE [PrintJobs] ADD CONSTRAINT [FK_PrintJobs_OrderItems_OrderItemID] FOREIGN KEY ([OrderItemID]) REFERENCES [OrderItems] ([OrderItemID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211052932_AddVoidSlipAndSystemAudit'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261211052932_AddVoidSlipAndSystemAudit', N'10.0.9');
END;

COMMIT;
GO

