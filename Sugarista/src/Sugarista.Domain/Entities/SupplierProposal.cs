using Sugarista.Domain.Common;

namespace Sugarista.Domain.Entities;

public enum SupplierProposalStatus
{
    New = 0,
    Reviewing = 1,
    SampleRequested = 2,
    Shortlisted = 3,
    Converted = 4,
    Rejected = 5
}

/// <summary>
/// Prospective supplier pitch &amp; product presentation submitted via the public
/// storefront form. Kept completely separate from active <see cref="Supplier"/>
/// records until the cafe explicitly converts a proposal into an active supplier.
/// </summary>
public class SupplierProposal : BaseAuditableEntity
{
    public string TrackingCode { get; set; } = string.Empty;

    public string CompanyOrBrandName { get; set; } = string.Empty;

    public string ContactName { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public string? SecondaryPhone { get; set; }

    public string? Email { get; set; }

    public string? City { get; set; }

    public string? WebsiteOrInstagram { get; set; }

    public string ProductCategory { get; set; } = string.Empty;

    public string ProductTitle { get; set; } = string.Empty;

    public string ProductPresentation { get; set; } = string.Empty;

    public string? PriceRangeOrUnitPrice { get; set; }

    public string? MinimumOrderQuantity { get; set; }

    public string? DeliveryTerms { get; set; }

    public bool SampleAvailable { get; set; }

    public string? CatalogOrSampleLink { get; set; }

    public SupplierProposalStatus Status { get; set; } = SupplierProposalStatus.New;

    public int? Rating { get; set; }

    public string? AdminNotes { get; set; }

    public Guid? ConvertedSupplierId { get; set; }

    public DateTimeOffset? ConvertedAtUtc { get; set; }
}
