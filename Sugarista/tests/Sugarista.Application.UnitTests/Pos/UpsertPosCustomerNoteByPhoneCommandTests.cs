using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sugarista.Application.Pos.Commands.UpdatePosCustomerNote;
using Sugarista.Application.Pos.Queries.GetPosCustomerByPhone;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.Pos;

public class UpsertPosCustomerNoteByPhoneCommandTests
{
    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"pos-cust-note-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task Handle_FirstTimeUnregisteredCustomer_RegistersCustomerAndPersistsAlertNote()
    {
        await using var db = CreateDb();
        var handler = new UpsertPosCustomerNoteByPhoneCommandHandler(db);

        var result = await handler.Handle(
            new UpsertPosCustomerNoteByPhoneCommand(
                CustomerPhone: "۰۹۱۲۳۴۵۶۷۸۹",
                CustomerName: "سارا محمدی",
                Note: "حساسیت به شیر لبنی — فقط شیر بادام"),
            CancellationToken.None);

        Assert.True(result.CreatedNewCustomer);
        Assert.NotNull(result.CustomerId);
        Assert.Equal("09123456789", result.NormalizedPhone);
        Assert.Equal("سارا محمدی", result.PersianName);
        Assert.Equal("حساسیت به شیر لبنی — فقط شیر بادام", result.Note);

        // Verify subsequent POS phone lookup sees the customer and their alert note
        var lookupHandler = new GetPosCustomerByPhoneQueryHandler(db);
        var lookup = await lookupHandler.Handle(new GetPosCustomerByPhoneQuery("09123456789"), CancellationToken.None);

        Assert.True(lookup.Exists);
        Assert.Equal(result.CustomerId, lookup.CustomerId);
        Assert.Equal("حساسیت به شیر لبنی — فقط شیر بادام", lookup.Note);
        Assert.Single(await db.Customers.ToListAsync());
    }

    [Fact]
    public async Task Handle_ExistingCustomerWithAlternatePhoneFormat_UpdatesNoteWithoutDuplicate()
    {
        await using var db = CreateDb();
        var existing = new Customer("علی رضایی", "09129998877", "POS");
        db.Customers.Add(existing);
        await db.SaveChangesAsync();

        var handler = new UpsertPosCustomerNoteByPhoneCommandHandler(db);
        var result = await handler.Handle(
            new UpsertPosCustomerNoteByPhoneCommand(
                CustomerPhone: "+989129998877",
                CustomerName: "علی رضایی",
                Note: "اسپرسو کم‌کافئین می‌خواهد"),
            CancellationToken.None);

        Assert.False(result.CreatedNewCustomer);
        Assert.Equal(existing.Id, result.CustomerId);
        Assert.Equal("اسپرسو کم‌کافئین می‌خواهد", result.Note);
        Assert.Single(await db.Customers.ToListAsync());
    }

    [Fact]
    public async Task Handle_UnregisteredCustomerWithBlankNote_DoesNotCreateEmptyCustomerRecord()
    {
        await using var db = CreateDb();
        var handler = new UpsertPosCustomerNoteByPhoneCommandHandler(db);

        var result = await handler.Handle(
            new UpsertPosCustomerNoteByPhoneCommand(
                CustomerPhone: "09121112233",
                CustomerName: "مشتری جدید",
                Note: "   "),
            CancellationToken.None);

        Assert.False(result.CreatedNewCustomer);
        Assert.Null(result.CustomerId);
        Assert.Null(result.Note);
        Assert.Empty(await db.Customers.ToListAsync());
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("123", false)]
    [InlineData("POS", false)]
    [InlineData("09123456789", true)]
    [InlineData("۰۹۱۲۳۴۵۶۷۸۹", true)]
    public void Validator_ValidatesPhoneNumber(string phone, bool expectedValid)
    {
        var validator = new UpsertPosCustomerNoteByPhoneCommandValidator();
        var result = validator.Validate(new UpsertPosCustomerNoteByPhoneCommand(phone, "تست", "هشدار"));
        Assert.Equal(expectedValid, result.IsValid);
    }
}
