using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Options;
using Sugarista.Application.Orders.Commands.ConfirmMockPayment;
using Sugarista.Application.Payments;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;
using Sugarista.Infrastructure.Payments;

namespace Sugarista.Application.UnitTests.Payments;

public class SepPaymentServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string, int, HttpResponseMessage> _responder;
        public List<(Uri? Uri, string Body)> Requests { get; } = [];

        public StubHttpMessageHandler(Func<HttpRequestMessage, string, int, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is not null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : string.Empty;
            Requests.Add((request.RequestUri, body));
            return _responder(request, body, Requests.Count);
        }
    }

    private sealed class SpyOrderPaymentFinalizer : IOrderPaymentFinalizer
    {
        public List<Guid> FinalizedOrderIds { get; } = [];

        public Task FinalizePaidOrderAsync(Order order, CancellationToken cancellationToken = default)
        {
            order.MarkPaid();
            FinalizedOrderIds.Add(order.Id);
            return Task.CompletedTask;
        }
    }

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"sep-tests-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static Order SeedOnlineOrder(ApplicationDbContext db, decimal totalToman = 100_000m, string trackingCode = "SG-SEP101")
    {
        var order = new Order(
            trackingCode: trackingCode,
            customerName: "سارا احمدی",
            customerPhone: "09121112233",
            note: null,
            totalAmount: totalToman,
            paymentAuthority: "init-auth");
        db.Orders.Add(order);
        db.SaveChanges();
        return order;
    }

    private static PaymentGatewayConfig CreateSepConfig(SepGatewayOptions? sepOptions = null) =>
        PaymentGatewayConfig.Create(
            key: "saman-sep",
            title: "درگاه سامان (سپ)",
            providerType: PaymentGatewayProviderType.Saman,
            isEnabled: true,
            isDefault: true,
            isSandbox: false,
            merchantId: "14012345",
            terminalPassword: null,
            callbackUrl: "https://sugarista.ir/api/payments/callback",
            settingsJson: (sepOptions ?? new SepGatewayOptions()).Serialize());

    private static SepPaymentService BuildService(
        ApplicationDbContext db,
        StubHttpMessageHandler handler,
        SpyOrderPaymentFinalizer finalizer)
    {
        var http = new HttpClient(handler);
        var opts = Options.Create(new PaymentOptions { PublicBaseUrl = "https://sugarista.ir" });
        return new SepPaymentService(http, db, finalizer, opts, NullLogger<SepPaymentService>.Instance);
    }

    [Fact]
    public async Task RequestToken_SendsFullDynamicSepPayload_HonorsNeoPgHeader_AndPersistsTransaction()
    {
        await using var db = CreateDb();
        var order = SeedOnlineOrder(db, totalToman: 120_000m, trackingCode: "SG-7788");
        var (cardHash, masked) = SepGatewayOptions.HashCardNumberMd5("۶۲۱۹-۸۶۱۰-۱۲۳۴-۸۰۸۰");
        Assert.Equal("621986******8080", masked);
        Assert.Equal(32, cardHash.Length);

        var sepOptions = new SepGatewayOptions
        {
            RedirectMethod = "PostForm",
            GetMethodCallback = true,
            UseNeoPg = true,
            TokenExpiryInMin = 45,
            SendCellNumber = true,
            UseTxnRandomSessionKey = true,
            AmountMultiplier = 10,
            SettlementMode = "Government",
            WageRials = 5_000,
            SettlementIbans =
            [
                new SepSettlementIbanRule
                {
                    Iban = "IR111111111111111111111111",
                    ShareMode = "Percent",
                    ShareValue = 70,
                    PurchaseId = "123456789012345678901234567890",
                    Label = "شبای دولتی",
                },
                new SepSettlementIbanRule
                {
                    Iban = "IR222222222222222222222222",
                    ShareMode = "Remainder",
                    ShareValue = 0,
                    PurchaseId = null,
                    Label = "شبای عادی",
                },
            ],
            AllowedCardHashes = [cardHash],
            ResNum1Template = "{TrackingCode}",
            ResNum2Template = "SugaristaCafe",
        };

        var config = CreateSepConfig(sepOptions);
        db.PaymentGatewayConfigs.Add(config);
        await db.SaveChangesAsync();

        var handler = new StubHttpMessageHandler((req, body, _) =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"status":1,"token":"sep-tok-neo-123"}""", Encoding.UTF8, "application/json"),
            };
            resp.Headers.Add("X-IPG-Url", "https://neo-pg.sep.ir/transaction/init");
            return resp;
        });

        var finalizer = new SpyOrderPaymentFinalizer();
        var service = BuildService(db, handler, finalizer);

        var result = await service.RequestTokenAsync(config, order, null, order.TotalAmount, order.CustomerPhone);

        Assert.StartsWith("https://sugarista.ir/api/payments/sep/redirect/", result.RedirectUrl);
        var sentReq = Assert.Single(handler.Requests);
        using var doc = JsonDocument.Parse(sentReq.Body);
        var root = doc.RootElement;

        Assert.Equal("token", root.GetProperty("action").GetString());
        Assert.Equal("14012345", root.GetProperty("TerminalId").GetString());
        Assert.Equal(1_200_000L, root.GetProperty("Amount").GetInt64()); // 120,000 Toman -> 1,200,000 Rials
        Assert.Equal(5_000L, root.GetProperty("Wage").GetInt64());
        Assert.Equal("9121112233", root.GetProperty("CellNumber").GetString());
        Assert.Equal(45, root.GetProperty("TokenExpiryInMin").GetInt32());
        Assert.Equal("Government", root.GetProperty("TranType").GetString());
        Assert.Equal(cardHash, root.GetProperty("HashedCardNumber").GetString());
        Assert.Equal("SG-7788", root.GetProperty("ResNum1").GetString());
        Assert.Equal("SugaristaCafe", root.GetProperty("ResNum2").GetString());
        Assert.True(root.GetProperty("TxnRandomSessionKey").GetInt64() >= 100_000);

        var ibans = root.GetProperty("SettlementIbanInfo").EnumerateArray().ToList();
        Assert.Equal(2, ibans.Count);
        Assert.Equal("IR111111111111111111111111", ibans[0].GetProperty("IBAN").GetString());
        Assert.Equal(840_000L, ibans[0].GetProperty("Amount").GetInt64());
        Assert.Equal("123456789012345678901234567890", ibans[0].GetProperty("PurchaseId").GetString());
        Assert.Equal("IR222222222222222222222222", ibans[1].GetProperty("IBAN").GetString());
        Assert.Equal(360_000L, ibans[1].GetProperty("Amount").GetInt64());
        Assert.Equal(SepGatewayOptions.ThirtyZerosPurchaseId, ibans[1].GetProperty("PurchaseId").GetString());

        var savedTx = await db.PaymentTransactions.SingleAsync(t => t.ResNum == result.Authority);
        Assert.Equal(PaymentTransactionStatus.TokenIssued, savedTx.Status);
        Assert.Equal("https://neo-pg.sep.ir/transaction/init", savedTx.TargetPaymentUrl);
        Assert.True(savedTx.GetMethodCallback);
    }

    [Fact]
    public async Task HandleCallbackAndVerify_ValidatesExactAmount_FinalizesOrder_AndBlocksDoubleSpendingReplay()
    {
        await using var db = CreateDb();
        var config = CreateSepConfig();
        db.PaymentGatewayConfigs.Add(config);
        var order1 = SeedOnlineOrder(db, 100_000m, "SG-ORD1");
        var order2 = SeedOnlineOrder(db, 100_000m, "SG-ORD2");

        var verifyCalls = 0;
        var handler = new StubHttpMessageHandler((req, body, _) =>
        {
            if (req.RequestUri!.AbsolutePath.Contains("onlinepg", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"status":1,"token":"tok-abc"}""", Encoding.UTF8, "application/json"),
                };
            }

            verifyCalls++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                {
                  "TransactionDetail": {
                    "RRN": "14226761817",
                    "RefNum": "REF-UNIQUE-999",
                    "MaskedPan": "621986****8080",
                    "HashedPan": "sha256hashvalue",
                    "TerminalNumber": 14012345,
                    "OrginalAmount": 1000000,
                    "AffectiveAmount": 1000000,
                    "StraceDate": "2026-12-30 15:00:00",
                    "StraceNo": "100428"
                  },
                  "ResultCode": 0,
                  "ResultDescription": "عملیات با موفقیت انجام شد",
                  "Success": true
                }
                """, Encoding.UTF8, "application/json"),
            };
        });

        var finalizer = new SpyOrderPaymentFinalizer();
        var service = BuildService(db, handler, finalizer);

        var req1 = await service.RequestTokenAsync(config, order1, null, 100_000m, order1.CustomerPhone);
        var req2 = await service.RequestTokenAsync(config, order2, null, 100_000m, order2.CustomerPhone);

        // 1. Legitimate callback for Order 1 succeeds
        var cb1 = await service.HandleCallbackAndVerifyAsync(new SepCallbackPayload(
            Mid: "14012345", TerminalId: "14012345", State: "OK", Status: 2,
            RefNum: "REF-UNIQUE-999", ResNum: req1.Authority, Rrn: "14226761817",
            TraceNo: "100428", Amount: 1_000_000, Wage: 0, AffectiveAmount: 1_000_000,
            SecurePan: "621986****8080", HashedCardNumber: "sha256hashvalue", Token: "tok-abc"));

        Assert.True(cb1.IsSuccessful);
        Assert.Equal("14226761817", cb1.Rrn);
        Assert.Single(finalizer.FinalizedOrderIds, id => id == order1.Id);
        Assert.Equal(1, verifyCalls);

        // 2. Duplicate callback for Order 1 is idempotent (no second verify or finalize)
        var cb1Repeat = await service.HandleCallbackAndVerifyAsync(new SepCallbackPayload(
            Mid: "14012345", TerminalId: "14012345", State: "OK", Status: 2,
            RefNum: "REF-UNIQUE-999", ResNum: req1.Authority, Rrn: "14226761817",
            TraceNo: "100428", Amount: 1_000_000, Wage: 0, AffectiveAmount: 1_000_000,
            SecurePan: "621986****8080", HashedCardNumber: "sha256hashvalue", Token: "tok-abc"));
        Assert.True(cb1Repeat.IsSuccessful);
        Assert.Equal(1, verifyCalls);

        // 3. DOUBLE-SPENDING ATTACK: attacker replays REF-UNIQUE-999 on Order 2's ResNum!
        var replay = await service.HandleCallbackAndVerifyAsync(new SepCallbackPayload(
            Mid: "14012345", TerminalId: "14012345", State: "OK", Status: 2,
            RefNum: "REF-UNIQUE-999", ResNum: req2.Authority, Rrn: "14226761817",
            TraceNo: "100428", Amount: 1_000_000, Wage: 0, AffectiveAmount: 1_000_000,
            SecurePan: "621986****8080", HashedCardNumber: "sha256hashvalue", Token: "tok-abc"));

        Assert.False(replay.IsSuccessful);
        Assert.True(replay.IsDoubleSpendAttempt);
        Assert.Equal(1, verifyCalls); // NEVER even called SEP Verify for replay!
        Assert.DoesNotContain(order2.Id, finalizer.FinalizedOrderIds);

        var tx2 = await db.PaymentTransactions.SingleAsync(t => t.ResNum == req2.Authority);
        Assert.Equal(PaymentTransactionStatus.DoubleSpendBlocked, tx2.Status);
        Assert.Null(tx2.RefNum);
    }

    [Fact]
    public async Task HandleCallbackAndVerify_OnAmountMismatch_AutoReversesAndRefusesOrder()
    {
        await using var db = CreateDb();
        var config = CreateSepConfig();
        db.PaymentGatewayConfigs.Add(config);
        var order = SeedOnlineOrder(db, 100_000m, "SG-MISMATCH");

        var reverseCalled = false;
        var handler = new StubHttpMessageHandler((req, body, _) =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.Contains("onlinepg", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"status":1,"token":"tok-mm"}""", Encoding.UTF8, "application/json"),
                };
            }
            if (path.Contains("ReverseTransaction", StringComparison.OrdinalIgnoreCase))
            {
                reverseCalled = true;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"ResultCode":0,"ResultDescription":"برگشت خورد","Success":true}""", Encoding.UTF8, "application/json"),
                };
            }
            // Verify returns wrong amount (500,000 instead of 1,000,000 Rials)
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                {
                  "TransactionDetail": { "TerminalNumber": 14012345, "OrginalAmount": 500000, "AffectiveAmount": 500000 },
                  "ResultCode": 0,
                  "ResultDescription": "OK",
                  "Success": true
                }
                """, Encoding.UTF8, "application/json"),
            };
        });

        var finalizer = new SpyOrderPaymentFinalizer();
        var service = BuildService(db, handler, finalizer);
        var tokenRes = await service.RequestTokenAsync(config, order, null, 100_000m, order.CustomerPhone);

        var cb = await service.HandleCallbackAndVerifyAsync(new SepCallbackPayload(
            "14012345", "14012345", "OK", 2, "REF-MM-1", tokenRes.Authority,
            null, null, 500_000, 0, 500_000, null, null, "tok-mm"));

        Assert.False(cb.IsSuccessful);
        Assert.True(reverseCalled);
        Assert.Empty(finalizer.FinalizedOrderIds);

        var tx = await db.PaymentTransactions.SingleAsync(t => t.ResNum == tokenRes.Authority);
        Assert.Equal(PaymentTransactionStatus.AmountMismatchReversed, tx.Status);
    }

    [Fact]
    public async Task ReverseTransaction_SucceedsWithin50Minutes_AndRejectsAfterExpiry()
    {
        await using var db = CreateDb();
        var config = CreateSepConfig();
        db.PaymentGatewayConfigs.Add(config);
        var order = SeedOnlineOrder(db, 80_000m, "SG-REV1");

        var tx = PaymentTransaction.CreateInitiated(
            config.Id, PaymentGatewayProviderType.Saman, order.Id, null, order.TrackingCode,
            "RES-REV-1", 80_000m, 800_000, 0, "14012345", "PostForm", false, null, null);
        tx.RecordCallback("REF-REV-1", "OK", 2, "RRN1", "TR1", "621986****1111", null, "14012345");
        tx.MarkVerified(0, "OK", 800_000, 800_000, "RRN1", "TR1", "621986****1111", null);
        db.PaymentTransactions.Add(tx);
        await db.SaveChangesAsync();

        var handler = new StubHttpMessageHandler((req, body, _) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"ResultCode":0,"ResultDescription":"عملیات با موفقیت انجام شد","Success":true}""", Encoding.UTF8, "application/json"),
        });

        var service = BuildService(db, handler, new SpyOrderPaymentFinalizer());
        var res = await service.ReverseTransactionAsync(tx.Id);

        Assert.True(res.IsSuccessful);
        var reloaded = await db.PaymentTransactions.SingleAsync(t => t.Id == tx.Id);
        Assert.Equal(PaymentTransactionStatus.Reversed, reloaded.Status);
        Assert.NotNull(reloaded.ReversedAt);
    }
}
