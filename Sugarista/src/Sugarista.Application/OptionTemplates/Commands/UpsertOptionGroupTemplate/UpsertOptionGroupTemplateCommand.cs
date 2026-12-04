using Microsoft.EntityFrameworkCore;
using Sugarista.Application.MenuItems.OptionGroups;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.OptionTemplates.Commands.UpsertOptionGroupTemplate;

public record UpsertOptionGroupTemplateCommand(
    Guid? Id,
    string? CategoryLabel,
    string PersianName,
    string? EnglishName,
    bool IsRequired,
    string SelectionMode,
    int MinSelections,
    int MaxSelections,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyCollection<MenuItemOptionInput> Options) : IRequest<Guid>;

public class UpsertOptionGroupTemplateCommandHandler
    : IRequestHandler<UpsertOptionGroupTemplateCommand, Guid>
{
    private readonly IApplicationDbContext _dbContext;

    public UpsertOptionGroupTemplateCommandHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Guid> Handle(
        UpsertOptionGroupTemplateCommand request,
        CancellationToken cancellationToken)
    {
        await ValidateAsync(request, cancellationToken);

        OptionGroupTemplate template;

        if (request.Id is { } templateId)
        {
            template = await _dbContext.OptionGroupTemplates
                .Include(t => t.Options)
                .ThenInclude(o => o.Ingredients)
                .FirstOrDefaultAsync(t => t.Id == templateId, cancellationToken)
                ?? throw new DomainException("قالب گروه آپشن یافت نشد.");

            template.Update(
                request.CategoryLabel,
                request.PersianName,
                request.EnglishName,
                request.IsRequired,
                request.SelectionMode,
                request.MinSelections,
                request.MaxSelections,
                request.DisplayOrder,
                request.IsActive);

            foreach (var existingOption in template.Options.ToList())
            {
                if (existingOption.Ingredients.Count > 0)
                {
                    _dbContext.OptionGroupTemplateItemIngredients.RemoveRange(existingOption.Ingredients.ToList());
                }
            }
            if (template.Options.Count > 0)
            {
                _dbContext.OptionGroupTemplateItems.RemoveRange(template.Options.ToList());
                template.Options.Clear();
            }
        }
        else
        {
            template = new OptionGroupTemplate(
                request.CategoryLabel,
                request.PersianName,
                request.EnglishName,
                request.IsRequired,
                request.SelectionMode,
                request.MinSelections,
                request.MaxSelections,
                request.DisplayOrder,
                request.IsActive);

            _dbContext.OptionGroupTemplates.Add(template);
        }

        var isUpdate = request.Id.HasValue;
        var index = 0;
        foreach (var optionInput in request.Options)
        {
            var option = template.AddOption(
                optionInput.PersianName,
                optionInput.EnglishName,
                optionInput.PriceDelta,
                optionInput.IsDefault,
                optionInput.IsActive,
                index);

            // Explicitly register newly instantiated BaseEntity children (which have
            // client-generated Guids) as Added so EF Core never mistakes them for
            // Modified rows when updating an existing tracked template.
            _dbContext.OptionGroupTemplateItems.Add(option);

            foreach (var ingredientRow in optionInput.Ingredients)
            {
                var ingredientEntity = new OptionGroupTemplateItemIngredient(
                    option.Id,
                    ingredientRow.IngredientId,
                    ingredientRow.Quantity);
                option.Ingredients.Add(ingredientEntity);
                _dbContext.OptionGroupTemplateItemIngredients.Add(ingredientEntity);
            }

            index++;
        }

        // Propagate every template update (name, rules, display order, options,
        // prices, active flags, and ingredients) automatically to all menu items
        // already linked to this template.
        if (isUpdate)
        {
            var linkedGroups = await _dbContext.MenuItemOptionGroups
                .Include(g => g.Options)
                .ThenInclude(o => o.Ingredients)
                .Where(g => g.SourceTemplateId == template.Id)
                .ToListAsync(cancellationToken);

            var orderedTemplateOptions = template.Options
                .OrderBy(o => o.DisplayOrder)
                .ToList();

            foreach (var linkedGroup in linkedGroups)
            {
                linkedGroup.Update(
                    template.PersianName,
                    template.EnglishName,
                    template.IsRequired,
                    template.SelectionMode,
                    template.MinSelections,
                    template.MaxSelections,
                    template.DisplayOrder,
                    template.IsActive);

                foreach (var oldOption in linkedGroup.Options.ToList())
                {
                    if (oldOption.Ingredients.Count > 0)
                    {
                        _dbContext.MenuItemOptionIngredients.RemoveRange(oldOption.Ingredients.ToList());
                    }
                }

                if (linkedGroup.Options.Count > 0)
                {
                    _dbContext.MenuItemOptions.RemoveRange(linkedGroup.Options.ToList());
                    linkedGroup.Options.Clear();
                }

                var optOrder = 0;
                foreach (var tplOpt in orderedTemplateOptions)
                {
                    var syncedOption = linkedGroup.AddOption(
                        tplOpt.PersianName,
                        tplOpt.EnglishName,
                        tplOpt.PriceDelta,
                        tplOpt.IsDefault,
                        tplOpt.IsActive,
                        optOrder++);

                    _dbContext.MenuItemOptions.Add(syncedOption);

                    foreach (var tplIng in tplOpt.Ingredients)
                    {
                        var syncedIng = new MenuItemOptionIngredient(
                            syncedOption.Id,
                            tplIng.IngredientId,
                            tplIng.Quantity);
                        syncedOption.Ingredients.Add(syncedIng);
                        _dbContext.MenuItemOptionIngredients.Add(syncedIng);
                    }
                }
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return template.Id;
    }

    private async Task ValidateAsync(
        UpsertOptionGroupTemplateCommand request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.PersianName))
        {
            throw new DomainException("نام قالب گروه آپشن الزامی است.");
        }

        if (request.Options is null || request.Options.Count == 0)
        {
            throw new DomainException("هر قالب گروه آپشن باید حداقل یک گزینه داشته باشد.");
        }

        if (request.IsRequired && request.Options.All(o => !o.IsActive))
        {
            throw new DomainException("قالب اجباری باید حداقل یک گزینهٔ فعال داشته باشد.");
        }

        var ingredientIds = new HashSet<Guid>();

        foreach (var option in request.Options)
        {
            if (string.IsNullOrWhiteSpace(option.PersianName))
            {
                throw new DomainException("نام تمام گزینه‌های قالب الزامی است.");
            }

            if (option.PriceDelta < 0)
            {
                throw new DomainException($"مبلغ افزودهٔ گزینهٔ «{option.PersianName}» نمی‌تواند منفی باشد.");
            }

            foreach (var row in option.Ingredients)
            {
                if (row.IngredientId == Guid.Empty || row.Quantity <= 0)
                {
                    throw new DomainException($"مقدار مصرف مواد اولیهٔ گزینهٔ «{option.PersianName}» نامعتبر است.");
                }

                ingredientIds.Add(row.IngredientId);
            }
        }

        if (ingredientIds.Count > 0)
        {
            var found = await _dbContext.Ingredients
                .AsNoTracking()
                .Where(i => ingredientIds.Contains(i.Id))
                .Select(i => i.Id)
                .ToListAsync(cancellationToken);

            if (found.Count != ingredientIds.Count)
            {
                throw new DomainException("یکی از مواد اولیهٔ انتخاب‌شده یافت نشد.");
            }
        }
    }
}
