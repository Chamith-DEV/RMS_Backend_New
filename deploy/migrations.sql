/* ============================================================================
   SUPERSEDED. DO NOT SHIP THIS FILE.
   This is an old copy of the schema script. It stops at migration 20261117044034_AddOrderTaxName and is
   MISSING AddAuditLogDetails, AddReportIndexes and AddLoginLockouts. Running a current API against it
   fails or misbehaves.
   Use deploy\out\rms-schema.sql (version 1.0.0, all 27 migrations) or regenerate it for every release:
     dotnet ef migrations script --idempotent --project RMS.Infrastructure --startup-project RMS.API --output deploy\out\rms-schema.sql
   (run in the default Development environment, not Production). See INSTALL_BACKEND.md section 6.
   Left in place unchanged below this comment only until it is deleted.
   ============================================================================ */
IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Customers] (
        [CustomerID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [Email] nvarchar(max) NULL,
        [Phone] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Customers] PRIMARY KEY ([CustomerID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Discounts] (
        [DiscountID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [DiscountCategory] int NOT NULL,
        [DiscountType] int NOT NULL,
        [Value] decimal(10,2) NOT NULL,
        [StartDate] date NULL,
        [EndDate] date NULL,
        [BankName] nvarchar(max) NULL,
        [MinQuantity] int NULL,
        [MinOrderAmount] decimal(10,2) NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Discounts] PRIMARY KEY ([DiscountID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [MenuCategories] (
        [CategoryID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_MenuCategories] PRIMARY KEY ([CategoryID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Modifiers] (
        [ModifierID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [ExtraPrice] decimal(10,2) NOT NULL,
        [Station] int NOT NULL,
        CONSTRAINT [PK_Modifiers] PRIMARY KEY ([ModifierID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Permissions] (
        [PermissionID] int NOT NULL IDENTITY,
        [PermissionName] nvarchar(max) NOT NULL,
        [Module] nvarchar(max) NULL,
        CONSTRAINT [PK_Permissions] PRIMARY KEY ([PermissionID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [RestaurantTables] (
        [TableID] int NOT NULL IDENTITY,
        [TableNumber] nvarchar(450) NOT NULL,
        [Section] nvarchar(max) NULL,
        [Status] int NOT NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_RestaurantTables] PRIMARY KEY ([TableID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Roles] (
        [RoleID] int NOT NULL IDENTITY,
        [RoleName] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_Roles] PRIMARY KEY ([RoleID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Suppliers] (
        [SupplierID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [ContactPerson] nvarchar(max) NULL,
        [Phone] nvarchar(max) NULL,
        [Email] nvarchar(max) NULL,
        CONSTRAINT [PK_Suppliers] PRIMARY KEY ([SupplierID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [MenuItems] (
        [MenuItemID] int NOT NULL IDENTITY,
        [CategoryID] int NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Description] nvarchar(max) NULL,
        [Price] decimal(10,2) NOT NULL,
        [Station] int NOT NULL,
        [IsAvailable] bit NOT NULL,
        CONSTRAINT [PK_MenuItems] PRIMARY KEY ([MenuItemID]),
        CONSTRAINT [FK_MenuItems_MenuCategories_CategoryID] FOREIGN KEY ([CategoryID]) REFERENCES [MenuCategories] ([CategoryID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [RolePermissions] (
        [RoleID] int NOT NULL,
        [PermissionID] int NOT NULL,
        CONSTRAINT [PK_RolePermissions] PRIMARY KEY ([RoleID], [PermissionID]),
        CONSTRAINT [FK_RolePermissions_Permissions_PermissionID] FOREIGN KEY ([PermissionID]) REFERENCES [Permissions] ([PermissionID]) ON DELETE CASCADE,
        CONSTRAINT [FK_RolePermissions_Roles_RoleID] FOREIGN KEY ([RoleID]) REFERENCES [Roles] ([RoleID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Staff] (
        [StaffID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [Username] nvarchar(450) NOT NULL,
        [PasswordHash] nvarchar(max) NOT NULL,
        [Phone] nvarchar(max) NULL,
        [Email] nvarchar(max) NULL,
        [IsActive] bit NOT NULL,
        [RoleID] int NOT NULL,
        CONSTRAINT [PK_Staff] PRIMARY KEY ([StaffID]),
        CONSTRAINT [FK_Staff_Roles_RoleID] FOREIGN KEY ([RoleID]) REFERENCES [Roles] ([RoleID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [InventoryItems] (
        [ItemID] int NOT NULL IDENTITY,
        [ItemCode] nvarchar(450) NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [Category] nvarchar(max) NULL,
        [UnitOfMeasure] nvarchar(max) NOT NULL,
        [ReorderLevel] decimal(10,3) NOT NULL,
        [StockQuantity] decimal(10,3) NOT NULL,
        [SupplierID] int NOT NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_InventoryItems] PRIMARY KEY ([ItemID]),
        CONSTRAINT [FK_InventoryItems_Suppliers_SupplierID] FOREIGN KEY ([SupplierID]) REFERENCES [Suppliers] ([SupplierID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [DiscountMenuItems] (
        [DiscountID] int NOT NULL,
        [MenuItemID] int NOT NULL,
        CONSTRAINT [PK_DiscountMenuItems] PRIMARY KEY ([DiscountID], [MenuItemID]),
        CONSTRAINT [FK_DiscountMenuItems_Discounts_DiscountID] FOREIGN KEY ([DiscountID]) REFERENCES [Discounts] ([DiscountID]) ON DELETE CASCADE,
        CONSTRAINT [FK_DiscountMenuItems_MenuItems_MenuItemID] FOREIGN KEY ([MenuItemID]) REFERENCES [MenuItems] ([MenuItemID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [MenuItemModifiers] (
        [MenuItemID] int NOT NULL,
        [ModifierID] int NOT NULL,
        CONSTRAINT [PK_MenuItemModifiers] PRIMARY KEY ([MenuItemID], [ModifierID]),
        CONSTRAINT [FK_MenuItemModifiers_MenuItems_MenuItemID] FOREIGN KEY ([MenuItemID]) REFERENCES [MenuItems] ([MenuItemID]) ON DELETE CASCADE,
        CONSTRAINT [FK_MenuItemModifiers_Modifiers_ModifierID] FOREIGN KEY ([ModifierID]) REFERENCES [Modifiers] ([ModifierID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [GRNs] (
        [GRNID] int NOT NULL IDENTITY,
        [SupplierID] int NOT NULL,
        [ReceivedByStaffID] int NOT NULL,
        [ReceivedDate] datetime2 NOT NULL,
        [Notes] nvarchar(max) NULL,
        CONSTRAINT [PK_GRNs] PRIMARY KEY ([GRNID]),
        CONSTRAINT [FK_GRNs_Staff_ReceivedByStaffID] FOREIGN KEY ([ReceivedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_GRNs_Suppliers_SupplierID] FOREIGN KEY ([SupplierID]) REFERENCES [Suppliers] ([SupplierID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [LoginLogs] (
        [LoginLogID] int NOT NULL IDENTITY,
        [StaffID] int NULL,
        [UsernameAttempted] nvarchar(max) NOT NULL,
        [LoginTime] datetime2 NOT NULL,
        [LogoutTime] datetime2 NULL,
        [Status] int NOT NULL,
        [DeviceInfo] nvarchar(max) NULL,
        CONSTRAINT [PK_LoginLogs] PRIMARY KEY ([LoginLogID]),
        CONSTRAINT [FK_LoginLogs_Staff_StaffID] FOREIGN KEY ([StaffID]) REFERENCES [Staff] ([StaffID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Reservations] (
        [ReservationID] int NOT NULL IDENTITY,
        [CustomerID] int NOT NULL,
        [TableID] int NOT NULL,
        [CreatedByStaffID] int NOT NULL,
        [ReservationDate] date NOT NULL,
        [ReservationTime] time NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Reservations] PRIMARY KEY ([ReservationID]),
        CONSTRAINT [FK_Reservations_Customers_CustomerID] FOREIGN KEY ([CustomerID]) REFERENCES [Customers] ([CustomerID]) ON DELETE CASCADE,
        CONSTRAINT [FK_Reservations_RestaurantTables_TableID] FOREIGN KEY ([TableID]) REFERENCES [RestaurantTables] ([TableID]) ON DELETE CASCADE,
        CONSTRAINT [FK_Reservations_Staff_CreatedByStaffID] FOREIGN KEY ([CreatedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [StockIssues] (
        [StockIssueID] int NOT NULL IDENTITY,
        [Department] int NOT NULL,
        [IssuedByStaffID] int NOT NULL,
        [IssuedDate] datetime2 NOT NULL,
        CONSTRAINT [PK_StockIssues] PRIMARY KEY ([StockIssueID]),
        CONSTRAINT [FK_StockIssues_Staff_IssuedByStaffID] FOREIGN KEY ([IssuedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [StockAdjustments] (
        [AdjustmentID] int NOT NULL IDENTITY,
        [ItemID] int NOT NULL,
        [AdjustedByStaffID] int NOT NULL,
        [QuantityChange] decimal(10,3) NOT NULL,
        [Reason] nvarchar(max) NULL,
        [AdjustmentDate] datetime2 NOT NULL,
        [StaffID] int NULL,
        CONSTRAINT [PK_StockAdjustments] PRIMARY KEY ([AdjustmentID]),
        CONSTRAINT [FK_StockAdjustments_InventoryItems_ItemID] FOREIGN KEY ([ItemID]) REFERENCES [InventoryItems] ([ItemID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockAdjustments_Staff_AdjustedByStaffID] FOREIGN KEY ([AdjustedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockAdjustments_Staff_StaffID] FOREIGN KEY ([StaffID]) REFERENCES [Staff] ([StaffID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [GRNItems] (
        [GRNItemID] int NOT NULL IDENTITY,
        [GRNID] int NOT NULL,
        [ItemID] int NOT NULL,
        [Quantity] decimal(10,3) NOT NULL,
        [UnitCost] decimal(10,2) NOT NULL,
        CONSTRAINT [PK_GRNItems] PRIMARY KEY ([GRNItemID]),
        CONSTRAINT [FK_GRNItems_GRNs_GRNID] FOREIGN KEY ([GRNID]) REFERENCES [GRNs] ([GRNID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_GRNItems_InventoryItems_ItemID] FOREIGN KEY ([ItemID]) REFERENCES [InventoryItems] ([ItemID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Orders] (
        [OrderID] int NOT NULL IDENTITY,
        [CreatedByStaffID] int NOT NULL,
        [CustomerID] int NULL,
        [ReservationID] int NULL,
        [OrderDateTime] datetime2 NOT NULL,
        [TotalAmount] decimal(10,2) NOT NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Orders] PRIMARY KEY ([OrderID]),
        CONSTRAINT [FK_Orders_Customers_CustomerID] FOREIGN KEY ([CustomerID]) REFERENCES [Customers] ([CustomerID]),
        CONSTRAINT [FK_Orders_Reservations_ReservationID] FOREIGN KEY ([ReservationID]) REFERENCES [Reservations] ([ReservationID]),
        CONSTRAINT [FK_Orders_Staff_CreatedByStaffID] FOREIGN KEY ([CreatedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [StockIssueItems] (
        [StockIssueItemID] int NOT NULL IDENTITY,
        [StockIssueID] int NOT NULL,
        [ItemID] int NOT NULL,
        [Quantity] decimal(10,3) NOT NULL,
        CONSTRAINT [PK_StockIssueItems] PRIMARY KEY ([StockIssueItemID]),
        CONSTRAINT [FK_StockIssueItems_InventoryItems_ItemID] FOREIGN KEY ([ItemID]) REFERENCES [InventoryItems] ([ItemID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockIssueItems_StockIssues_StockIssueID] FOREIGN KEY ([StockIssueID]) REFERENCES [StockIssues] ([StockIssueID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [AuditLogID] int NOT NULL IDENTITY,
        [StaffID] int NOT NULL,
        [Module] nvarchar(max) NOT NULL,
        [ActionType] nvarchar(max) NOT NULL,
        [EntityName] nvarchar(max) NULL,
        [EntityID] int NULL,
        [OldValue] nvarchar(max) NULL,
        [NewValue] nvarchar(max) NULL,
        [Timestamp] datetime2 NOT NULL,
        [OrderID] int NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([AuditLogID]),
        CONSTRAINT [FK_AuditLogs_Orders_OrderID] FOREIGN KEY ([OrderID]) REFERENCES [Orders] ([OrderID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_AuditLogs_Staff_StaffID] FOREIGN KEY ([StaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [DineInOrders] (
        [OrderID] int NOT NULL,
        [TableID] int NOT NULL,
        CONSTRAINT [PK_DineInOrders] PRIMARY KEY ([OrderID]),
        CONSTRAINT [FK_DineInOrders_Orders_OrderID] FOREIGN KEY ([OrderID]) REFERENCES [Orders] ([OrderID]) ON DELETE CASCADE,
        CONSTRAINT [FK_DineInOrders_RestaurantTables_TableID] FOREIGN KEY ([TableID]) REFERENCES [RestaurantTables] ([TableID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [KitchenTickets] (
        [KOTID] int NOT NULL IDENTITY,
        [OrderID] int NOT NULL,
        [Station] int NOT NULL,
        [Status] int NOT NULL,
        [AcceptedByStaffID] int NULL,
        [SentAt] datetime2 NOT NULL,
        [AcceptedAt] datetime2 NULL,
        [ReadyAt] datetime2 NULL,
        CONSTRAINT [PK_KitchenTickets] PRIMARY KEY ([KOTID]),
        CONSTRAINT [FK_KitchenTickets_Orders_OrderID] FOREIGN KEY ([OrderID]) REFERENCES [Orders] ([OrderID]) ON DELETE CASCADE,
        CONSTRAINT [FK_KitchenTickets_Staff_AcceptedByStaffID] FOREIGN KEY ([AcceptedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [OrderDiscounts] (
        [OrderDiscountID] int NOT NULL IDENTITY,
        [OrderID] int NOT NULL,
        [DiscountID] int NOT NULL,
        [AppliedByStaffID] int NOT NULL,
        [AmountApplied] decimal(10,2) NOT NULL,
        [AppliedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_OrderDiscounts] PRIMARY KEY ([OrderDiscountID]),
        CONSTRAINT [FK_OrderDiscounts_Discounts_DiscountID] FOREIGN KEY ([DiscountID]) REFERENCES [Discounts] ([DiscountID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_OrderDiscounts_Orders_OrderID] FOREIGN KEY ([OrderID]) REFERENCES [Orders] ([OrderID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_OrderDiscounts_Staff_AppliedByStaffID] FOREIGN KEY ([AppliedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [OrderItems] (
        [OrderItemID] int NOT NULL IDENTITY,
        [OrderID] int NOT NULL,
        [MenuItemID] int NOT NULL,
        [Quantity] int NOT NULL,
        [UnitPrice] decimal(10,2) NOT NULL,
        [SpecialInstructions] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [IsVoided] bit NOT NULL,
        [VoidedByStaffID] int NULL,
        [VoidReason] nvarchar(max) NULL,
        [VoidedAt] datetime2 NULL,
        CONSTRAINT [PK_OrderItems] PRIMARY KEY ([OrderItemID]),
        CONSTRAINT [FK_OrderItems_MenuItems_MenuItemID] FOREIGN KEY ([MenuItemID]) REFERENCES [MenuItems] ([MenuItemID]) ON DELETE CASCADE,
        CONSTRAINT [FK_OrderItems_Orders_OrderID] FOREIGN KEY ([OrderID]) REFERENCES [Orders] ([OrderID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_OrderItems_Staff_VoidedByStaffID] FOREIGN KEY ([VoidedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Payments] (
        [PaymentID] int NOT NULL IDENTITY,
        [OrderID] int NOT NULL,
        [ProcessedByStaffID] int NOT NULL,
        [CollectedByStaffID] int NULL,
        [Amount] decimal(10,2) NOT NULL,
        [TaxAmount] decimal(10,2) NOT NULL,
        [DiscountAmount] decimal(10,2) NOT NULL,
        [PaymentMethod] int NOT NULL,
        [PaymentStatus] int NOT NULL,
        [PaymentDate] datetime2 NOT NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([PaymentID]),
        CONSTRAINT [FK_Payments_Orders_OrderID] FOREIGN KEY ([OrderID]) REFERENCES [Orders] ([OrderID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Payments_Staff_CollectedByStaffID] FOREIGN KEY ([CollectedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Payments_Staff_ProcessedByStaffID] FOREIGN KEY ([ProcessedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [TakeawayOrders] (
        [OrderID] int NOT NULL,
        CONSTRAINT [PK_TakeawayOrders] PRIMARY KEY ([OrderID]),
        CONSTRAINT [FK_TakeawayOrders_Orders_OrderID] FOREIGN KEY ([OrderID]) REFERENCES [Orders] ([OrderID]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [KitchenTicketItems] (
        [KitchenTicketItemID] int NOT NULL IDENTITY,
        [KOTID] int NOT NULL,
        [OrderItemID] int NOT NULL,
        CONSTRAINT [PK_KitchenTicketItems] PRIMARY KEY ([KitchenTicketItemID]),
        CONSTRAINT [FK_KitchenTicketItems_KitchenTickets_KOTID] FOREIGN KEY ([KOTID]) REFERENCES [KitchenTickets] ([KOTID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_KitchenTicketItems_OrderItems_OrderItemID] FOREIGN KEY ([OrderItemID]) REFERENCES [OrderItems] ([OrderItemID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [OrderItemModifiers] (
        [OrderItemModifierID] int NOT NULL IDENTITY,
        [OrderItemID] int NOT NULL,
        [ModifierID] int NOT NULL,
        [Quantity] int NOT NULL,
        [PriceAtOrder] decimal(10,2) NOT NULL,
        CONSTRAINT [PK_OrderItemModifiers] PRIMARY KEY ([OrderItemModifierID]),
        CONSTRAINT [FK_OrderItemModifiers_Modifiers_ModifierID] FOREIGN KEY ([ModifierID]) REFERENCES [Modifiers] ([ModifierID]) ON DELETE CASCADE,
        CONSTRAINT [FK_OrderItemModifiers_OrderItems_OrderItemID] FOREIGN KEY ([OrderItemID]) REFERENCES [OrderItems] ([OrderItemID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE TABLE [Refunds] (
        [RefundID] int NOT NULL IDENTITY,
        [PaymentID] int NOT NULL,
        [Amount] decimal(10,2) NOT NULL,
        [Reason] nvarchar(max) NULL,
        [ApprovedByStaffID] int NOT NULL,
        [RefundDate] datetime2 NOT NULL,
        CONSTRAINT [PK_Refunds] PRIMARY KEY ([RefundID]),
        CONSTRAINT [FK_Refunds_Payments_PaymentID] FOREIGN KEY ([PaymentID]) REFERENCES [Payments] ([PaymentID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Refunds_Staff_ApprovedByStaffID] FOREIGN KEY ([ApprovedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_OrderID] ON [AuditLogs] ([OrderID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_StaffID] ON [AuditLogs] ([StaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_DineInOrders_TableID] ON [DineInOrders] ([TableID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_DiscountMenuItems_MenuItemID] ON [DiscountMenuItems] ([MenuItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_GRNItems_GRNID] ON [GRNItems] ([GRNID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_GRNItems_ItemID] ON [GRNItems] ([ItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_GRNs_ReceivedByStaffID] ON [GRNs] ([ReceivedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_GRNs_SupplierID] ON [GRNs] ([SupplierID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InventoryItems_ItemCode] ON [InventoryItems] ([ItemCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InventoryItems_SupplierID] ON [InventoryItems] ([SupplierID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_KitchenTicketItems_KOTID_OrderItemID] ON [KitchenTicketItems] ([KOTID], [OrderItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_KitchenTicketItems_OrderItemID] ON [KitchenTicketItems] ([OrderItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_KitchenTickets_AcceptedByStaffID] ON [KitchenTickets] ([AcceptedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_KitchenTickets_OrderID] ON [KitchenTickets] ([OrderID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LoginLogs_StaffID] ON [LoginLogs] ([StaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MenuItemModifiers_ModifierID] ON [MenuItemModifiers] ([ModifierID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_MenuItems_CategoryID_Name] ON [MenuItems] ([CategoryID], [Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderDiscounts_AppliedByStaffID] ON [OrderDiscounts] ([AppliedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderDiscounts_DiscountID] ON [OrderDiscounts] ([DiscountID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderDiscounts_OrderID] ON [OrderDiscounts] ([OrderID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderItemModifiers_ModifierID] ON [OrderItemModifiers] ([ModifierID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderItemModifiers_OrderItemID] ON [OrderItemModifiers] ([OrderItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderItems_MenuItemID] ON [OrderItems] ([MenuItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderItems_OrderID] ON [OrderItems] ([OrderID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderItems_VoidedByStaffID] ON [OrderItems] ([VoidedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_CreatedByStaffID] ON [Orders] ([CreatedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_CustomerID] ON [Orders] ([CustomerID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_ReservationID] ON [Orders] ([ReservationID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_CollectedByStaffID] ON [Payments] ([CollectedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_OrderID] ON [Payments] ([OrderID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_ProcessedByStaffID] ON [Payments] ([ProcessedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Refunds_ApprovedByStaffID] ON [Refunds] ([ApprovedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Refunds_PaymentID] ON [Refunds] ([PaymentID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_CreatedByStaffID] ON [Reservations] ([CreatedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_CustomerID] ON [Reservations] ([CustomerID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_TableID] ON [Reservations] ([TableID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RestaurantTables_TableNumber] ON [RestaurantTables] ([TableNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RolePermissions_PermissionID] ON [RolePermissions] ([PermissionID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Staff_RoleID] ON [Staff] ([RoleID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Staff_Username] ON [Staff] ([Username]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockAdjustments_AdjustedByStaffID] ON [StockAdjustments] ([AdjustedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockAdjustments_ItemID] ON [StockAdjustments] ([ItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockAdjustments_StaffID] ON [StockAdjustments] ([StaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockIssueItems_ItemID] ON [StockIssueItems] ([ItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockIssueItems_StockIssueID] ON [StockIssueItems] ([StockIssueID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockIssues_IssuedByStaffID] ON [StockIssues] ([IssuedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803085424_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260803085424_InitialCreate', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803111520_SeedInitialData'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'CategoryID', N'Name') AND [object_id] = OBJECT_ID(N'[MenuCategories]'))
        SET IDENTITY_INSERT [MenuCategories] ON;
    EXEC(N'INSERT INTO [MenuCategories] ([CategoryID], [Name])
    VALUES (1, N''Starters''),
    (2, N''Mains''),
    (3, N''Beverages'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'CategoryID', N'Name') AND [object_id] = OBJECT_ID(N'[MenuCategories]'))
        SET IDENTITY_INSERT [MenuCategories] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803111520_SeedInitialData'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'TableID', N'Section', N'Status', N'TableNumber') AND [object_id] = OBJECT_ID(N'[RestaurantTables]'))
        SET IDENTITY_INSERT [RestaurantTables] ON;
    EXEC(N'INSERT INTO [RestaurantTables] ([TableID], [Section], [Status], [TableNumber])
    VALUES (1, N''Main Hall'', 0, N''T1''),
    (2, N''Main Hall'', 0, N''T2''),
    (3, N''Outdoor'', 0, N''T3'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'TableID', N'Section', N'Status', N'TableNumber') AND [object_id] = OBJECT_ID(N'[RestaurantTables]'))
        SET IDENTITY_INSERT [RestaurantTables] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803111520_SeedInitialData'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'RoleID', N'RoleName') AND [object_id] = OBJECT_ID(N'[Roles]'))
        SET IDENTITY_INSERT [Roles] ON;
    EXEC(N'INSERT INTO [Roles] ([RoleID], [RoleName])
    VALUES (1, N''Admin''),
    (2, N''Cashier''),
    (3, N''Waiter''),
    (4, N''Kitchen Staff'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'RoleID', N'RoleName') AND [object_id] = OBJECT_ID(N'[Roles]'))
        SET IDENTITY_INSERT [Roles] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803111520_SeedInitialData'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'MenuItemID', N'CategoryID', N'Description', N'IsAvailable', N'Name', N'Price', N'Station') AND [object_id] = OBJECT_ID(N'[MenuItems]'))
        SET IDENTITY_INSERT [MenuItems] ON;
    EXEC(N'INSERT INTO [MenuItems] ([MenuItemID], [CategoryID], [Description], [IsAvailable], [Name], [Price], [Station])
    VALUES (1, 2, NULL, CAST(1 AS bit), N''Chicken Fried Rice'', 850.0, 0),
    (2, 2, NULL, CAST(1 AS bit), N''Grilled Fish'', 1200.0, 0),
    (3, 3, NULL, CAST(1 AS bit), N''Iced Tea'', 350.0, 1)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'MenuItemID', N'CategoryID', N'Description', N'IsAvailable', N'Name', N'Price', N'Station') AND [object_id] = OBJECT_ID(N'[MenuItems]'))
        SET IDENTITY_INSERT [MenuItems] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803111520_SeedInitialData'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'StaffID', N'Email', N'IsActive', N'Name', N'PasswordHash', N'Phone', N'RoleID', N'Username') AND [object_id] = OBJECT_ID(N'[Staff]'))
        SET IDENTITY_INSERT [Staff] ON;
    EXEC(N'INSERT INTO [Staff] ([StaffID], [Email], [IsActive], [Name], [PasswordHash], [Phone], [RoleID], [Username])
    VALUES (1, NULL, CAST(1 AS bit), N''Admin User'', N''$2a$12$Xx8qAELf3P4Ze2ISSV7Y3usp37gSCVsXASRKTYmoXdaKHLhnhbO96'', NULL, 1, N''admin''),
    (2, NULL, CAST(1 AS bit), N''Cashier User'', N''$2a$12$eGaf3KtVv4f4v9ihDk96puHIZebxanU0xlYxMjNyVjzwT2WgqaV06'', NULL, 2, N''cashier''),
    (3, NULL, CAST(1 AS bit), N''Waiter User'', N''$2a$12$Nyj8pZkl9TEesu7hsoUWx.3h4r1nKyRcGYrh98X4SmltgWCYhH2iS'', NULL, 3, N''waiter''),
    (4, NULL, CAST(1 AS bit), N''Kitchen User'', N''$2a$12$PCTKqFHejeqmAWtz.XNxV.H.D2o./Ho4HAugvbi9xduQuMiX/dtWa'', NULL, 4, N''kitchen'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'StaffID', N'Email', N'IsActive', N'Name', N'PasswordHash', N'Phone', N'RoleID', N'Username') AND [object_id] = OBJECT_ID(N'[Staff]'))
        SET IDENTITY_INSERT [Staff] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260803111520_SeedInitialData'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260803111520_SeedInitialData', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260818040140_AddInventoryItemIsActive'
)
BEGIN
    ALTER TABLE [InventoryItems] ADD [IsActive] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260818040140_AddInventoryItemIsActive'
)
BEGIN
    EXEC(N'UPDATE [MenuItems] SET [IsAvailable] = CAST(0 AS bit)
    WHERE [MenuItemID] = 3;
    SELECT @@ROWCOUNT');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260818040140_AddInventoryItemIsActive'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260818040140_AddInventoryItemIsActive', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260818083954_AddTaxSetting'
)
BEGIN
    CREATE TABLE [TaxSettings] (
        [TaxSettingID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [Rate] decimal(5,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [EffectiveFrom] datetime2 NOT NULL,
        [DeactivatedAt] datetime2 NULL,
        [CreatedByStaffID] int NOT NULL,
        CONSTRAINT [PK_TaxSettings] PRIMARY KEY ([TaxSettingID]),
        CONSTRAINT [FK_TaxSettings_Staff_CreatedByStaffID] FOREIGN KEY ([CreatedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260818083954_AddTaxSetting'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'TaxSettingID', N'CreatedByStaffID', N'DeactivatedAt', N'EffectiveFrom', N'IsActive', N'Name', N'Rate') AND [object_id] = OBJECT_ID(N'[TaxSettings]'))
        SET IDENTITY_INSERT [TaxSettings] ON;
    EXEC(N'INSERT INTO [TaxSettings] ([TaxSettingID], [CreatedByStaffID], [DeactivatedAt], [EffectiveFrom], [IsActive], [Name], [Rate])
    VALUES (1, 1, NULL, ''2026-01-01T00:00:00.0000000Z'', CAST(1 AS bit), N''Default (No Tax)'', 0.0)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'TaxSettingID', N'CreatedByStaffID', N'DeactivatedAt', N'EffectiveFrom', N'IsActive', N'Name', N'Rate') AND [object_id] = OBJECT_ID(N'[TaxSettings]'))
        SET IDENTITY_INSERT [TaxSettings] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260818083954_AddTaxSetting'
)
BEGIN
    CREATE INDEX [IX_TaxSettings_CreatedByStaffID] ON [TaxSettings] ([CreatedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260818083954_AddTaxSetting'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260818083954_AddTaxSetting', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260819034544_AddGrnReversal'
)
BEGIN
    CREATE TABLE [GrnReversals] (
        [ReversalID] int NOT NULL IDENTITY,
        [GRNID] int NOT NULL,
        [ReversedByStaffID] int NOT NULL,
        [Reason] nvarchar(max) NOT NULL,
        [ReversedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_GrnReversals] PRIMARY KEY ([ReversalID]),
        CONSTRAINT [FK_GrnReversals_GRNs_GRNID] FOREIGN KEY ([GRNID]) REFERENCES [GRNs] ([GRNID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_GrnReversals_Staff_ReversedByStaffID] FOREIGN KEY ([ReversedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260819034544_AddGrnReversal'
)
BEGIN
    CREATE TABLE [GrnReversalItems] (
        [GrnReversalItemID] int NOT NULL IDENTITY,
        [ReversalID] int NOT NULL,
        [ItemID] int NOT NULL,
        [QuantityReversed] decimal(10,3) NOT NULL,
        CONSTRAINT [PK_GrnReversalItems] PRIMARY KEY ([GrnReversalItemID]),
        CONSTRAINT [FK_GrnReversalItems_GrnReversals_ReversalID] FOREIGN KEY ([ReversalID]) REFERENCES [GrnReversals] ([ReversalID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_GrnReversalItems_InventoryItems_ItemID] FOREIGN KEY ([ItemID]) REFERENCES [InventoryItems] ([ItemID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260819034544_AddGrnReversal'
)
BEGIN
    CREATE INDEX [IX_GrnReversalItems_ItemID] ON [GrnReversalItems] ([ItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260819034544_AddGrnReversal'
)
BEGIN
    CREATE INDEX [IX_GrnReversalItems_ReversalID] ON [GrnReversalItems] ([ReversalID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260819034544_AddGrnReversal'
)
BEGIN
    CREATE INDEX [IX_GrnReversals_GRNID] ON [GrnReversals] ([GRNID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260819034544_AddGrnReversal'
)
BEGIN
    CREATE INDEX [IX_GrnReversals_ReversedByStaffID] ON [GrnReversals] ([ReversedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260819034544_AddGrnReversal'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260819034544_AddGrnReversal', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824060316_AddDailyOrderNumber'
)
BEGIN
    ALTER TABLE [Orders] ADD [DailyOrderNumber] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824060316_AddDailyOrderNumber'
)
BEGIN
    ALTER TABLE [Orders] ADD [OrderBusinessDate] date NOT NULL DEFAULT '0001-01-01';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824060316_AddDailyOrderNumber'
)
BEGIN
    CREATE TABLE [DailyOrderCounters] (
        [BusinessDate] date NOT NULL,
        [LastNumber] int NOT NULL,
        CONSTRAINT [PK_DailyOrderCounters] PRIMARY KEY ([BusinessDate])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824060316_AddDailyOrderNumber'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260824060316_AddDailyOrderNumber', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260825051814_AddDailyKOTNumber'
)
BEGIN
    ALTER TABLE [KitchenTickets] ADD [DailyKOTNumber] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260825051814_AddDailyKOTNumber'
)
BEGIN
    ALTER TABLE [KitchenTickets] ADD [KOTBusinessDate] date NOT NULL DEFAULT '0001-01-01';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260825051814_AddDailyKOTNumber'
)
BEGIN
    CREATE TABLE [DailyKOTCounters] (
        [BusinessDate] date NOT NULL,
        [Station] nvarchar(450) NOT NULL,
        [LastNumber] int NOT NULL,
        CONSTRAINT [PK_DailyKOTCounters] PRIMARY KEY ([BusinessDate], [Station])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260825051814_AddDailyKOTNumber'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260825051814_AddDailyKOTNumber', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924082444_AddInvoiceNumberAndReservationFee'
)
BEGIN
    ALTER TABLE [Reservations] ADD [ReservationFee] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924082444_AddInvoiceNumberAndReservationFee'
)
BEGIN
    ALTER TABLE [Payments] ADD [InvoiceNumber] nvarchar(450) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924082444_AddInvoiceNumberAndReservationFee'
)
BEGIN
    ALTER TABLE [Payments] ADD [ReservationFee] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924082444_AddInvoiceNumberAndReservationFee'
)
BEGIN
    CREATE TABLE [InvoiceCounters] (
        [Year] int NOT NULL IDENTITY,
        [LastNumber] int NOT NULL,
        CONSTRAINT [PK_InvoiceCounters] PRIMARY KEY ([Year])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924082444_AddInvoiceNumberAndReservationFee'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payments_InvoiceNumber] ON [Payments] ([InvoiceNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924082444_AddInvoiceNumberAndReservationFee'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260924082444_AddInvoiceNumberAndReservationFee', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924092706_AddDiscountValidityDates'
)
BEGIN
    EXEC sp_rename N'[Discounts].[StartDate]', N'ValidTo', 'COLUMN';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924092706_AddDiscountValidityDates'
)
BEGIN
    EXEC sp_rename N'[Discounts].[EndDate]', N'ValidFrom', 'COLUMN';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924092706_AddDiscountValidityDates'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260924092706_AddDiscountValidityDates', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924094044_AddItemLevelDiscount'
)
BEGIN
    CREATE TABLE [OrderItemDiscounts] (
        [OrderItemDiscountID] int NOT NULL IDENTITY,
        [OrderItemID] int NOT NULL,
        [DiscountID] int NOT NULL,
        [AppliedByStaffID] int NOT NULL,
        [AmountApplied] decimal(10,2) NOT NULL,
        [AppliedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_OrderItemDiscounts] PRIMARY KEY ([OrderItemDiscountID]),
        CONSTRAINT [FK_OrderItemDiscounts_Discounts_DiscountID] FOREIGN KEY ([DiscountID]) REFERENCES [Discounts] ([DiscountID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_OrderItemDiscounts_OrderItems_OrderItemID] FOREIGN KEY ([OrderItemID]) REFERENCES [OrderItems] ([OrderItemID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_OrderItemDiscounts_Staff_AppliedByStaffID] FOREIGN KEY ([AppliedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924094044_AddItemLevelDiscount'
)
BEGIN
    CREATE INDEX [IX_OrderItemDiscounts_AppliedByStaffID] ON [OrderItemDiscounts] ([AppliedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924094044_AddItemLevelDiscount'
)
BEGIN
    CREATE INDEX [IX_OrderItemDiscounts_DiscountID] ON [OrderItemDiscounts] ([DiscountID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924094044_AddItemLevelDiscount'
)
BEGIN
    CREATE INDEX [IX_OrderItemDiscounts_OrderItemID] ON [OrderItemDiscounts] ([OrderItemID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924094044_AddItemLevelDiscount'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260924094044_AddItemLevelDiscount', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    ALTER TABLE [Payments] ADD [ShiftID] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    CREATE TABLE [CashierShifts] (
        [ShiftID] int NOT NULL IDENTITY,
        [StaffID] int NOT NULL,
        [OpenedAt] datetime2 NOT NULL,
        [ClosedAt] datetime2 NULL,
        [OpeningCash] decimal(10,2) NOT NULL,
        [ClosingCash] decimal(10,2) NULL,
        [ExpectedCash] decimal(10,2) NULL,
        [CashDifference] decimal(10,2) NULL,
        [Status] int NOT NULL,
        [Notes] nvarchar(max) NULL,
        CONSTRAINT [PK_CashierShifts] PRIMARY KEY ([ShiftID]),
        CONSTRAINT [FK_CashierShifts_Staff_StaffID] FOREIGN KEY ([StaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    CREATE TABLE [CashMovements] (
        [CashMovementID] int NOT NULL IDENTITY,
        [ShiftID] int NOT NULL,
        [RecordedByStaffID] int NOT NULL,
        [Direction] int NOT NULL,
        [Amount] decimal(10,2) NOT NULL,
        [Reason] nvarchar(max) NOT NULL,
        [RecordedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_CashMovements] PRIMARY KEY ([CashMovementID]),
        CONSTRAINT [FK_CashMovements_CashierShifts_ShiftID] FOREIGN KEY ([ShiftID]) REFERENCES [CashierShifts] ([ShiftID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CashMovements_Staff_RecordedByStaffID] FOREIGN KEY ([RecordedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    CREATE INDEX [IX_Payments_ShiftID] ON [Payments] ([ShiftID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    CREATE INDEX [IX_CashierShifts_StaffID] ON [CashierShifts] ([StaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    CREATE INDEX [IX_CashMovements_RecordedByStaffID] ON [CashMovements] ([RecordedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    CREATE INDEX [IX_CashMovements_ShiftID] ON [CashMovements] ([ShiftID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_CashierShifts_ShiftID] FOREIGN KEY ([ShiftID]) REFERENCES [CashierShifts] ([ShiftID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924105314_AddCashierShifts'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260924105314_AddCashierShifts', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924111316_AddExpenseManagement'
)
BEGIN
    CREATE TABLE [ExpenseCategories] (
        [ExpenseCategoryID] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [Description] nvarchar(max) NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_ExpenseCategories] PRIMARY KEY ([ExpenseCategoryID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924111316_AddExpenseManagement'
)
BEGIN
    CREATE TABLE [Expenses] (
        [ExpenseID] int NOT NULL IDENTITY,
        [ExpenseCategoryID] int NOT NULL,
        [CreatedByStaffID] int NOT NULL,
        [Amount] decimal(10,2) NOT NULL,
        [ExpenseDate] date NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [PaymentMethod] nvarchar(max) NOT NULL,
        [Reference] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_Expenses] PRIMARY KEY ([ExpenseID]),
        CONSTRAINT [FK_Expenses_ExpenseCategories_ExpenseCategoryID] FOREIGN KEY ([ExpenseCategoryID]) REFERENCES [ExpenseCategories] ([ExpenseCategoryID]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Expenses_Staff_CreatedByStaffID] FOREIGN KEY ([CreatedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924111316_AddExpenseManagement'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ExpenseCategoryID', N'Description', N'IsActive', N'Name') AND [object_id] = OBJECT_ID(N'[ExpenseCategories]'))
        SET IDENTITY_INSERT [ExpenseCategories] ON;
    EXEC(N'INSERT INTO [ExpenseCategories] ([ExpenseCategoryID], [Description], [IsActive], [Name])
    VALUES (1, N''Electricity, water, internet bills'', CAST(1 AS bit), N''Utilities''),
    (2, N''Kitchen and cleaning supplies'', CAST(1 AS bit), N''Supplies''),
    (3, N''Equipment and building repairs'', CAST(1 AS bit), N''Maintenance''),
    (4, N''Wages, overtime, staff meals'', CAST(1 AS bit), N''Staff''),
    (5, N''Advertising and promotions'', CAST(1 AS bit), N''Marketing''),
    (6, N''Miscellaneous expenses'', CAST(1 AS bit), N''Other'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ExpenseCategoryID', N'Description', N'IsActive', N'Name') AND [object_id] = OBJECT_ID(N'[ExpenseCategories]'))
        SET IDENTITY_INSERT [ExpenseCategories] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924111316_AddExpenseManagement'
)
BEGIN
    CREATE INDEX [IX_Expenses_CreatedByStaffID] ON [Expenses] ([CreatedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924111316_AddExpenseManagement'
)
BEGIN
    CREATE INDEX [IX_Expenses_ExpenseCategoryID] ON [Expenses] ([ExpenseCategoryID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260924111316_AddExpenseManagement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260924111316_AddExpenseManagement', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928060204_MoveInvoiceNumberToOrder'
)
BEGIN
    DROP INDEX [IX_Payments_InvoiceNumber] ON [Payments];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928060204_MoveInvoiceNumberToOrder'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'InvoiceNumber');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Payments] DROP COLUMN [InvoiceNumber];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928060204_MoveInvoiceNumberToOrder'
)
BEGIN
    ALTER TABLE [Orders] ADD [InvoiceNumber] nvarchar(450) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928060204_MoveInvoiceNumberToOrder'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Orders_InvoiceNumber] ON [Orders] ([InvoiceNumber]) WHERE [InvoiceNumber] != ''''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928060204_MoveInvoiceNumberToOrder'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260928060204_MoveInvoiceNumberToOrder', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928061803_AddExpenseSoftDelete'
)
BEGIN
    ALTER TABLE [Expenses] ADD [IsVoided] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928061803_AddExpenseSoftDelete'
)
BEGIN
    ALTER TABLE [Expenses] ADD [VoidReason] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928061803_AddExpenseSoftDelete'
)
BEGIN
    ALTER TABLE [Expenses] ADD [VoidedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928061803_AddExpenseSoftDelete'
)
BEGIN
    ALTER TABLE [Expenses] ADD [VoidedByStaffID] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928061803_AddExpenseSoftDelete'
)
BEGIN
    CREATE INDEX [IX_Expenses_VoidedByStaffID] ON [Expenses] ([VoidedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928061803_AddExpenseSoftDelete'
)
BEGIN
    ALTER TABLE [Expenses] ADD CONSTRAINT [FK_Expenses_Staff_VoidedByStaffID] FOREIGN KEY ([VoidedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260928061803_AddExpenseSoftDelete'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260928061803_AddExpenseSoftDelete', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Refunds] ADD [ShiftID] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Orders] ADD [ItemDiscountTotal] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Orders] ADD [OrderDiscountTotal] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Orders] ADD [PaidAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Orders] ADD [ReservationFee] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Orders] ADD [Subtotal] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Orders] ADD [TaxAmount] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Orders] ADD [TaxRate] decimal(5,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN

                    UPDATE o
                    SET o.PaidAt = sub.LastPaymentDate
                    FROM Orders o
                    CROSS APPLY (
                        SELECT
                            MAX(p.PaymentDate) AS LastPaymentDate,
                            COALESCE(SUM(p.Amount), 0) AS TotalPaid
                        FROM Payments p
                        WHERE p.OrderID = o.OrderID
                          AND p.PaymentStatus IN (0, 1)
                    ) AS sub
                    WHERE o.TotalAmount > 0
                      AND sub.LastPaymentDate IS NOT NULL
                      AND sub.TotalPaid >= o.TotalAmount
                
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    CREATE INDEX [IX_Refunds_ShiftID] ON [Refunds] ([ShiftID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    ALTER TABLE [Refunds] ADD CONSTRAINT [FK_Refunds_CashierShifts_ShiftID] FOREIGN KEY ([ShiftID]) REFERENCES [CashierShifts] ([ShiftID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260929060218_AddOrderPaidAtSnapshotAndRefundShift', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929104741_FixInvoiceCounterIdentity'
)
BEGIN

                    CREATE TABLE [dbo].[InvoiceCounters_New] (
                        [Year] int NOT NULL,
                        [LastNumber] int NOT NULL,
                        CONSTRAINT [PK_InvoiceCounters_New] PRIMARY KEY ([Year])
                    )
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929104741_FixInvoiceCounterIdentity'
)
BEGIN

                    INSERT INTO [dbo].[InvoiceCounters_New] ([Year], [LastNumber])
                    SELECT [Year], [LastNumber] FROM [dbo].[InvoiceCounters]
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929104741_FixInvoiceCounterIdentity'
)
BEGIN
    DROP TABLE [dbo].[InvoiceCounters]
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929104741_FixInvoiceCounterIdentity'
)
BEGIN
    EXEC sp_rename N'[dbo].[InvoiceCounters_New]', N'InvoiceCounters'
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929104741_FixInvoiceCounterIdentity'
)
BEGIN
    EXEC sp_rename N'[dbo].[PK_InvoiceCounters_New]', N'PK_InvoiceCounters', N'OBJECT'
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929104741_FixInvoiceCounterIdentity'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260929104741_FixInvoiceCounterIdentity', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260930050050_AddStorekeeperRole'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'RoleID', N'RoleName') AND [object_id] = OBJECT_ID(N'[Roles]'))
        SET IDENTITY_INSERT [Roles] ON;
    EXEC(N'INSERT INTO [Roles] ([RoleID], [RoleName])
    VALUES (5, N''Storekeeper'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'RoleID', N'RoleName') AND [object_id] = OBJECT_ID(N'[Roles]'))
        SET IDENTITY_INSERT [Roles] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260930050050_AddStorekeeperRole'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260930050050_AddStorekeeperRole', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001060743_AddOrderCancellation'
)
BEGIN
    ALTER TABLE [Orders] ADD [CancelReason] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001060743_AddOrderCancellation'
)
BEGIN
    ALTER TABLE [Orders] ADD [CancelledAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001060743_AddOrderCancellation'
)
BEGIN
    ALTER TABLE [Orders] ADD [CancelledByStaffID] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001060743_AddOrderCancellation'
)
BEGIN
    CREATE INDEX [IX_Orders_CancelledByStaffID] ON [Orders] ([CancelledByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001060743_AddOrderCancellation'
)
BEGIN
    ALTER TABLE [Orders] ADD CONSTRAINT [FK_Orders_Staff_CancelledByStaffID] FOREIGN KEY ([CancelledByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001060743_AddOrderCancellation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261001060743_AddOrderCancellation', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    DROP INDEX [IX_CashierShifts_StaffID] ON [CashierShifts];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customers]') AND [c].[name] = N'Phone');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Customers] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [Customers] ALTER COLUMN [Phone] nvarchar(30) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    ALTER TABLE [CashierShifts] ADD [ClosedByStaffID] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_TaxSettings_IsActive] ON [TaxSettings] ([IsActive]) WHERE [IsActive] = 1');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Customers_Phone] ON [Customers] ([Phone]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    CREATE INDEX [IX_CashierShifts_ClosedByStaffID] ON [CashierShifts] ([ClosedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_CashierShifts_StaffID] ON [CashierShifts] ([StaffID]) WHERE [Status] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    ALTER TABLE [CashierShifts] ADD CONSTRAINT [FK_CashierShifts_Staff_ClosedByStaffID] FOREIGN KEY ([ClosedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261001061418_AddShiftAndUniquenessConstraints'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261001061418_AddShiftAndUniquenessConstraints', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [DineInOrders] DROP CONSTRAINT [FK_DineInOrders_RestaurantTables_TableID];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [MenuItems] DROP CONSTRAINT [FK_MenuItems_MenuCategories_CategoryID];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [OrderItems] DROP CONSTRAINT [FK_OrderItems_MenuItems_MenuItemID];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [Reservations] DROP CONSTRAINT [FK_Reservations_Customers_CustomerID];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [Reservations] DROP CONSTRAINT [FK_Reservations_RestaurantTables_TableID];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [DineInOrders] ADD CONSTRAINT [FK_DineInOrders_RestaurantTables_TableID] FOREIGN KEY ([TableID]) REFERENCES [RestaurantTables] ([TableID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [MenuItems] ADD CONSTRAINT [FK_MenuItems_MenuCategories_CategoryID] FOREIGN KEY ([CategoryID]) REFERENCES [MenuCategories] ([CategoryID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [OrderItems] ADD CONSTRAINT [FK_OrderItems_MenuItems_MenuItemID] FOREIGN KEY ([MenuItemID]) REFERENCES [MenuItems] ([MenuItemID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [Reservations] ADD CONSTRAINT [FK_Reservations_Customers_CustomerID] FOREIGN KEY ([CustomerID]) REFERENCES [Customers] ([CustomerID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    ALTER TABLE [Reservations] ADD CONSTRAINT [FK_Reservations_RestaurantTables_TableID] FOREIGN KEY ([TableID]) REFERENCES [RestaurantTables] ([TableID]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028035232_RestrictHistoryDeletes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261028035232_RestrictHistoryDeletes', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111063424_AddShiftDifferenceReason'
)
BEGIN
    ALTER TABLE [CashierShifts] ADD [DifferenceReason] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111063424_AddShiftDifferenceReason'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111063424_AddShiftDifferenceReason', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113042601_AddRestaurantSettings'
)
BEGIN
    CREATE TABLE [RestaurantSettings] (
        [Id] int NOT NULL,
        [KitchenMode] int NOT NULL,
        [AutoPrintKot] bit NOT NULL,
        [AutoPrintReceipt] bit NOT NULL,
        [RestaurantName] nvarchar(100) NOT NULL,
        [ReceiptFormat] nvarchar(20) NOT NULL,
        [KotFormat] nvarchar(20) NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedByStaffID] int NULL,
        CONSTRAINT [PK_RestaurantSettings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RestaurantSettings_Staff_UpdatedByStaffID] FOREIGN KEY ([UpdatedByStaffID]) REFERENCES [Staff] ([StaffID]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113042601_AddRestaurantSettings'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'AutoPrintKot', N'AutoPrintReceipt', N'KitchenMode', N'KotFormat', N'ReceiptFormat', N'RestaurantName', N'UpdatedAt', N'UpdatedByStaffID') AND [object_id] = OBJECT_ID(N'[RestaurantSettings]'))
        SET IDENTITY_INSERT [RestaurantSettings] ON;
    EXEC(N'INSERT INTO [RestaurantSettings] ([Id], [AutoPrintKot], [AutoPrintReceipt], [KitchenMode], [KotFormat], [ReceiptFormat], [RestaurantName], [UpdatedAt], [UpdatedByStaffID])
    VALUES (1, CAST(0 AS bit), CAST(0 AS bit), 0, N''Thermal80mm'', N''Thermal80mm'', N''My Restaurant'', NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'AutoPrintKot', N'AutoPrintReceipt', N'KitchenMode', N'KotFormat', N'ReceiptFormat', N'RestaurantName', N'UpdatedAt', N'UpdatedByStaffID') AND [object_id] = OBJECT_ID(N'[RestaurantSettings]'))
        SET IDENTITY_INSERT [RestaurantSettings] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113042601_AddRestaurantSettings'
)
BEGIN
    CREATE INDEX [IX_RestaurantSettings_UpdatedByStaffID] ON [RestaurantSettings] ([UpdatedByStaffID]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113042601_AddRestaurantSettings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261113042601_AddRestaurantSettings', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116092007_AddStaffManagement'
)
BEGIN
    ALTER TABLE [Staff] ADD [CreatedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116092007_AddStaffManagement'
)
BEGIN
    ALTER TABLE [Staff] ADD [MustChangePassword] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116092007_AddStaffManagement'
)
BEGIN
    ALTER TABLE [Staff] ADD [PasswordChangedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116092007_AddStaffManagement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261116092007_AddStaffManagement', N'10.0.9');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117044034_AddOrderTaxName'
)
BEGIN
    ALTER TABLE [Orders] ADD [TaxName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117044034_AddOrderTaxName'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261117044034_AddOrderTaxName', N'10.0.9');
END;

COMMIT;
GO

