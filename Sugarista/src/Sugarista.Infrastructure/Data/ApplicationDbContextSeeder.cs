using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.Settings;

namespace Sugarista.Infrastructure.Data;

public class ApplicationDbContextSeeder
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAdminPasswordService _adminPasswordService;
    private readonly IOptions<AdminBootstrapOptions> _adminOptions;
    private readonly AppSetupStore _appSetupStore;
    private readonly DbConnectionManager _connectionManager;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<ApplicationDbContextSeeder> _logger;

    public ApplicationDbContextSeeder(
        ApplicationDbContext dbContext,
        IAdminPasswordService adminPasswordService,
        IOptions<AdminBootstrapOptions> adminOptions,
        AppSetupStore appSetupStore,
        DbConnectionManager connectionManager,
        IHostEnvironment environment,
        ILogger<ApplicationDbContextSeeder> logger)
    {
        _dbContext = dbContext;
        _adminPasswordService = adminPasswordService;
        _adminOptions = adminOptions;
        _appSetupStore = appSetupStore;
        _connectionManager = connectionManager;
        _environment = environment;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await _dbContext.Database.MigrateAsync(cancellationToken);
        await EnsureSchemaCompatibilityAsync(cancellationToken);

        // Demo catalog, sample tables and example settings only exist in local
        // development. A production database must never start with invented
        // menu items, prices, stock or contact information.
        var seedDemoContent = _environment.IsDevelopment();

        await SeedSiteSettingsAsync(cancellationToken);
        if (seedDemoContent)
        {
            await SeedMenuAsync(cancellationToken);
            await SeedSalonAsync(cancellationToken);
        }

        await SeedAdminAsync(cancellationToken);
        await EnsureBootstrapSuperAdminAsync(cancellationToken);
        if (seedDemoContent)
        {
            await SeedIngredientsAsync(cancellationToken);
        }

        await SeedInventoryStocksAsync(cancellationToken);
        await SeedAccountingAccountsAsync(cancellationToken);
        await SeedCafeOpenHoursAsync(cancellationToken);
        await SeedSystemRolesAsync(cancellationToken);
        await SeedBlogStarterContentAsync(cancellationToken);

        // Migrations + seed are done: background services may now query safely.
        _connectionManager.MarkSeeded();
    }

    /// <summary>
    /// Clean, production-safe bootstrap for a newly provisioned SaaS tenant database.
    /// Runs EF Core migrations, creates neutral site settings with the café's name,
    /// seeds the tenant's first SuperAdmin account, chart of accounts, open hours,
    /// and system roles — with ZERO Sugarista demo/production data.
    /// </summary>
    public async Task SeedForNewTenantAsync(
        string adminUsername,
        string adminDisplayName,
        string adminPassword,
        string cafeDisplayName,
        CancellationToken cancellationToken = default)
    {
        await _dbContext.Database.MigrateAsync(cancellationToken);
        await EnsureSchemaCompatibilityAsync(cancellationToken);

        if (!await _dbContext.SiteSettings.AnyAsync(cancellationToken))
        {
            _dbContext.SiteSettings.Add(new SiteSettings
            {
                CafeName = cafeDisplayName,
                BrowserTitle = cafeDisplayName,
                BrandTitle = cafeDisplayName,
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        if (!await _dbContext.AdminUsers.AnyAsync(cancellationToken))
        {
            var adminUser = new AdminUser(
                adminUsername.Trim(),
                adminDisplayName.Trim(),
                passwordHash: "placeholder",
                role: RoleNames.SuperAdmin);

            adminUser.SetSuperAdmin(true);
            adminUser.SetPasswordHash(_adminPasswordService.HashPassword(adminUser, adminPassword));

            _dbContext.AdminUsers.Add(adminUser);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        await SeedAccountingAccountsAsync(cancellationToken);
        await SeedCafeOpenHoursAsync(cancellationToken);
        await SeedSystemRolesAsync(cancellationToken);
    }

    private async Task EnsureSchemaCompatibilityAsync(CancellationToken cancellationToken)
    {
        await _dbContext.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE "Ingredients" ADD COLUMN IF NOT EXISTS "UnitCost" numeric(18,2) NOT NULL DEFAULT 0;
            ALTER TABLE "Ingredients" ADD COLUMN IF NOT EXISTS "Kind" character varying(20) NOT NULL DEFAULT 'ingredient';
            ALTER TABLE "InventoryPurchases" ADD COLUMN IF NOT EXISTS "SupplierId" uuid;
            CREATE TABLE IF NOT EXISTS "Suppliers" (
                "Id" uuid NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                "ContactName" character varying(120),
                "DisplayOrder" integer NOT NULL,
                "IsActive" boolean NOT NULL,
                "Notes" character varying(500),
                "PersianName" character varying(200) NOT NULL,
                "PhoneNumber" character varying(40),
                CONSTRAINT "PK_Suppliers" PRIMARY KEY ("Id")
            );
            CREATE TABLE IF NOT EXISTS "IngredientSuppliers" (
                "Id" uuid NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                "IngredientId" uuid NOT NULL,
                "IsPreferred" boolean NOT NULL DEFAULT FALSE,
                "SupplierId" uuid NOT NULL,
                CONSTRAINT "PK_IngredientSuppliers" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_IngredientSuppliers_Ingredients_IngredientId" FOREIGN KEY ("IngredientId") REFERENCES "Ingredients" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_IngredientSuppliers_Suppliers_SupplierId" FOREIGN KEY ("SupplierId") REFERENCES "Suppliers" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_Suppliers_DisplayOrder" ON "Suppliers" ("DisplayOrder");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Suppliers_PersianName" ON "Suppliers" ("PersianName");
            CREATE INDEX IF NOT EXISTS "IX_IngredientSuppliers_SupplierId" ON "IngredientSuppliers" ("SupplierId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_IngredientSuppliers_IngredientId_SupplierId" ON "IngredientSuppliers" ("IngredientId", "SupplierId");
            ALTER TABLE "MenuItems" ADD COLUMN IF NOT EXISTS "RecipeDescription" character varying(4000);
            ALTER TABLE "MenuItems" ADD COLUMN IF NOT EXISTS "MarkupPercent" numeric(5,2);
            ALTER TABLE "MenuItems" ADD COLUMN IF NOT EXISTS "SmallName" character varying(60);
            ALTER TABLE "MenuItems" ADD COLUMN IF NOT EXISTS "MediumName" character varying(60);
            ALTER TABLE "MenuItems" ADD COLUMN IF NOT EXISTS "LargeName" character varying(60);
            CREATE TABLE IF NOT EXISTS "DeliveryMethods" (
                "Id" uuid NOT NULL,
                "PersianName" character varying(150) NOT NULL,
                "EnglishName" character varying(150) NOT NULL,
                "Description" character varying(1000),
                "DeliveryFee" numeric(18,2) NOT NULL,
                "DisplayOrder" integer NOT NULL,
                "IsActive" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_DeliveryMethods" PRIMARY KEY ("Id")
            );
            CREATE TABLE IF NOT EXISTS "DeliveryMethodPackagings" (
                "Id" uuid NOT NULL,
                "DeliveryMethodId" uuid NOT NULL,
                "IngredientId" uuid NOT NULL,
                "QuantityPerOrder" numeric(12,3) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_DeliveryMethodPackagings" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_DeliveryMethodPackagings_DeliveryMethods_DeliveryMethodId" FOREIGN KEY ("DeliveryMethodId") REFERENCES "DeliveryMethods" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_DeliveryMethodPackagings_Ingredients_IngredientId" FOREIGN KEY ("IngredientId") REFERENCES "Ingredients" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX IF NOT EXISTS "IX_DeliveryMethodPackagings_IngredientId" ON "DeliveryMethodPackagings" ("IngredientId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeliveryMethodPackagings_DeliveryMethodId_IngredientId" ON "DeliveryMethodPackagings" ("DeliveryMethodId", "IngredientId");
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "DeliveryMethodId" uuid;
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "DeliveryFee" numeric(18,2) NOT NULL DEFAULT 0;
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "PackagingDeducted" boolean NOT NULL DEFAULT FALSE;
            ALTER TABLE "OrderLines" ADD COLUMN IF NOT EXISTS "TaxPercent" numeric(5,2) NOT NULL DEFAULT 0;
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "TaxTotal" numeric(18,2) NOT NULL DEFAULT 0;
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "CustomerId" uuid;
            CREATE TABLE IF NOT EXISTS "Customers" (
                "Id" uuid NOT NULL,
                "PersianName" character varying(200) NOT NULL,
                "PhoneNumber" character varying(30) NOT NULL,
                "Email" text,
                "Notes" text,
                "FirstChannel" text NOT NULL,
                "LastChannel" text NOT NULL,
                "IsActive" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_Customers" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Customers_PhoneNumber" ON "Customers" ("PhoneNumber");
            CREATE TABLE IF NOT EXISTS "ExportJobs" (
                "Id" uuid NOT NULL,
                "Kind" character varying(60) NOT NULL,
                "FromDate" date,
                "ToDate" date,
                "RequestedBy" character varying(120) NOT NULL,
                "Status" integer NOT NULL,
                "FileName" character varying(260),
                "StoragePath" character varying(600),
                "ErrorMessage" character varying(1020),
                "RowsCount" bigint NOT NULL DEFAULT 0,
                "FileSizeBytes" bigint NOT NULL DEFAULT 0,
                "StartedAt" timestamp with time zone,
                "CompletedAt" timestamp with time zone,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_ExportJobs" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_ExportJobs_Status" ON "ExportJobs" ("Status");
            CREATE TABLE IF NOT EXISTS "Employees" (
                "Id" uuid NOT NULL,
                "PersianName" character varying(120) NOT NULL,
                "EnglishName" character varying(120),
                "PhoneNumber" character varying(30),
                "NationalId" character varying(30),
                "Position" character varying(120) NOT NULL,
                "HireDate" date NOT NULL,
                "TerminationDate" date,
                "IsActive" boolean NOT NULL DEFAULT true,
                "Notes" character varying(800),
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_Employees" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_Employees_IsActive" ON "Employees" ("IsActive");

            CREATE TABLE IF NOT EXISTS "EmployeePayPlans" (
                "Id" uuid NOT NULL,
                "EmployeeId" uuid NOT NULL,
                "Kind" integer NOT NULL,
                "SalaryAmount" numeric(18,2) NOT NULL,
                "HourlyRate" numeric(18,2) NOT NULL,
                "ShiftRate" numeric(18,2) NOT NULL,
                "CommissionPercent" numeric(9,4) NOT NULL,
                "OvertimeMultiplier" numeric(9,4) NOT NULL,
                "Notes" character varying(800),
                "IsActive" boolean NOT NULL DEFAULT true,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_EmployeePayPlans" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_EmployeePayPlans_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_EmployeePayPlans_EmployeeId" ON "EmployeePayPlans" ("EmployeeId");
            CREATE INDEX IF NOT EXISTS "IX_EmployeePayPlans_EmployeeId_IsActive" ON "EmployeePayPlans" ("EmployeeId", "IsActive");

            CREATE TABLE IF NOT EXISTS "EmployeeWorkLogs" (
                "Id" uuid NOT NULL,
                "EmployeeId" uuid NOT NULL,
                "WorkDate" date NOT NULL,
                "WorkedHours" numeric(6,2) NOT NULL,
                "OvertimeHours" numeric(6,2) NOT NULL,
                "ShiftCount" integer NOT NULL,
                "Note" character varying(500),
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_EmployeeWorkLogs" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_EmployeeWorkLogs_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_EmployeeWorkLogs_WorkDate" ON "EmployeeWorkLogs" ("WorkDate");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_EmployeeWorkLogs_EmployeeId_WorkDate" ON "EmployeeWorkLogs" ("EmployeeId", "WorkDate");

            CREATE TABLE IF NOT EXISTS "PayrollPeriods" (
                "Id" uuid NOT NULL,
                "ShamsiYear" integer NOT NULL,
                "ShamsiMonth" integer NOT NULL,
                "StartDate" date NOT NULL,
                "EndDate" date NOT NULL,
                "Status" integer NOT NULL DEFAULT 0,
                "Note" character varying(500),
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_PayrollPeriods" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_PayrollPeriods_ShamsiYear_ShamsiMonth" ON "PayrollPeriods" ("ShamsiYear", "ShamsiMonth");

            CREATE TABLE IF NOT EXISTS "PayrollEntries" (
                "Id" uuid NOT NULL,
                "PeriodId" uuid NOT NULL,
                "EmployeeId" uuid NOT NULL,
                "EmployeeName" character varying(160) NOT NULL,
                "EmployeePosition" character varying(160) NOT NULL,
                "PayPlanKind" integer NOT NULL,
                "WorkedHours" numeric(6,2) NOT NULL,
                "OvertimeHours" numeric(6,2) NOT NULL,
                "ShiftCount" integer NOT NULL,
                "BasePay" numeric(18,2) NOT NULL,
                "OvertimePay" numeric(18,2) NOT NULL,
                "CommissionSalesAmount" numeric(18,2) NOT NULL,
                "CommissionPercent" numeric(9,4) NOT NULL,
                "CommissionPay" numeric(18,2) NOT NULL,
                "Bonus" numeric(18,2) NOT NULL,
                "Deductions" numeric(18,2) NOT NULL,
                "Advance" numeric(18,2) NOT NULL,
                "Status" integer NOT NULL DEFAULT 0,
                "PaidAt" timestamp with time zone,
                "JournalEntryId" uuid,
                "Note" character varying(800),
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_PayrollEntries" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_PayrollEntries_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_PayrollEntries_PayrollPeriods_PeriodId" FOREIGN KEY ("PeriodId") REFERENCES "PayrollPeriods" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_PayrollEntries_EmployeeId" ON "PayrollEntries" ("EmployeeId");
            CREATE INDEX IF NOT EXISTS "IX_PayrollEntries_Status" ON "PayrollEntries" ("Status");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_PayrollEntries_PeriodId_EmployeeId" ON "PayrollEntries" ("PeriodId", "EmployeeId");

            CREATE TABLE IF NOT EXISTS "HrGlossaryTerms" (
                "Id" uuid NOT NULL,
                "Key" character varying(80) NOT NULL,
                "Definition" character varying(1200) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_HrGlossaryTerms" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrGlossaryTerms_Key" ON "HrGlossaryTerms" ("Key");
            ALTER TABLE "PayrollEntries" ADD COLUMN IF NOT EXISTS "ScheduledHours" numeric(6,2) NOT NULL DEFAULT 0;
            ALTER TABLE "PayrollEntries" ADD COLUMN IF NOT EXISTS "UnderworkHours" numeric(6,2) NOT NULL DEFAULT 0;
            ALTER TABLE "PayrollEntries" ADD COLUMN IF NOT EXISTS "UnderworkDeduction" numeric(18,2) NOT NULL DEFAULT 0;

            CREATE TABLE IF NOT EXISTS "CafeOpenHours" (
                "Id" uuid NOT NULL,
                "Weekday" integer NOT NULL,
                "IsOpen" boolean NOT NULL DEFAULT true,
                "OpenTime" time NOT NULL,
                "CloseTime" time NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_CafeOpenHours" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CafeOpenHours_Weekday" ON "CafeOpenHours" ("Weekday");

            CREATE TABLE IF NOT EXISTS "EmployeeShiftPlans" (
                "Id" uuid NOT NULL,
                "EmployeeId" uuid NOT NULL,
                "Weekday" integer NOT NULL,
                "StartTime" time NOT NULL,
                "EndTime" time NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_EmployeeShiftPlans" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_EmployeeShiftPlans_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_EmployeeShiftPlans_EmployeeId" ON "EmployeeShiftPlans" ("EmployeeId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_EmployeeShiftPlans_EmployeeId_Weekday" ON "EmployeeShiftPlans" ("EmployeeId", "Weekday");

            CREATE TABLE IF NOT EXISTS "PunchAttendances" (
                "Id" uuid NOT NULL,
                "EmployeeId" uuid NOT NULL,
                "WorkDate" date NOT NULL,
                "PunchInAt" timestamp with time zone,
                "PunchOutAt" timestamp with time zone,
                "Source" text NOT NULL DEFAULT 'dashboard',
                "Note" text,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_PunchAttendances" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_PunchAttendances_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_PunchAttendances_EmployeeId_WorkDate" ON "PunchAttendances" ("EmployeeId", "WorkDate");
            CREATE INDEX IF NOT EXISTS "IX_PunchAttendances_PunchInAt" ON "PunchAttendances" ("PunchInAt");

            CREATE TABLE IF NOT EXISTS "AdminRoles" (
                "Id" uuid NOT NULL,
                "Name" character varying(60) NOT NULL,
                "DisplayName" character varying(100) NOT NULL,
                "IsSystem" boolean NOT NULL DEFAULT false,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_AdminRoles" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_AdminRoles_Name" ON "AdminRoles" ("Name");

            CREATE TABLE IF NOT EXISTS "AdminRolePermissions" (
                "Id" uuid NOT NULL,
                "AdminRoleId" uuid NOT NULL,
                "PermissionKey" text NOT NULL,
                CONSTRAINT "PK_AdminRolePermissions" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_AdminRolePermissions_AdminRoles_AdminRoleId" FOREIGN KEY ("AdminRoleId") REFERENCES "AdminRoles" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_AdminRolePermissions_AdminRoleId" ON "AdminRolePermissions" ("AdminRoleId");

            CREATE TABLE IF NOT EXISTS "CafeAssets" (
                "Id" uuid NOT NULL,
                "PersianName" character varying(150) NOT NULL,
                "EnglishName" character varying(150),
                "Category" character varying(60) NOT NULL,
                "SerialNumber" character varying(80),
                "Location" character varying(100) NOT NULL,
                "PurchaseDate" date,
                "UnitPrice" numeric(18,2) NOT NULL DEFAULT 0,
                "Quantity" integer NOT NULL DEFAULT 1,
                "SupplierName" character varying(120),
                "Note" character varying(500),
                "IsActive" boolean NOT NULL DEFAULT true,
                "DisposalNote" character varying(300),
                "DisposedAt" timestamp with time zone,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_CafeAssets" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_CafeAssets_Category_IsActive" ON "CafeAssets" ("Category", "IsActive");

            CREATE TABLE IF NOT EXISTS "CafeAssetPhotos" (
                "Id" uuid NOT NULL,
                "AssetId" uuid NOT NULL,
                "ImageUrl" character varying(300) NOT NULL,
                "Caption" character varying(150),
                "IsPrimary" boolean NOT NULL DEFAULT false,
                CONSTRAINT "PK_CafeAssetPhotos" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_CafeAssetPhotos_CafeAssets_AssetId" FOREIGN KEY ("AssetId") REFERENCES "CafeAssets" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_CafeAssetPhotos_AssetId_IsPrimary" ON "CafeAssetPhotos" ("AssetId", "IsPrimary");

            CREATE TABLE IF NOT EXISTS "AdminActivityLogs" (
                "Id" uuid NOT NULL,
                "ActorId" uuid,
                "ActorUsername" character varying(100) NOT NULL,
                "ActorDisplayName" character varying(150),
                "Action" character varying(30) NOT NULL,
                "SectionId" character varying(80) NOT NULL,
                "SectionTitle" character varying(120) NOT NULL,
                "EntityLabel" character varying(200),
                "Description" character varying(500) NOT NULL,
                "ChangedFields" character varying(500),
                "HttpMethod" character varying(10) NOT NULL,
                "Path" character varying(300) NOT NULL,
                "StatusCode" integer NOT NULL DEFAULT 0,
                "Succeeded" boolean NOT NULL DEFAULT true,
                "IpAddress" character varying(60),
                "UserAgent" character varying(300),
                "OccurredAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_AdminActivityLogs" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_AdminActivityLogs_OccurredAt" ON "AdminActivityLogs" ("OccurredAt");
            CREATE INDEX IF NOT EXISTS "IX_AdminActivityLogs_ActorUsername_OccurredAt" ON "AdminActivityLogs" ("ActorUsername", "OccurredAt");
            CREATE INDEX IF NOT EXISTS "IX_AdminActivityLogs_SectionId_OccurredAt" ON "AdminActivityLogs" ("SectionId", "OccurredAt");
            ALTER TABLE "RecipeItems" ADD COLUMN IF NOT EXISTS "PreparationNote" character varying(1000);
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "IsOnlineSalesEnabled" boolean NOT NULL DEFAULT TRUE;
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "OnlineSalesNotice" character varying(500) NOT NULL DEFAULT '';
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "EventBannerEnabled" boolean NOT NULL DEFAULT FALSE;
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "EventBannerImageUrl" character varying(400) NOT NULL DEFAULT '';
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "EventBannerTitle" character varying(200) NOT NULL DEFAULT '';
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "EventBannerLinkUrl" character varying(400) NOT NULL DEFAULT '';
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "EventBannerStartsAt" timestamp with time zone;
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "EventBannerEndsAt" timestamp with time zone;
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "TimeZoneId" character varying(64) NOT NULL DEFAULT 'Asia/Tehran';
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "LightThemeStartHour" integer NOT NULL DEFAULT 6;
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "DarkThemeStartHour" integer NOT NULL DEFAULT 20;
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "ThemeMode" character varying(16) NOT NULL DEFAULT 'auto';
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "AllowManualThemeOverride" boolean NOT NULL DEFAULT TRUE;
            UPDATE "SiteSettings" SET "TimeZoneId" = 'Asia/Tehran' WHERE "TimeZoneId" = '';
            UPDATE "SiteSettings" SET "LightThemeStartHour" = 6 WHERE "LightThemeStartHour" = 0;
            UPDATE "SiteSettings" SET "DarkThemeStartHour" = 20 WHERE "DarkThemeStartHour" = 0;
            UPDATE "SiteSettings" SET "ThemeMode" = 'auto' WHERE "ThemeMode" = '';
            UPDATE "SiteSettings" SET "AllowManualThemeOverride" = TRUE WHERE "AllowManualThemeOverride" = FALSE;
            CREATE TABLE IF NOT EXISTS "CostControlBoards" (
                "Id" uuid NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "Json" text NOT NULL,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                "Version" integer NOT NULL,
                CONSTRAINT "PK_CostControlBoards" PRIMARY KEY ("Id")
            );
            CREATE TABLE IF NOT EXISTS "ProductWikiGuides" (
                "Id" uuid NOT NULL,
                "MenuItemId" uuid NOT NULL,
                "Overview" character varying(4000),
                "QualityStandards" character varying(4000),
                "EquipmentNotes" character varying(2000),
                "ServingNotes" character varying(2000),
                "IsPublished" boolean NOT NULL DEFAULT FALSE,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_ProductWikiGuides" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ProductWikiGuides_MenuItemId" ON "ProductWikiGuides" ("MenuItemId");
            CREATE TABLE IF NOT EXISTS "ProductWikiSteps" (
                "Id" uuid NOT NULL,
                "MenuItemId" uuid NOT NULL,
                "StepOrder" integer NOT NULL,
                "Title" character varying(200) NOT NULL,
                "Instructions" character varying(4000) NOT NULL,
                "DurationMinutes" integer,
                "IsQualityCheckpoint" boolean NOT NULL DEFAULT FALSE,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_ProductWikiSteps" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ProductWikiSteps_MenuItemId_StepOrder" ON "ProductWikiSteps" ("MenuItemId", "StepOrder");
            ALTER TABLE "StockMovements" ADD COLUMN IF NOT EXISTS "ProductionBatchId" uuid;
            CREATE TABLE IF NOT EXISTS "MenuItemStocks" (
                "Id" uuid NOT NULL,
                "MenuItemId" uuid NOT NULL,
                "CurrentQuantity" numeric(12,3) NOT NULL DEFAULT 0,
                "MinAlertQuantity" numeric(12,3) NOT NULL DEFAULT 0,
                "LastUpdatedAt" timestamp with time zone NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_MenuItemStocks" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_MenuItemStocks_MenuItemId" ON "MenuItemStocks" ("MenuItemId");
            CREATE TABLE IF NOT EXISTS "ProductionBatches" (
                "Id" uuid NOT NULL,
                "MenuItemId" uuid NOT NULL,
                "QuantityProduced" numeric(12,3) NOT NULL,
                "Note" character varying(1000),
                "ProducedAt" timestamp with time zone NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_ProductionBatches" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_ProductionBatches_MenuItemId" ON "ProductionBatches" ("MenuItemId");
            CREATE INDEX IF NOT EXISTS "IX_ProductionBatches_ProducedAt" ON "ProductionBatches" ("ProducedAt");
            CREATE INDEX IF NOT EXISTS "IX_StockMovements_ProductionBatchId" ON "StockMovements" ("ProductionBatchId");
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "FulfillmentStatus" character varying(30) NOT NULL DEFAULT 'None';
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "FulfillmentUpdatedAt" timestamp with time zone;
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "ReadyAt" timestamp with time zone;
            ALTER TABLE "Orders" ADD COLUMN IF NOT EXISTS "ReadySmsSentAt" timestamp with time zone;
            UPDATE "Orders" SET "FulfillmentStatus" = 'Registered' WHERE "Status" = 'Paid' AND ("FulfillmentStatus" = 'None' OR "FulfillmentStatus" = '');
            CREATE INDEX IF NOT EXISTS "IX_Orders_FulfillmentStatus" ON "Orders" ("FulfillmentStatus");
            ALTER TABLE "AdminUsers" ADD COLUMN IF NOT EXISTS "IsSuperAdmin" boolean NOT NULL DEFAULT false;
            UPDATE "AdminUsers" SET "IsSuperAdmin" = true WHERE "Username" = 'admin';
            CREATE TABLE IF NOT EXISTS "AdminUserPermissions" (
                "Id" uuid NOT NULL,
                "AdminUserId" uuid NOT NULL,
                "PermissionKey" character varying(100) NOT NULL,
                CONSTRAINT "PK_AdminUserPermissions" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_AdminUserPermissions_AdminUsers_AdminUserId" FOREIGN KEY ("AdminUserId") REFERENCES "AdminUsers" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_AdminUserPermissions_AdminUserId_PermissionKey" ON "AdminUserPermissions" ("AdminUserId", "PermissionKey");
            CREATE TABLE IF NOT EXISTS "Accounts" (
                "Id" uuid NOT NULL,
                "Code" character varying(20) NOT NULL,
                "Name" character varying(200) NOT NULL,
                "NamePersian" character varying(200) NOT NULL,
                "Type" character varying(20) NOT NULL,
                "IsSystem" boolean NOT NULL DEFAULT false,
                "IsActive" boolean NOT NULL DEFAULT true,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_Accounts" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Accounts_Code" ON "Accounts" ("Code");
            CREATE TABLE IF NOT EXISTS "Partners" (
                "Id" uuid NOT NULL,
                "Name" character varying(200) NOT NULL,
                "OwnershipPercentage" numeric(8,4) NOT NULL,
                "Email" character varying(200),
                "Phone" character varying(50),
                "Notes" character varying(1000),
                "IsActive" boolean NOT NULL DEFAULT true,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_Partners" PRIMARY KEY ("Id")
            );
            CREATE TABLE IF NOT EXISTS "JournalEntries" (
                "Id" uuid NOT NULL,
                "ReferenceNumber" character varying(30) NOT NULL,
                "EntryDate" date NOT NULL,
                "SourceType" character varying(30) NOT NULL,
                "SourceId" uuid,
                "Description" character varying(1000) NOT NULL,
                "IsPosted" boolean NOT NULL DEFAULT true,
                "PostedAt" timestamp with time zone,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_JournalEntries" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_JournalEntries_ReferenceNumber" ON "JournalEntries" ("ReferenceNumber");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_JournalEntries_SourceType_SourceId" ON "JournalEntries" ("SourceType", "SourceId");
            CREATE INDEX IF NOT EXISTS "IX_JournalEntries_EntryDate" ON "JournalEntries" ("EntryDate");
            CREATE TABLE IF NOT EXISTS "JournalLines" (
                "Id" uuid NOT NULL,
                "JournalEntryId" uuid NOT NULL,
                "AccountId" uuid NOT NULL,
                "Debit" numeric(18,2) NOT NULL DEFAULT 0,
                "Credit" numeric(18,2) NOT NULL DEFAULT 0,
                "Description" character varying(500),
                "PartnerId" uuid,
                CONSTRAINT "PK_JournalLines" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_JournalLines_JournalEntries_JournalEntryId" FOREIGN KEY ("JournalEntryId") REFERENCES "JournalEntries" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_JournalLines_Accounts_AccountId" FOREIGN KEY ("AccountId") REFERENCES "Accounts" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_JournalLines_Partners_PartnerId" FOREIGN KEY ("PartnerId") REFERENCES "Partners" ("Id") ON DELETE SET NULL
            );
            CREATE TABLE IF NOT EXISTS "PartnerCapitalTransactions" (
                "Id" uuid NOT NULL,
                "PartnerId" uuid NOT NULL,
                "Type" character varying(20) NOT NULL,
                "Amount" numeric(18,2) NOT NULL,
                "TransactionDate" date NOT NULL,
                "Description" character varying(1000),
                "JournalEntryId" uuid,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_PartnerCapitalTransactions" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_PartnerCapitalTransactions_Partners_PartnerId" FOREIGN KEY ("PartnerId") REFERENCES "Partners" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_PartnerCapitalTransactions_JournalEntries_JournalEntryId" FOREIGN KEY ("JournalEntryId") REFERENCES "JournalEntries" ("Id") ON DELETE SET NULL
            );
            CREATE TABLE IF NOT EXISTS "ProfitDistributions" (
                "Id" uuid NOT NULL,
                "PeriodStart" date NOT NULL,
                "PeriodEnd" date NOT NULL,
                "TotalNetProfit" numeric(18,2) NOT NULL,
                "Status" character varying(20) NOT NULL,
                "FinalizedAt" timestamp with time zone,
                "JournalEntryId" uuid,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_ProfitDistributions" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_ProfitDistributions_JournalEntries_JournalEntryId" FOREIGN KEY ("JournalEntryId") REFERENCES "JournalEntries" ("Id") ON DELETE SET NULL
            );
            CREATE TABLE IF NOT EXISTS "ProfitDistributionLines" (
                "Id" uuid NOT NULL,
                "ProfitDistributionId" uuid NOT NULL,
                "PartnerId" uuid NOT NULL,
                "OwnershipPercentage" numeric(8,4) NOT NULL,
                "AllocatedAmount" numeric(18,2) NOT NULL,
                CONSTRAINT "PK_ProfitDistributionLines" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_ProfitDistributionLines_ProfitDistributions_ProfitDistributionId" FOREIGN KEY ("ProfitDistributionId") REFERENCES "ProfitDistributions" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_ProfitDistributionLines_Partners_PartnerId" FOREIGN KEY ("PartnerId") REFERENCES "Partners" ("Id") ON DELETE RESTRICT
            );
            INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
            SELECT '20260722120000_AddAccountingModule', '10.0.9'
            WHERE NOT EXISTS (
                SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260722120000_AddAccountingModule'
            );
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "CustomDrinkBuilderEnabled" boolean NOT NULL DEFAULT TRUE;
            ALTER TABLE "SiteSettings" ADD COLUMN IF NOT EXISTS "ReceiptLayoutJson" character varying(12000);
            ALTER TABLE "OrderLines" ADD COLUMN IF NOT EXISTS "CustomDrinkSummary" text[] NOT NULL DEFAULT ARRAY[]::text[];
            ALTER TABLE "OrderLines" ADD COLUMN IF NOT EXISTS "CustomizationJson" text;
            CREATE TABLE IF NOT EXISTS "DrinkBuilderProfiles" (
                "Id" uuid NOT NULL,
                "MenuItemId" uuid NOT NULL,
                "Name" character varying(150) NOT NULL,
                "IsEnabled" boolean NOT NULL,
                "DisplayOrder" integer NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text,
                "LastModifiedAt" timestamp with time zone,
                "LastModifiedBy" text,
                CONSTRAINT "PK_DrinkBuilderProfiles" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_DrinkBuilderProfiles_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_DrinkBuilderProfiles_MenuItemId" ON "DrinkBuilderProfiles" ("MenuItemId");
            CREATE TABLE IF NOT EXISTS "DrinkBuilderGroups" (
                "Id" uuid NOT NULL,
                "ProfileId" uuid NOT NULL,
                "Name" character varying(150) NOT NULL,
                "InputType" character varying(20) NOT NULL,
                "SelectionMode" character varying(20) NOT NULL,
                "MinSelections" integer NOT NULL,
                "MaxSelections" integer NOT NULL,
                "IsRequired" boolean NOT NULL,
                "DisplayOrder" integer NOT NULL,
                CONSTRAINT "PK_DrinkBuilderGroups" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_DrinkBuilderGroups_DrinkBuilderProfiles_ProfileId" FOREIGN KEY ("ProfileId") REFERENCES "DrinkBuilderProfiles" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_DrinkBuilderGroups_ProfileId_DisplayOrder" ON "DrinkBuilderGroups" ("ProfileId", "DisplayOrder");
            CREATE TABLE IF NOT EXISTS "DrinkBuilderOptions" (
                "Id" uuid NOT NULL,
                "GroupId" uuid NOT NULL,
                "Name" character varying(150) NOT NULL,
                "EnglishName" character varying(150),
                "Unit" character varying(20) NOT NULL,
                "PricePerUnit" numeric(18,2) NOT NULL,
                "MinAmount" numeric(18,3) NOT NULL,
                "MaxAmount" numeric(18,3) NOT NULL,
                "Step" numeric(18,3) NOT NULL,
                "DefaultAmount" numeric(18,3) NOT NULL,
                "IsDefault" boolean NOT NULL,
                "IsActive" boolean NOT NULL,
                "DisplayOrder" integer NOT NULL,
                CONSTRAINT "PK_DrinkBuilderOptions" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_DrinkBuilderOptions_DrinkBuilderGroups_GroupId" FOREIGN KEY ("GroupId") REFERENCES "DrinkBuilderGroups" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_DrinkBuilderOptions_GroupId_DisplayOrder" ON "DrinkBuilderOptions" ("GroupId", "DisplayOrder");
            """,
            cancellationToken);
    }

    private async Task SeedCafeOpenHoursAsync(CancellationToken cancellationToken)
    {
        var existing = await _dbContext.CafeOpenHours.ToListAsync(cancellationToken);
        var added = false;

        for (var weekday = 0; weekday <= 6; weekday++)
        {
            if (existing.Exists(row => row.Weekday == weekday))
            {
                continue;
            }

            // default: open 09:00–22:00, Friday closed
            _dbContext.CafeOpenHours.Add(
                new CafeOpenHour(
                    weekday,
                    weekday != (int)DayOfWeek.Friday,
                    new TimeOnly(9, 0),
                    new TimeOnly(22, 0)));
            added = true;
        }

        if (added)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SeedSystemRolesAsync(CancellationToken cancellationToken)
    {
        var seeded = await _dbContext.AdminRoles
            .Select(entity => entity.Name)
            .ToListAsync(cancellationToken);

        var presets = new (string Name, string DisplayName, string[] Permissions)[]
        {
            (Domain.Constants.RoleNames.Admin, "مدیر کل", Domain.Constants.DefaultRolePermissions.Admin),
            (Domain.Constants.RoleNames.Cashier, "صندوقدار", Domain.Constants.DefaultRolePermissions.Cashier),
            (Domain.Constants.RoleNames.InventoryManager, "مدیر انبار", Domain.Constants.DefaultRolePermissions.InventoryManager),
            (Domain.Constants.RoleNames.Hr, "منابع انسانی", Domain.Constants.DefaultRolePermissions.Hr),
        };

        var added = false;
        foreach (var preset in presets)
        {
            if (seeded.Contains(preset.Name))
            {
                continue;
            }

            var role = new AdminRole(preset.Name, preset.DisplayName, isSystem: true);
            role.ReplacePermissions(preset.Permissions);
            _dbContext.AdminRoles.Add(role);
            added = true;
        }

        if (added)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        // The «مدیر کل» role is the full-access bundle: when a release introduces a
        // brand-new permission, append it so existing installs keep seeing new screens.
        var adminRole = await _dbContext.AdminRoles
            .Include(role => role.Permissions)
            .FirstOrDefaultAsync(
                role => role.Name == Domain.Constants.RoleNames.Admin,
                cancellationToken);

        if (adminRole is not null)
        {
            var existingKeys = adminRole.Permissions
                .Select(permission => permission.PermissionKey)
                .ToHashSet(StringComparer.Ordinal);

            var missingKeys = Domain.Constants.DefaultRolePermissions.Admin
                .Where(key => !existingKeys.Contains(key))
                .ToList();

            if (missingKeys.Count > 0)
            {
                foreach (var permissionKey in missingKeys)
                {
                    _dbContext.AdminRolePermissions.Add(
                        new AdminRolePermission(adminRole.Id, permissionKey));
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private async Task SeedSiteSettingsAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.SiteSettings.AnyAsync(cancellationToken))
        {
            return;
        }

        if (!_environment.IsDevelopment())
        {
            // Neutral bootstrap row: no invented phone number, address, opening
            // hours or marketing copy. The owner fills these in from the admin UI.
            _dbContext.SiteSettings.Add(new SiteSettings
            {
                CafeName = "کافه شوگریستا",
                BrowserTitle = "کافه شوگریستا",
                BrandTitle = "شوگریستا",
                IsOnlineSalesEnabled = false,
                OnlineSalesNotice = "سفارش آنلاین پس از پیکربندی درگاه پرداخت فعال می‌شود."
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        _dbContext.SiteSettings.Add(new SiteSettings
        {
            CafeName = "Sugarista Cafe",
            BrowserTitle = "Sugarista Cafe | Digital Menu",
            MetaDescription = "منوی دیجیتال کافه شوگریستا؛ مرور سریع دسته‌ها، جستجوی آسان و تجربه بهتر برای مهمان‌های QR.",
            Eyebrow = "Sugarista Cafe",
            BrandTitle = "منوی دیجیتال شوگریستا",
            BrandSubtitle = "Mobile-first QR menu for fast in-cafe browsing",
            HeroBadgeText = "Scan, choose, then order at the counter",
            HeroTitle = "منو را سریع ببینید، دسته را انتخاب کنید و راحت سفارش دهید",
            HeroDescription = "این نسخه برای UX بهتر بازطراحی شده تا مهمان بعد از اسکن QR سریع‌تر به آیتم‌ها برسد، دسته‌ها را واضح ببیند و بدون شلوغی تصمیم بگیرد.",
            HeroPrimaryButtonLabel = "شروع مرور منو",
            HeroSecondaryButtonLabel = "پرفروش‌ها",
            HeroHours = "08:00 - 23:00",
            HowToOrderLabel = "How To Order",
            HowToOrderTitle = "سفارش در 3 قدم",
            HowToOrderStatus = "Fast UX",
            StepOneTitle = "دسته را انتخاب کنید",
            StepOneDescription = "از نوار دسته‌ها برای رسیدن سریع به بخش موردنظر استفاده کنید.",
            StepTwoTitle = "در منو جستجو کنید",
            StepTwoDescription = "نام نوشیدنی یا دسر را بنویسید تا سریع پیدا شود.",
            StepThreeTitle = "به صندوق اعلام کنید",
            StepThreeDescription = "نام آیتم و تعداد را بگویید تا سفارش ثبت شود.",
            QuickAccessLabel = "Quick Access",
            QuickAccessTitle = "مسیر سریع برای انتخاب",
            QuickAccessDescription = "برای QR menu مهم است که مسیر رسیدن به آیتم کوتاه و واضح باشد.",
            PopularLabel = "Popular Now",
            PopularTitle = "پیشنهادهای سریع برای مهمان‌های جدید",
            PopularDescription = "اگر عجله دارید، از این آیتم‌های پرفروش شروع کنید.",
            MenuLabel = "Browse Menu",
            MenuTitle = "منوی کامل",
            MenuToolbarHint = "برای ثبت سفارش، نام آیتم را به صندوق اعلام کنید.",
            SearchPlaceholder = "مثلا: لاته، چیزکیک، کروسان...",
            VisitLabel = "Visit Sugarista",
            VisitTitle = "اطلاعات کافه",
            VisitDescription = "این بخش عمدا کوتاه نگه داشته شده تا تمرکز اصلی روی منو بماند و تجربه QR سریع‌تر باشد.",
            ContactPhone = "+980000000000",
            Address = "Tehran, Your Cafe Address Here",
            BreakfastHours = "08:00 تا 13:00",
            TakeawayStatus = "Available Daily",
            InstagramUrl = "https://instagram.com/",
            FooterText = "Sugarista Cafe Digital Menu Theme",
            FooterPopularLabel = "پرفروش‌ها",
            FooterMenuLabel = "منو",
            FooterCallLabel = "تماس",
            IsOnlineSalesEnabled = true,
            OnlineSalesNotice = "فروش آنلاین موقتاً غیرفعال است؛ می‌توانید حضوری سفارش دهید."
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedMenuAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.Categories.AnyAsync(cancellationToken) || await _dbContext.MenuItems.AnyAsync(cancellationToken))
        {
            await SeedAddonItemsAsync(cancellationToken);
            await SeedMenuModifiersAsync(cancellationToken);
            return;
        }

        var categories = new[]
        {
            new Category("coffee", "قهوه", 1),
            new Category("cold-drinks", "نوشیدنی سرد", 2),
            new Category("breakfast", "صبحانه", 3),
            new Category("dessert", "دسر", 4),
            new Category("tea-mocktail", "چای و موکتل", 5)
        };

        _dbContext.Categories.AddRange(categories);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var categoryMap = categories.ToDictionary(category => category.Slug, StringComparer.OrdinalIgnoreCase);

        MenuItem CreateMenuItem(
            string categorySlug,
            string persianName,
            string englishName,
            string description,
            int price,
            string[] tags,
            string? badge,
            bool featured,
            string accent,
            string shortLabel,
            int displayOrder)
        {
            return new MenuItem(
                categoryMap[categorySlug].Id,
                persianName,
                englishName,
                description,
                imageUrl: null,
                galleryImageUrls: [],
                specialOfferPrice: null,
                taxPercent: 0,
                isOrderable: true,
                preparingDurationMinutes: null,
                calories: null,
                allergens: [],
                volume: null,
                smallPrice: null,
                smallSpecialOfferPrice: null,
                smallVolume: null,
                smallName: null,
                mediumPrice: price,
                mediumSpecialOfferPrice: null,
                mediumVolume: null,
                mediumName: null,
                largePrice: null,
                largeSpecialOfferPrice: null,
                largeVolume: null,
                largeName: null,
                tags,
                badge,
                featured,
                accent,
                shortLabel,
                displayOrder);
        }

        _dbContext.MenuItems.AddRange(
            CreateMenuItem("coffee", "اسپرسو دوبل", "Double Espresso", "شات دوبل با کرمای غلیظ و طعمی متعادل؛ انتخاب کلاسیک برای شروع روز.", 98000, ["Strong", "Hot", "Classic"], "پرفروش", true, "linear-gradient(135deg, #5b3425, #8a5339)", "ES", 1),
            CreateMenuItem("coffee", "کارامل ماکیاتو", "Caramel Macchiato", "اسپرسو، شیر بخار داده شده و لایه کارامل برای طعمی نرم و محبوب.", 145000, ["Sweet", "Milk", "Signature"], "ویژه", true, "linear-gradient(135deg, #8a4f36, #d38b52)", "CM", 2),
            CreateMenuItem("cold-drinks", "آیس لاته وانیل", "Vanilla Iced Latte", "لاته خنک با رایحه وانیل، مناسب روزهای گرم و سفارش‌های بیرون‌بر.", 158000, ["Cold", "Vanilla", "Takeaway"], string.Empty, true, "linear-gradient(135deg, #7b5d4a, #c7a383)", "VL", 1),
            CreateMenuItem("cold-drinks", "موکا فراپه", "Mocha Frappe", "ترکیب قهوه، شکلات و یخ با بافتی خامه‌ای و طعمی دسرگونه.", 168000, ["Chocolate", "Cold", "Blended"], "جدید", false, "linear-gradient(135deg, #4f342c, #8f6655)", "MF", 2),
            CreateMenuItem("breakfast", "املت آووکادو", "Avocado Omelet", "املت نرم با نان تست، آووکادو و سالاد کوچک؛ مناسب صبحانه سبک و سالم.", 225000, ["Healthy", "Breakfast", "Fresh"], string.Empty, false, "linear-gradient(135deg, #507c4a, #9fc370)", "AO", 1),
            CreateMenuItem("breakfast", "پنکیک بری بری", "Berry Pancake", "پنکیک نرم با میوه تازه، سس بری و کمی عسل؛ مناسب اشتراک دو نفره.", 248000, ["Sweet", "Berry", "Brunch"], "محبوب", true, "linear-gradient(135deg, #7b3754, #d9899f)", "PB", 2),
            CreateMenuItem("dessert", "چیزکیک سن سباستین", "San Sebastian Cheesecake", "بافت کرمی با رویه برشته و سرو کنار سس کارامل یا شکلات.", 175000, ["Dessert", "Creamy", "Best Seller"], "پرفروش", true, "linear-gradient(135deg, #a0653f, #e1b487)", "CS", 1),
            CreateMenuItem("dessert", "براونی گرم با بستنی", "Warm Brownie With Ice Cream", "براونی شکلاتی تازه با اسکوپ بستنی وانیلی و سس شکلات داغ.", 182000, ["Chocolate", "Warm", "Dessert"], string.Empty, false, "linear-gradient(135deg, #4d3025, #7f5546)", "BW", 2),
            CreateMenuItem("tea-mocktail", "موکتل رد بری", "Red Berry Mocktail", "ترکیب ردبری، لیمو و نعناع با طعمی ترش و خنک برای عصرهای تابستانی.", 152000, ["Fruity", "Iced", "Refreshing"], "Fresh", false, "linear-gradient(135deg, #8c3145, #d46b84)", "RB", 1),
            CreateMenuItem("tea-mocktail", "چای ماسالا", "Masala Tea", "چای معطر با ادویه‌های گرم و شیر، مناسب مهمان‌هایی که طعم متفاوت می‌خواهند.", 118000, ["Spicy", "Hot", "Aromatic"], string.Empty, false, "linear-gradient(135deg, #7b4937, #b97f56)", "TM", 2),
            CreateMenuItem("cold-drinks", "کلد برو پرتقال", "Orange Cold Brew", "کلد برو روشن با عصاره پرتقال؛ سبک، میوه‌ای و مناسب دوستداران طعم خاص.", 149000, ["Cold Brew", "Citrus", "Specialty"], "باریستا چویس", false, "linear-gradient(135deg, #7b4426, #e3a155)", "CB", 3),
            CreateMenuItem("breakfast", "ساندویچ کروسان بوقلمون", "Turkey Croissant Sandwich", "کروسان کره‌ای با بوقلمون دودی، پنیر و سس خردل ملایم.", 235000, ["Savory", "Croissant", "Popular"], string.Empty, false, "linear-gradient(135deg, #916239, #d6aa75)", "CT", 3)
        );

        await _dbContext.SaveChangesAsync(cancellationToken);

        await SeedAddonItemsAsync(cancellationToken);
        await SeedMenuModifiersAsync(cancellationToken);
    }

    private async Task SeedAddonItemsAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.AddonItems.AnyAsync(cancellationToken))
        {
            return;
        }

        _dbContext.AddonItems.AddRange(
            new AddonItem("شات اضافه اسپرسو", "Extra Espresso Shot", "یک شات اضافه برای نوشیدنی‌های قهوه‌ای.", 35000, ["Coffee", "Extra"], 1),
            new AddonItem("شیر بادام", "Almond Milk", "جایگزین شیر معمولی در نوشیدنی.", 30000, ["Milk", "Vegan"], 2),
            new AddonItem("شربت وانیل", "Vanilla Syrup", "افزودن شربت وانیل به نوشیدنی.", 25000, ["Syrup", "Sweet"], 3)
        );

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedMenuModifiersAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.MenuModifiers.AnyAsync(cancellationToken))
        {
            return;
        }

        _dbContext.MenuModifiers.AddRange(
            new MenuModifier("بدون شکر", "No Sugar", 1),
            new MenuModifier("کم شکر", "Less Sugar", 2),
            new MenuModifier("بدون یخ", "No Ice", 3),
            new MenuModifier("Extra Hot", "Extra Hot", 4)
        );

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedIngredientsAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.Ingredients.AnyAsync(cancellationToken))
        {
            return;
        }

        _dbContext.Ingredients.AddRange(
            new Ingredient("شیر", "Milk", "ml", "شیر تازه پاستوریزه", 1, inventoryLocation: "refrigerator"),
            new Ingredient("اسپرسو", "Espresso", "ml", "شات اسپرسو دوبل", 2, inventoryLocation: "bar"),
            new Ingredient("شکر", "Sugar", "gr", "شکر سفید معمولی", 3, inventoryLocation: "dry"),
            new Ingredient("خامه", "Cream", "ml", "خامه پرچرب قنادی", 4, inventoryLocation: "refrigerator"),
            new Ingredient("آب", "Water", "ml", "آب فیلتر شده", 5, inventoryLocation: "kitchen"),
            new Ingredient("شربت وانیل", "Vanilla Syrup", "ml", "شربت وانیل خالص", 6, inventoryLocation: "bar"),
            new Ingredient("شکلات تلخ", "Dark Chocolate", "gr", "پودر کاکائو یا شکلات ذوب شده", 7, inventoryLocation: "dry"),
            new Ingredient("پودر قهوه", "Coffee Grounds", "gr", "قهوه آسیاب شده اسپرسو", 8, inventoryLocation: "bar")
        );

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedInventoryStocksAsync(CancellationToken cancellationToken)
    {
        // Create an InventoryStock row for every ingredient that doesn't have one yet.
        var ingredientsWithoutStock = await _dbContext.Ingredients
            .Where(i => !_dbContext.InventoryStocks.Any(s => s.IngredientId == i.Id))
            .ToListAsync(cancellationToken);

        if (ingredientsWithoutStock.Count == 0)
        {
            return;
        }

        _dbContext.InventoryStocks.AddRange(
            ingredientsWithoutStock.Select(ingredient => new InventoryStock(ingredient.Id, minAlertQuantity: 0)));

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedAdminAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.AdminUsers.AnyAsync(cancellationToken))
        {
            return;
        }

        // Web-panel credentials chosen on the first-run setup page take priority
        // over the environment, so a fresh install needs no env passwords at all.
        var setupSecrets = _appSetupStore.Load();
        var adminOptions = _adminOptions.Value;
        var username = (setupSecrets.AdminUsername ?? adminOptions.Username).Trim();
        var displayName = string.IsNullOrWhiteSpace(setupSecrets.AdminDisplayName)
            ? adminOptions.DisplayName
            : setupSecrets.AdminDisplayName;
        var password = setupSecrets.AdminPassword ?? adminOptions.Password;

        var adminUser = new AdminUser(
            username,
            displayName,
            passwordHash: "placeholder",
            role: RoleNames.SuperAdmin);

        adminUser.SetSuperAdmin(true);
        adminUser.SetPasswordHash(_adminPasswordService.HashPassword(adminUser, password));

        _dbContext.AdminUsers.Add(adminUser);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Seeded default admin user {Username}.", adminUser.Username);
    }

    private async Task EnsureBootstrapSuperAdminAsync(CancellationToken cancellationToken)
    {
        var adminOptions = _adminOptions.Value;
        var bootstrapAdmin = await _dbContext.AdminUsers
            .FirstOrDefaultAsync(user => user.Username == adminOptions.Username.Trim().ToLowerInvariant(), cancellationToken);

        if (bootstrapAdmin is null || bootstrapAdmin.IsSuperAdmin)
        {
            return;
        }

        bootstrapAdmin.SetSuperAdmin(true);
        bootstrapAdmin.UpdateProfile(
            bootstrapAdmin.Username,
            bootstrapAdmin.DisplayName,
            RoleNames.SuperAdmin,
            bootstrapAdmin.IsActive,
            isSuperAdmin: true);
        bootstrapAdmin.ReplacePermissions([]);

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Promoted bootstrap admin {Username} to super admin.", bootstrapAdmin.Username);
    }

    private async Task SeedSalonAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.SalonTables.AnyAsync(cancellationToken))
        {
            return;
        }

        _dbContext.SalonTables.AddRange(
            new SalonTable("میز ۱", 2, 1),
            new SalonTable("میز ۲", 2, 2),
            new SalonTable("میز ۳", 4, 3),
            new SalonTable("میز ۴", 4, 4),
            new SalonTable("میز ۵", 6, 5),
            new SalonTable("میز VIP", 8, 6));

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedAccountingAccountsAsync(CancellationToken cancellationToken)
    {
        var existingCodes = await _dbContext.Accounts
            .Select(account => account.Code)
            .ToListAsync(cancellationToken);

        foreach (var seed in AccountingAccountCodes.SeedAccounts)
        {
            if (existingCodes.Contains(seed.Code))
            {
                continue;
            }

            _dbContext.Accounts.Add(new Account(seed.Code, seed.Name, seed.NamePersian, seed.Type, isSystem: true));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedBlogStarterContentAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.BlogCategories.AnyAsync(cancellationToken) ||
            await _dbContext.BlogPosts.AnyAsync(cancellationToken))
        {
            return;
        }

        var catGuide = new BlogCategory(
            name: "راهنمای جامع قهوه",
            slug: "coffee-guide",
            description: "شناخت انواع قهوه، نوشیدنی‌های بر پایه اسپرسو، کافئین و انتخاب بهترین فنجان قهوه متناسب با ذائقه شما.",
            metaTitle: "راهنمای جامع قهوه | مجله قهوه شوگریستا",
            metaDescription: "آموزش تخصصی شناخت انواع قهوه، اسپرسو، لاته، آمریکانو و نکات انتخاب قهوه باکیفیت در مجله شوگریستا.",
            accentColor: "#7c4a2d",
            displayOrder: 1);

        var catBrewing = new BlogCategory(
            name: "روش‌های دم‌آوری",
            slug: "brewing-methods",
            description: "رسپی‌های دقیق، نسبت آب به قهوه، دمای ایده‌آل و فوت‌وفن عصاره‌گیری اسپرسو، V60، کمکس، فرنچ‌پرس و موکاپات.",
            metaTitle: "آموزش روش‌های دم‌آوری قهوه | مجله شوگریستا",
            metaDescription: "راهنمای گام‌به‌گام دم‌آوری قهوه اسپرسو، V60، فرنچ‌پرس و موکاپات با نسبت‌های استاندارد باریستا.",
            accentColor: "#9a5b2c",
            displayOrder: 2);

        var catBeans = new BlogCategory(
            name: "دانه‌های قهوه و رُست",
            slug: "coffee-beans-roast",
            description: "آشنایی با تفاوت عربیکا و روبوستا، خاستگاه‌های معروف قهوه دنیا، فرآوری دانه و درجات مختلف رُست.",
            metaTitle: "شناخت دانه‌های قهوه و رُست | مجله شوگریستا",
            metaDescription: "همه‌چیز درباره دانه قهوه عربیکا و روبوستا، رُست لایت تا دارک و تاثیر خاستگاه بر طعم فنجان قهوه.",
            accentColor: "#5e3a24",
            displayOrder: 3);

        var catCulture = new BlogCategory(
            name: "کافه‌گردی و سلامت",
            slug: "coffee-lifestyle",
            description: "خواص علمی قهوه، بهترین زمان نوشیدن کافئین، ترکیب قهوه با دسر و فرهنگ کافه‌نشینی مدرن.",
            metaTitle: "خواص قهوه و سبک زندگی کافه | مجله شوگریستا",
            metaDescription: "بررسی علمی خواص قهوه، زمان طلایی نوشیدن قهوه و نکات کافه‌گردی در مجله شوگریستا.",
            accentColor: "#aa3171",
            displayOrder: 4);

        _dbContext.BlogCategories.AddRange(catGuide, catBrewing, catBeans, catCulture);

        var now = DateTimeOffset.UtcNow;

        var post1 = new BlogPost(
            title: "راهنمای جامع قهوه: از دانه تا فنجان، انواع نوشیدنی‌ها و انتخاب بهترین قهوه",
            slug: "complete-coffee-guide",
            excerpt: "اگر می‌خواهید دنیای قهوه را از صفر تا صد بشناسید—از شناخت دانه عربیکا و قهوه تخصصی (اسپشیالتی) تا تفاوت اسپرسو، آمریکانو، لاته و کاپوچینو—این راهنمای کامل برای شما نوشته شده است.",
            contentMarkdown: """
## قهوه چیست و چرا طعم هر فنجان متفاوت است؟

قهوه یکی از محبوب‌ترین نوشیدنی‌های جهان است که از دانه‌های برشته‌شدهٔ میوهٔ درخت قهوه (گیلاس قهوه) به دست می‌آید. طعم نهایی فنجانی که در کافه یا خانه می‌نوشید نتیجهٔ پنج عامل کلیدی است: **گونهٔ دانه (عربیکا یا روبوستا)**، **خاستگاه و ارتفاع مزرعه**، **روش فرآوری**، **درجهٔ رُست (برشته‌کاری)** و در نهایت **دقت دم‌آوری و آسیاب**.

> در قهوهٔ تخصصی (Specialty Coffee)، تمام مراحل از برداشت دانه‌های رسیده تا عصاره‌گیری دقیق با ترازو و دماسنج کنترل می‌شود تا شیرینی طبیعی و عطر واقعی قهوه بدون نیاز به شکر در فنجان بدرخشد.

## محبوب‌ترین نوشیدنی‌های قهوه در کافه‌ها

شناخت تفاوت نوشیدنی‌های منو کمک می‌کند دقیقاً مطابق سلیقه‌تان سفارش دهید:

| نام نوشیدنی | پایه و نسبت تقریبی | پروفایل طعمی و بافت | مناسب برای |
| --- | --- | --- | --- |
| اسپرسو (Espresso) | ۱۸ گرم قهوه ← ۳۶ گرم عصاره | غلیظ، پرعطر، با لایه کرما | علاقه‌مندان به طعم خالص و قوی قهوه |
| آمریکانو (Americano) | دبل اسپرسو + ۱۰۰ تا ۲۰۰ میلی‌لیتر آب داغ | شفاف، متعادل و سبک‌تر از اسپرسو | نوشیدن طولانی‌تر بدون شیر |
| کورتادو (Cortado) | نسبت ۱ به ۱ اسپرسو و شیر گرم | متوازن میان غلظت قهوه و لطافت شیر | دوستداران طعم قهوهٔ غالب با بافت نرم |
| فلت وایت (Flat White) | دبل اسپرسو + میکروفوم مخملی شیر | غنی، خامه‌ای و با حضور قوی قهوه | انتخاب محبوب طرفداران قهوه تخصصی |
| کاپوچینو (Cappuccino) | اسپرسو + شیر بخاردهی‌شده + فوم غلیظ | کلاسیک، متعادل و سبک | صبحانه و عصرانه‌های کلاسیک |
| کافه لاته (Caffe Latte) | اسپرسو + حجم بیشتر شیر گرم و فوم نازک | ملایم، شیری و بسیار خوش‌نوش | علاقه‌مندان به نوشیدنی‌های لطیف یا طعم‌دار با سیروپ |

## قهوه تخصصی (اسپشیالتی) چه تفاوتی با قهوه تجاری دارد؟

قهوهٔ تخصصی به دانه‌های عربیکایی گفته می‌شود که توسط داوران بین‌المللی (Q-Grader) طبق استاندارد انجمن قهوهٔ تخصصی (SCA) **امتیاز بالای ۸۰ از ۱۰۰** دریافت کرده‌اند. این دانه‌ها:

- به‌صورت دست‌چین و فقط از میوه‌های کاملاً رسیده برداشت می‌شوند.
- تاریخ رُست تازه و شفاف دارند (بهترین بازهٔ مصرف معمولاً ۷ تا ۴۵ روز پس از رُست است).
- به‌جای تلخی سوختگی، یادداشت‌های طعمی جذاب مثل شکلات تلخ، فندق، کارامل، مرکبات یا میوه‌های قرمز دارند.

## چطور قهوهٔ مناسب ذائقهٔ خود را انتخاب کنیم؟

1. **اگر طعم شکلاتی، آجیلی و کم‌اسیدیته دوست دارید:** دانه‌های برزیل یا کلمبیا با رُست مدیوم بهترین نقطهٔ شروع هستند.
2. **اگر به دنبال عطر گُلی، میوه‌ای و شادابی طعمی هستید:** دانه‌های اتیوپی یا کنیا در روش‌های دمی مثل V60 شگفت‌زده‌تان می‌کنند.
3. **اگر کافئین بالاتر و تلخی کلاسیک می‌پسندید:** ترکیب‌های عربیکا-روبوستا (مثل ۷۰/۳۰) با بدنهٔ سنگین و کرمای ضخیم انتخاب ایده‌آلی است.

## بهترین زمان نوشیدن قهوه در طول روز

پژوهش‌ها نشان می‌دهد نوشیدن اولین فنجان قهوه حدود **۶۰ تا ۹۰ دقیقه پس از بیداری** (پس از کاهش پیک طبیعی کورتیزول صبحگاهی) بیشترین تمرکز و کمترین افت انرژی عصرگاهی را ایجاد می‌کند. برای حفظ کیفیت خواب شبانه نیز بهتر است آخرین فنجان قهوهٔ کافئین‌دار را حداقل ۶ تا ۸ ساعت پیش از خواب بنوشید.
""",
            blogCategoryId: catGuide.Id,
            coverImageUrl: null,
            coverImageAlt: "راهنمای جامع شناخت قهوه تخصصی و انواع نوشیدنی‌های کافه شوگریستا",
            authorName: "تحریریه شوگریستا",
            tags: ["قهوه", "قهوه تخصصی", "اسپرسو", "لاته", "آمریکانو", "راهنمای قهوه"],
            status: BlogPostStatus.Published,
            publishedAt: now.AddDays(-2),
            isFeatured: true,
            readingTimeMinutes: 5,
            displayOrder: 1,
            metaTitle: "راهنمای جامع قهوه: انواع قهوه، اسپشیالتی و انتخاب بهترین فنجان | شوگریستا",
            metaDescription: "آشنایی کامل با دنیای قهوه؛ تفاوت اسپرسو، آمریکانو، لاته، فلت‌وایت و کاپوچینو، شناخت قهوه تخصصی (اسپشیالتی) و نکات انتخاب بهترین قهوه متناسب با ذائقه شما.",
            focusKeyword: "قهوه",
            faqJson: """
[
  {"question":"تفاوت اصلی لاته و کاپوچینو در چیست؟","answer":"در کاپوچینو حجم شیر کمتر و لایه فوم غلیظ‌تر است بنابراین طعم قهوه قوی‌تر حس می‌شود، اما در کافه لاته حجم شیر بیشتر و فوم نازک‌تر است و طعم ملایم‌تر و شیری‌تری دارد."},
  {"question":"آمریکانو کافئین بیشتری دارد یا اسپرسو؟","answer":"مقدار کافئین آمریکانو و اسپرسو اگر هر دو با یک دبل‌شات اسپرسو تهیه شوند کاملاً برابر است؛ آمریکانو فقط با افزودن آب داغ رقیق‌تر و خوش‌نوش‌تر می‌شود."},
  {"question":"قهوه تازه رُست‌شده تا چه مدت بهترین عطر و طعم را دارد؟","answer":"برای اسپرسو معمولاً از روز ۷ تا ۴۵ پس از تاریخ رُست و برای قهوه‌های دمی از روز ۵ تا ۳۰ پس از رُست در بستهٔ سوپاپ‌دار و دور از نور و رطوبت، بهترین کیفیت را خواهید داشت."}
]
""");

        var post2 = new BlogPost(
            title: "تفاوت قهوه عربیکا و روبوستا: کدام دانه برای شما بهتر است؟",
            slug: "arabica-vs-robusta-coffee",
            excerpt: "چرا قیمت، عطر، کافئین و تلخی قهوه عربیکا و روبوستا این‌قدر با هم فرق دارد؟ مقایسهٔ کامل و علمی دو گونهٔ اصلی قهوه دنیا برای انتخاب هوشمندانه در کافه و خرید دانه.",
            contentMarkdown: """
## دو ستون اصلی دنیای قهوه: عربیکا و روبوستا

بیش از ۹۸ درصد قهوه‌ای که در سراسر جهان تولید و مصرف می‌شود به دو گونهٔ گیاهی تعلق دارد: **عربیکا (Coffea Arabica)** و **روبوستا (Coffea Canephora)**. شناخت تفاوت این دو دانه مهم‌ترین گام برای درک طعم فنجان قهوه و انتخاب درست از منوی کافه یا هنگام خرید قهوه است.

## مقایسه سریع عربیکا و روبوستا

| ویژگی | قهوه عربیکا (Arabica) | قهوه روبوستا (Robusta) |
| --- | --- | --- |
| میزان کافئین | حدود ۱.۲ تا ۱.۵ درصد (ملایم‌تر) | حدود ۲.۲ تا ۲.۷ درصد (تقریباً ۲ برابر) |
| پروفایل طعمی | عطری، شیرین‌تر، میوه‌ای، شکلاتی، اسیدیته دلپذیر | تلخ‌تر، خاکی، چوبی، شکلات تلخ و بدنه سنگین |
| مقدار قند و چربی طبیعی | بسیار بیشتر (عامل شیرینی و عطر پیچیده) | کمتر |
| ارتفاع کشت | ۸۰۰ تا ۲۲۰۰ متر از سطح دریا | ۲۰۰ تا ۸۰۰ متر از سطح دریا |
| کرما در اسپرسو | نازک‌تر و لطیف‌تر | ضخیم، پایدار و فندقی‌رنگ |

## چرا عربیکا انتخاب اول قهوه‌های تخصصی است؟

گیاه عربیکا در ارتفاعات بالاتر و هوای خنک‌تر رشد می‌کند؛ همین رشد آهسته‌تر باعث می‌شود قندها، اسیدهای آلی و ترکیبات معطر بیشتری داخل دانه شکل بگیرد. به همین دلیل در قهوه‌های ۱۰۰ درصد عربیکا (به‌خصوص در دم‌آوری‌های V60 یا اسپرسوی تخصصی) پیچیدگی طعمی فوق‌العاده‌ای حس می‌کنید.

## چه زمانی روبوستا یا ترکیب (Blend) انتخاب هوشمندانه‌تری است؟

روبوستای باکیفیت (Fine Robusta) اصلاً به معنی قهوهٔ بد نیست! اگر:

- به دنبال **انرژی و کافئین بیشتر** در شروع روز هستید،
- عاشق **نوشیدنی‌های شیری** مثل لاته و کاپوچینو هستید و می‌خواهید طعم قهوه داخل شیر گم نشود،
- یا **اسپرسوی کلاسیک ایتالیایی** با کرمای غلیظ و تلخی متعادل می‌پسندید،

ترکیب‌های متعادل مثل **۸۰ درصد عربیکا / ۲۰ درصد روبوستا** یا **۷۰/۳۰** تعادل بی‌نظیری بین عطر، کرما و کافئین ایجاد می‌کنند.
""",
            blogCategoryId: catBeans.Id,
            coverImageUrl: null,
            coverImageAlt: "مقایسه دانه قهوه عربیکا و روبوستا از نظر کافئین، عطر و طعم",
            authorName: "تحریریه شوگریستا",
            tags: ["قهوه عربیکا", "قهوه روبوستا", "کافئین", "خرید قهوه", "دانه قهوه"],
            status: BlogPostStatus.Published,
            publishedAt: now.AddDays(-1),
            isFeatured: false,
            readingTimeMinutes: 4,
            displayOrder: 2,
            metaTitle: "تفاوت قهوه عربیکا و روبوستا: کافئین، طعم و راهنمای انتخاب | شوگریستا",
            metaDescription: "مقایسه دقیق قهوه عربیکا و روبوستا از نظر کافئین، طعم، عطر، کرما و قیمت؛ یاد بگیرید برای اسپرسو، لاته و قهوه‌های دمی کدام دانه بهتر است.",
            focusKeyword: "قهوه عربیکا و روبوستا",
            faqJson: """
[
  {"question":"کدام قهوه کافئین بیشتری دارد؛ عربیکا یا روبوستا؟","answer":"قهوه روبوستا تقریباً دو برابر عربیکا کافئین دارد (حدود ۲.۲ تا ۲.۷ درصد در مقابل ۱.۲ تا ۱.۵ درصد)."},
  {"question":"آیا ۱۰۰ درصد عربیکا همیشه از ترکیب عربیکا و روبوستا بهتر است؟","answer":"بستگی به ذائقه دارد؛ برای عطر بیشتر، شیرینی طبیعی و اسیدیته دلنشین ۱۰۰ درصد عربیکا عالی است، اما برای کرمای غلیظ‌تر، کافئین بالاتر و حس قوی‌تر قهوه در نوشیدنی‌های شیری، ترکیب عربیکا و روبوستا بسیار محبوب است."}
]
""");

        var post3 = new BlogPost(
            title: "راهنمای طلایی دم‌آوری قهوه: نسبت دقیق، دمای آب و ترفندهای باریستا برای اسپرسو، V60 و فرنچ‌پرس",
            slug: "coffee-brewing-ratios-guide",
            excerpt: "راز یک فنجان قهوهٔ بی‌نقص در ترازو و زمان است! در این راهنمای کاربردی نسبت استاندارد قهوه به آب، درجه آسیاب و دمای دقیق دم‌آوری برای محبوب‌ترین روش‌ها را یاد بگیرید.",
            contentMarkdown: """
## چهار قانون طلایی که طعم قهوه شما را متحول می‌کند

حتی بهترین دانهٔ قهوهٔ دنیا اگر با دمای نامناسب یا آسیاب اشتباه دم شود، یا بیش‌ازحد تلخ و گس (Over-extracted) می‌شود یا ترش و آبکی (Under-extracted). رعایت این چهار اصل نتیجه را تضمینی می‌کند:

1. **آب تصفیه‌شده و متعادل:** بیش از ۹۸ درصد یک فنجان قهوهٔ دمی از آب تشکیل شده است؛ آب با سختی مناسب (TDS حدود ۷۰ تا ۱۵۰) طعم قهوه را شفاف نگه می‌دارد.
2. **آسیاب تازه درست پیش از دم‌آوری:** قهوهٔ آسیاب‌شده طی چند دقیقه بخش بزرگی از عطر خود را از دست می‌دهد.
3. **استفاده از ترازو به‌جای قاشق:** اندازه‌گیری دقیق گرم قهوه و گرم آب، ثبات طعمی واقعی ایجاد می‌کند.
4. **کنترل دمای آب:** هرگز آب جوش ۱۰۰ درجه را مستقیم روی پودر قهوه نریزید؛ بسته به رُست، دمای **۹۰ تا ۹۴ درجه سانتی‌گراد** ایده‌آل است.

## جدول نسبت‌های استاندارد دم‌آوری (Brew Ratios)

| روش دم‌آوری | نسبت قهوه به آب | درجه آسیاب | دمای آب | زمان عصاره‌گیری |
| --- | --- | --- | --- | --- |
| اسپرسو (Espresso) | ۱ به ۲ (۱۸ گرم ← ۳۶ گرم) | بسیار ریز (Fine) | ۹۲ تا ۹۴ درجه | ۲۵ تا ۳۲ ثانیه |
| وی‌سیکستی (V60) | ۱ به ۱۶ (۱۵ گرم ← ۲۴۰ گرم) | متوسط رو به ریز | ۹۲ تا ۹۴ درجه | ۲:۳۰ تا ۳:۰۰ دقیقه |
| فرنچ‌پرس (French Press) | ۱ به ۱۵ (۲۰ گرم ← ۳۰۰ گرم) | درشت (Coarse) | ۹۳ درجه | ۴ دقیقه |
| موکاپات (Moka Pot) | سبد پر و هم‌سطح بدون تمپ | ریز‌تر از متوسط | آب گرم در مخزن | حدود ۲ تا ۳ دقیقه |
| کلدبرو (Cold Brew) | ۱ به ۸ تا ۱ به ۱۰ | بسیار درشت | آب سرد یا دمای اتاق | ۱۲ تا ۱۸ ساعت |

## رسپی سریع V60 به سبک باریستاهای شوگریستا

- **مقدار قهوه:** ۱۵ گرم قهوه عربیکا با آسیاب متوسط رو به ریز
- **مقدار آب:** ۲۴۰ میلی‌لیتر با دمای ۹۳ درجه سانتی‌گراد
- **مرحله ۱ (بلومینگ — ۰:۰۰ تا ۰:۴۵):** فیلتر کاغذی را با آب داغ خیس کنید و آب را دور بریزید. پودر قهوه را بریزید و ۴۵ گرم آب به‌صورت دورانی اضافه کنید تا گاز CO2 خارج شود.
- **مرحله ۲ (۰:۴۵ تا ۱:۳۰):** به‌آرامی تا ۱۴۰ گرم آب را در مرکز و به‌صورت مارپیچی اضافه کنید.
- **مرحله ۳ (۱:۳۰ تا ۲:۳۰):** باقی آب را تا ۲۴۰ گرم اضافه کنید و اجازه دهید عصاره‌گیری تا دقیقه ۲:۴۵ کامل شود. نوش جان!
""",
            blogCategoryId: catBrewing.Id,
            coverImageUrl: null,
            coverImageAlt: "جدول نسبت دم‌آوری قهوه اسپرسو، V60 و فرنچ‌پرس با دمای استاندارد",
            authorName: "تحریریه شوگریستا",
            tags: ["دم‌آوری قهوه", "اسپرسو", "V60", "فرنچ پرس", "نسبت قهوه به آب"],
            status: BlogPostStatus.Published,
            publishedAt: now.AddHours(-6),
            isFeatured: false,
            readingTimeMinutes: 5,
            displayOrder: 3,
            metaTitle: "آموزش دم‌آوری قهوه: نسبت دقیق اسپرسو، V60، فرنچ‌پرس و موکاپات | شوگریستا",
            metaDescription: "جدول کامل نسبت آب به قهوه، درجه آسیاب، دمای مناسب و زمان عصاره‌گیری اسپرسو، V60، فرنچ‌پرس، موکاپات و کلدبرو به سبک باریستا.",
            focusKeyword: "دم‌آوری قهوه",
            faqJson: """
[
  {"question":"اگر قهوه بیش از حد تلخ شد چه تغییری باید داد؟","answer":"تلخی زیاد معمولاً نشانه عصاره‌گیری بیش‌ازحد است؛ درجه آسیاب را کمی درشت‌تر کنید، زمان دم‌آوری را کوتاه‌تر کنید یا دمای آب را ۲ تا ۳ درجه کاهش دهید."},
  {"question":"بهترین دمای آب برای دم‌آوری قهوه چقدر است؟","answer":"برای اغلب قهوه‌های رُست مدیوم و لایت دمای ۹۲ تا ۹۴ درجه و برای قهوه‌های رُست دارک دمای ۸۸ تا ۹۰ درجه سانتی‌گراد بهترین نتیجه را می‌دهد."}
]
""");

        _dbContext.BlogPosts.AddRange(post1, post2, post3);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
