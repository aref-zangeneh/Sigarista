using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddContentPlanningModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PhoneNumber",
                table: "AdminUsers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ContentActivityLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityType = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityTitle = table.Column<string>(type: "character varying(220)", maxLength: 220, nullable: false),
                    Action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    FieldName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    OldValue = table.Column<string>(type: "text", nullable: true),
                    NewValue = table.Column<string>(type: "text", nullable: true),
                    Note = table.Column<string>(type: "text", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentActivityLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentModuleSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    SmsRemindersEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DefaultCalendarType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DefaultSendTime = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    DefaultLeadDaysJson = table.Column<string>(type: "text", nullable: false),
                    DefaultRecipientUserIdsJson = table.Column<string>(type: "text", nullable: false),
                    DefaultCustomPhonesJson = table.Column<string>(type: "text", nullable: false),
                    DefaultSmsTemplateId = table.Column<Guid>(type: "uuid", nullable: true),
                    MaxRetryCount = table.Column<int>(type: "integer", nullable: false),
                    RetryDelayMinutes = table.Column<int>(type: "integer", nullable: false),
                    TaskRemindersEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    InternalNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    RestrictUsersToAssignedOnly = table.Column<bool>(type: "boolean", nullable: false),
                    DefaultCalendarView = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CampaignTypesJson = table.Column<string>(type: "text", nullable: false),
                    WorkflowStatusesJson = table.Column<string>(type: "text", nullable: false),
                    RequireApprovalBeforeSchedule = table.Column<bool>(type: "boolean", nullable: false),
                    BlockDeleteLinkedOccasion = table.Column<bool>(type: "boolean", nullable: false),
                    WorkerBatchSize = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentModuleSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentSmsTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentSmsTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentTypeDefinitions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DefaultPlatform = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ColorHex = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    IsSystem = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentTypeDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OccasionCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ColorHex = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    IconKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    IsSystem = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OccasionCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentReminderRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ScopeType = table.Column<int>(type: "integer", nullable: false),
                    OccasionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                    TaskId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContentPlanItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    DaysBefore = table.Column<int>(type: "integer", nullable: false),
                    SendTimeLocal = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    RecipientUserIdsJson = table.Column<string>(type: "text", nullable: false),
                    CustomPhoneNumbersJson = table.Column<string>(type: "text", nullable: false),
                    IncludeOwner = table.Column<bool>(type: "boolean", nullable: false),
                    IncludeCoOwners = table.Column<bool>(type: "boolean", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: true),
                    RepeatIfIncomplete = table.Column<bool>(type: "boolean", nullable: false),
                    RepeatIntervalHours = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentReminderRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentReminderRules_ContentSmsTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "ContentSmsTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Occasions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    InternalNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartDateUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndDateUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CalendarSource = table.Column<int>(type: "integer", nullable: false),
                    JalaliMonth = table.Column<int>(type: "integer", nullable: true),
                    JalaliDay = table.Column<int>(type: "integer", nullable: true),
                    IsRecurringYearly = table.Column<bool>(type: "boolean", nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    PrepLeadDays = table.Column<int>(type: "integer", nullable: false),
                    PosterUrl = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    PrimaryOwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CoOwnerIdsJson = table.Column<string>(type: "text", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                    DedupeKey = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Occasions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Occasions_OccasionCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "OccasionCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContentScheduledReminders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetEntityType = table.Column<int>(type: "integer", nullable: false),
                    TargetEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetTitle = table.Column<string>(type: "character varying(220)", maxLength: 220, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    RecipientPhone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecipientUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecipientName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    RenderedMessage = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: false),
                    ScheduledForUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RetryCount = table.Column<int>(type: "integer", nullable: false),
                    NextRetryAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LockedUntilUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SentAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ProviderMessageId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    SmsMessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentScheduledReminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentScheduledReminders_ContentReminderRules_RuleId",
                        column: x => x.RuleId,
                        principalTable: "ContentReminderRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "MarketingCampaigns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2500)", maxLength: 2500, nullable: true),
                    CampaignType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Goal = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OccasionId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartDateUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndDateUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PlannedBudget = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    MemberIdsJson = table.Column<string>(type: "text", nullable: false),
                    AttachmentsJson = table.Column<string>(type: "text", nullable: false),
                    ResultsSummary = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketingCampaigns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MarketingCampaigns_Occasions_OccasionId",
                        column: x => x.OccasionId,
                        principalTable: "Occasions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ContentPlanItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(220)", maxLength: 220, nullable: false),
                    OccasionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContentTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Platform = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Brief = table.Column<string>(type: "text", nullable: true),
                    InitialIdea = table.Column<string>(type: "text", nullable: true),
                    DraftCopy = table.Column<string>(type: "text", nullable: true),
                    CreatorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ApproverUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductionStartUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DueDateUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PublishAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PublishedUrl = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    AttachmentsJson = table.Column<string>(type: "text", nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RevisionNote = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: true),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentPlanItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentPlanItems_ContentTypeDefinitions_ContentTypeId",
                        column: x => x.ContentTypeId,
                        principalTable: "ContentTypeDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ContentPlanItems_MarketingCampaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "MarketingCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ContentPlanItems_Occasions_OccasionId",
                        column: x => x.OccasionId,
                        principalTable: "Occasions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ContentTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(220)", maxLength: 220, nullable: false),
                    Description = table.Column<string>(type: "character varying(2500)", maxLength: 2500, nullable: true),
                    OccasionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContentPlanItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    ParentTaskId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssigneeUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CollaboratorIdsJson = table.Column<string>(type: "text", nullable: false),
                    DependencyTaskIdsJson = table.Column<string>(type: "text", nullable: false),
                    StartDateUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DueDateUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ProgressPercent = table.Column<int>(type: "integer", nullable: false),
                    AttachmentsJson = table.Column<string>(type: "text", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentTasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentTasks_ContentPlanItems_ContentPlanItemId",
                        column: x => x.ContentPlanItemId,
                        principalTable: "ContentPlanItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ContentTasks_ContentTasks_ParentTaskId",
                        column: x => x.ParentTaskId,
                        principalTable: "ContentTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ContentTasks_MarketingCampaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "MarketingCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ContentTasks_Occasions_OccasionId",
                        column: x => x.OccasionId,
                        principalTable: "Occasions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContentActivityLogs_CreatedAt",
                table: "ContentActivityLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ContentActivityLogs_EntityType_EntityId_CreatedAt",
                table: "ContentActivityLogs",
                columns: new[] { "EntityType", "EntityId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentPlanItems_ApproverUserId",
                table: "ContentPlanItems",
                column: "ApproverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentPlanItems_CampaignId",
                table: "ContentPlanItems",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentPlanItems_ContentTypeId",
                table: "ContentPlanItems",
                column: "ContentTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentPlanItems_CreatorUserId",
                table: "ContentPlanItems",
                column: "CreatorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentPlanItems_OccasionId",
                table: "ContentPlanItems",
                column: "OccasionId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentPlanItems_Status_PublishAtUtc",
                table: "ContentPlanItems",
                columns: new[] { "Status", "PublishAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentReminderRules_CampaignId",
                table: "ContentReminderRules",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentReminderRules_CategoryId",
                table: "ContentReminderRules",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentReminderRules_OccasionId",
                table: "ContentReminderRules",
                column: "OccasionId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentReminderRules_ScopeType_IsActive",
                table: "ContentReminderRules",
                columns: new[] { "ScopeType", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentReminderRules_TemplateId",
                table: "ContentReminderRules",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentScheduledReminders_IdempotencyKey",
                table: "ContentScheduledReminders",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContentScheduledReminders_RuleId",
                table: "ContentScheduledReminders",
                column: "RuleId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentScheduledReminders_Status_ScheduledForUtc_NextRetryA~",
                table: "ContentScheduledReminders",
                columns: new[] { "Status", "ScheduledForUtc", "NextRetryAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentScheduledReminders_TargetEntityType_TargetEntityId",
                table: "ContentScheduledReminders",
                columns: new[] { "TargetEntityType", "TargetEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentSmsTemplates_Code",
                table: "ContentSmsTemplates",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContentTasks_AssigneeUserId_Status_DueDateUtc",
                table: "ContentTasks",
                columns: new[] { "AssigneeUserId", "Status", "DueDateUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentTasks_CampaignId",
                table: "ContentTasks",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentTasks_ContentPlanItemId",
                table: "ContentTasks",
                column: "ContentPlanItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentTasks_OccasionId",
                table: "ContentTasks",
                column: "OccasionId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentTasks_ParentTaskId",
                table: "ContentTasks",
                column: "ParentTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentTasks_Status_DueDateUtc",
                table: "ContentTasks",
                columns: new[] { "Status", "DueDateUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentTypeDefinitions_Slug",
                table: "ContentTypeDefinitions",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MarketingCampaigns_OccasionId",
                table: "MarketingCampaigns",
                column: "OccasionId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketingCampaigns_OwnerId",
                table: "MarketingCampaigns",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketingCampaigns_Status_StartDateUtc",
                table: "MarketingCampaigns",
                columns: new[] { "Status", "StartDateUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OccasionCategories_Slug",
                table: "OccasionCategories",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Occasions_CategoryId",
                table: "Occasions",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Occasions_DedupeKey",
                table: "Occasions",
                column: "DedupeKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Occasions_PrimaryOwnerId",
                table: "Occasions",
                column: "PrimaryOwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_Occasions_StartDateUtc_IsActive",
                table: "Occasions",
                columns: new[] { "StartDateUtc", "IsActive" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContentActivityLogs");

            migrationBuilder.DropTable(
                name: "ContentModuleSettings");

            migrationBuilder.DropTable(
                name: "ContentScheduledReminders");

            migrationBuilder.DropTable(
                name: "ContentTasks");

            migrationBuilder.DropTable(
                name: "ContentReminderRules");

            migrationBuilder.DropTable(
                name: "ContentPlanItems");

            migrationBuilder.DropTable(
                name: "ContentSmsTemplates");

            migrationBuilder.DropTable(
                name: "ContentTypeDefinitions");

            migrationBuilder.DropTable(
                name: "MarketingCampaigns");

            migrationBuilder.DropTable(
                name: "Occasions");

            migrationBuilder.DropTable(
                name: "OccasionCategories");

            migrationBuilder.DropColumn(
                name: "PhoneNumber",
                table: "AdminUsers");
        }
    }
}
