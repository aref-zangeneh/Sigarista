using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class ContentModuleSettingConfiguration : IEntityTypeConfiguration<ContentModuleSetting>
{
    public void Configure(EntityTypeBuilder<ContentModuleSetting> builder)
    {
        builder.ToTable("ContentModuleSettings");
        builder.Property(x => x.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.DefaultCalendarType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.DefaultSendTime).HasMaxLength(8).IsRequired();
        builder.Property(x => x.DefaultCalendarView).HasMaxLength(24).IsRequired();
    }
}

public sealed class OccasionCategoryConfiguration : IEntityTypeConfiguration<OccasionCategory>
{
    public void Configure(EntityTypeBuilder<OccasionCategory> builder)
    {
        builder.ToTable("OccasionCategories");
        builder.Property(x => x.Name).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ColorHex).HasMaxLength(24).IsRequired();
        builder.Property(x => x.IconKey).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Slug).IsUnique();
    }
}

public sealed class ContentTypeDefinitionConfiguration : IEntityTypeConfiguration<ContentTypeDefinition>
{
    public void Configure(EntityTypeBuilder<ContentTypeDefinition> builder)
    {
        builder.ToTable("ContentTypeDefinitions");
        builder.Property(x => x.Name).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(80).IsRequired();
        builder.Property(x => x.DefaultPlatform).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ColorHex).HasMaxLength(24).IsRequired();
        builder.HasIndex(x => x.Slug).IsUnique();
    }
}

public sealed class OccasionConfiguration : IEntityTypeConfiguration<Occasion>
{
    public void Configure(EntityTypeBuilder<Occasion> builder)
    {
        builder.ToTable("Occasions");
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.InternalNotes).HasMaxLength(2000);
        builder.Property(x => x.PosterUrl).HasMaxLength(600);
        builder.Property(x => x.DedupeKey).HasMaxLength(260).IsRequired();

        builder.HasOne(x => x.Category)
            .WithMany(c => c.Occasions)
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.DedupeKey).IsUnique();
        builder.HasIndex(x => new { x.StartDateUtc, x.IsActive });
        builder.HasIndex(x => x.CategoryId);
        builder.HasIndex(x => x.PrimaryOwnerId);
    }
}

public sealed class MarketingCampaignConfiguration : IEntityTypeConfiguration<MarketingCampaign>
{
    public void Configure(EntityTypeBuilder<MarketingCampaign> builder)
    {
        builder.ToTable("MarketingCampaigns");
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(2500);
        builder.Property(x => x.CampaignType).HasMaxLength(100);
        builder.Property(x => x.Goal).HasMaxLength(1000);
        builder.Property(x => x.PlannedBudget).HasPrecision(18, 2);

        builder.HasOne(x => x.Occasion)
            .WithMany()
            .HasForeignKey(x => x.OccasionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.Status, x.StartDateUtc });
        builder.HasIndex(x => x.OwnerId);
    }
}

public sealed class ContentPlanItemConfiguration : IEntityTypeConfiguration<ContentPlanItem>
{
    public void Configure(EntityTypeBuilder<ContentPlanItem> builder)
    {
        builder.ToTable("ContentPlanItems");
        builder.Property(x => x.Title).HasMaxLength(220).IsRequired();
        builder.Property(x => x.Platform).HasMaxLength(80).IsRequired();
        builder.Property(x => x.PublishedUrl).HasMaxLength(600);
        builder.Property(x => x.RevisionNote).HasMaxLength(1500);

        builder.HasOne(x => x.Occasion)
            .WithMany(o => o.ContentItems)
            .HasForeignKey(x => x.OccasionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.Campaign)
            .WithMany(c => c.ContentItems)
            .HasForeignKey(x => x.CampaignId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.ContentType)
            .WithMany()
            .HasForeignKey(x => x.ContentTypeId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.Status, x.PublishAtUtc });
        builder.HasIndex(x => x.CreatorUserId);
        builder.HasIndex(x => x.ApproverUserId);
        builder.HasIndex(x => x.OccasionId);
        builder.HasIndex(x => x.CampaignId);
    }
}

public sealed class ContentTaskConfiguration : IEntityTypeConfiguration<ContentTask>
{
    public void Configure(EntityTypeBuilder<ContentTask> builder)
    {
        builder.ToTable("ContentTasks");
        builder.Property(x => x.Title).HasMaxLength(220).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(2500);
        builder.Property(x => x.Notes).HasMaxLength(2000);

        builder.HasOne(x => x.Occasion)
            .WithMany(o => o.Tasks)
            .HasForeignKey(x => x.OccasionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.Campaign)
            .WithMany(c => c.Tasks)
            .HasForeignKey(x => x.CampaignId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.ContentPlanItem)
            .WithMany(c => c.Tasks)
            .HasForeignKey(x => x.ContentPlanItemId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.ParentTask)
            .WithMany(t => t.Subtasks)
            .HasForeignKey(x => x.ParentTaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.AssigneeUserId, x.Status, x.DueDateUtc });
        builder.HasIndex(x => new { x.Status, x.DueDateUtc });
        builder.HasIndex(x => x.OccasionId);
        builder.HasIndex(x => x.CampaignId);
    }
}

public sealed class ContentSmsTemplateConfiguration : IEntityTypeConfiguration<ContentSmsTemplate>
{
    public void Configure(EntityTypeBuilder<ContentSmsTemplate> builder)
    {
        builder.ToTable("ContentSmsTemplates");
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Code).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Body).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(60).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class ContentReminderRuleConfiguration : IEntityTypeConfiguration<ContentReminderRule>
{
    public void Configure(EntityTypeBuilder<ContentReminderRule> builder)
    {
        builder.ToTable("ContentReminderRules");
        builder.Property(x => x.Name).HasMaxLength(160).IsRequired();
        builder.Property(x => x.SendTimeLocal).HasMaxLength(8).IsRequired();

        builder.HasOne(x => x.Template)
            .WithMany()
            .HasForeignKey(x => x.TemplateId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.ScopeType, x.IsActive });
        builder.HasIndex(x => x.OccasionId);
        builder.HasIndex(x => x.CategoryId);
        builder.HasIndex(x => x.CampaignId);
    }
}

public sealed class ContentScheduledReminderConfiguration : IEntityTypeConfiguration<ContentScheduledReminder>
{
    public void Configure(EntityTypeBuilder<ContentScheduledReminder> builder)
    {
        builder.ToTable("ContentScheduledReminders");
        builder.Property(x => x.TargetTitle).HasMaxLength(220).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(260).IsRequired();
        builder.Property(x => x.RecipientPhone).HasMaxLength(32).IsRequired();
        builder.Property(x => x.RecipientName).HasMaxLength(150);
        builder.Property(x => x.RenderedMessage).HasMaxLength(1200).IsRequired();
        builder.Property(x => x.ProviderMessageId).HasMaxLength(120);
        builder.Property(x => x.LastError).HasMaxLength(1000);

        builder.HasOne(x => x.Rule)
            .WithMany()
            .HasForeignKey(x => x.RuleId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => new { x.Status, x.ScheduledForUtc, x.NextRetryAtUtc });
        builder.HasIndex(x => new { x.TargetEntityType, x.TargetEntityId });
    }
}

public sealed class ContentActivityLogConfiguration : IEntityTypeConfiguration<ContentActivityLog>
{
    public void Configure(EntityTypeBuilder<ContentActivityLog> builder)
    {
        builder.ToTable("ContentActivityLogs");
        builder.Property(x => x.EntityType).HasMaxLength(60).IsRequired();
        builder.Property(x => x.EntityTitle).HasMaxLength(220).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(80).IsRequired();
        builder.Property(x => x.FieldName).HasMaxLength(80);
        builder.Property(x => x.ActorName).HasMaxLength(150).IsRequired();
        builder.HasIndex(x => new { x.EntityType, x.EntityId, x.CreatedAt });
        builder.HasIndex(x => x.CreatedAt);
    }
}
