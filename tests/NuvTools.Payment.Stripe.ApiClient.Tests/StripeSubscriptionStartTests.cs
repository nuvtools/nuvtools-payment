using Microsoft.Extensions.Logging.Abstractions;
using NuvTools.Payment.DTOs.Requests;
using NuvTools.Payment.Enumerations;
using NuvTools.Payment.Stripe.ApiClient.Services;
using Stripe;

namespace NuvTools.Payment.Stripe.ApiClient.Tests;

/// <summary>A subscription started from a saved card, with no Stripe page, and what its first payment did.</summary>
public class StripeSubscriptionStartTests
{
    private const string Price = """{"object":"list","data":[{"id":"price_123","object":"price","lookup_key":"clinuv_pro_monthly"}],"has_more":false}""";

    private static StripeSubscriptionApiClient Create(StubStripeHandler stub) =>
        new(new StripeClient("sk_test_stub", httpClient: new SystemNetHttpClient(new HttpClient(stub), maxNetworkRetries: 0)),
            NullLogger<StripeSubscriptionApiClient>.Instance);

    private static string Subscription(string status, string intentStatus) =>
        // As Stripe answers with latest_invoice.payments expanded: the payment intent is its id only.
        """{"id":"sub_1","object":"subscription","customer":"cus_1","status":"STATUS","cancel_at_period_end":false,"metadata":{},"items":{"object":"list","data":[]},"latest_invoice":{"id":"in_1","object":"invoice","confirmation_secret":{"client_secret":"pi_1_secret_x","type":"payment_intent"},"payments":{"object":"list","data":[{"id":"inpay_1","object":"invoice_payment","payment":{"type":"payment_intent","payment_intent":"pi_1"}}]}}}""".Replace("STATUS", status);

    private static string Intent(string intentStatus) =>
        """{"id":"pi_1","object":"payment_intent","status":"INTENT","client_secret":"pi_1_secret_x","last_payment_error":{"message":"Your card was declined."}}""".Replace("INTENT", intentStatus);

    private static readonly SubscriptionRequest Request = new("cus_1", "clinuv_pro_monthly", "pm_1",
        new Dictionary<string, string> { ["billing_account_id"] = "ba_1" }, "sub:ba_1:clinuv");

    [Theory]
    [InlineData("active", "succeeded", PaymentStatusType.Succeeded)]
    [InlineData("incomplete", "requires_action", PaymentStatusType.RequiresAction)]
    [InlineData("incomplete", "requires_payment_method", PaymentStatusType.Failed)]
    public async Task TheFirstPayment_SaysWhatThePageDoesNext(string status, string intentStatus, PaymentStatusType expected)
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/prices", Price)
            .Answer("/v1/subscriptions", Subscription(status, intentStatus))
            .Answer("/v1/payment_intents/pi_1", Intent(intentStatus));

        var result = await Create(stub).CreateSubscriptionAsync(Request);

        Assert.True(result.Succeeded);
        Assert.Equal(expected, result.Data!.FirstPayment);
        Assert.Equal(expected == PaymentStatusType.RequiresAction ? "pi_1_secret_x" : null, result.Data.ClientSecret);

        var form = Uri.UnescapeDataString(stub.Requests.Single(r => r.Path == "/v1/subscriptions").Body!);

        Assert.Contains("payment_behavior=allow_incomplete", form);
        Assert.Contains("default_payment_method=pm_1", form);
        Assert.Contains("items[0][price]=price_123", form);
        Assert.Contains("metadata[billing_account_id]=ba_1", form);

        // Stripe refuses an expansion deeper than four levels.
        foreach (var expansion in form.Split('&').Where(p => p.StartsWith("expand[", StringComparison.Ordinal)).Select(p => p[(p.IndexOf('=') + 1)..]))
            Assert.True(expansion.Split('.').Length <= 4, expansion);
    }

    [Fact]
    public async Task ATrial_StartsWithoutAPaymentMethod_AndIsCancelledIfItEndsWithoutOne()
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/prices", Price)
            .Answer("/v1/subscriptions", Subscription("trialing", "succeeded"));

        var result = await Create(stub).CreateSubscriptionAsync(new SubscriptionRequest("cus_1", "clinuv_pro_monthly", TrialDays: 14));

        Assert.True(result.Succeeded);
        Assert.Equal(PaymentStatusType.Succeeded, result.Data!.FirstPayment);
        Assert.Equal(PaymentSubscriptionStatusType.Trialing, result.Data.Subscription.Status);

        var form = Uri.UnescapeDataString(stub.Requests.Single(r => r.Path == "/v1/subscriptions").Body!);

        Assert.Contains("trial_period_days=14", form);
        Assert.Contains("trial_settings[end_behavior][missing_payment_method]=cancel", form);
        Assert.DoesNotContain("default_payment_method", form);
    }

    [Fact]
    public async Task WithoutATrial_NothingAboutOneIsSent()
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/prices", Price)
            .Answer("/v1/subscriptions", Subscription("active", "succeeded"));

        await Create(stub).CreateSubscriptionAsync(Request);

        Assert.DoesNotContain("trial", stub.Requests.Single(r => r.Path == "/v1/subscriptions").Body!);
    }

    [Fact]
    public async Task MovingATrialsEnd_SendsTheMoment_AndAPastOneEndsItNow()
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/subscriptions/sub_1", """{"id":"sub_1","object":"subscription","customer":"cus_1","status":"trialing","cancel_at_period_end":false,"metadata":{},"items":{"object":"list","data":[]}}""");
        var client = Create(stub);
        var later = DateTimeOffset.UtcNow.AddDays(30);

        var moved = await client.SetTrialEndAsync("sub_1", later);
        await client.SetTrialEndAsync("sub_1", DateTimeOffset.UtcNow.AddDays(-1));

        Assert.True(moved.Succeeded);
        Assert.Contains($"trial_end={later.ToUnixTimeSeconds()}", stub.Requests[0].Body);
        Assert.Contains("proration_behavior=none", stub.Requests[0].Body);
        Assert.Contains("trial_end=now", stub.Requests[1].Body);
    }

    [Fact]
    public async Task ASubscriptionOnAReplacedPrice_IsReportedUnderItsKey_AndMovedWithNoProration()
    {
        const string onOldPrice = """{"id":"sub_1","object":"subscription","customer":"cus_1","status":"active","cancel_at_period_end":false,"metadata":{},"items":{"object":"list","data":[{"id":"si_1","object":"subscription_item","quantity":1,"price":{"id":"price_old","object":"price","currency":"brl","metadata":{"replaced_lookup_key":"clinuv_pro_monthly"}}},{"id":"si_2","object":"subscription_item","quantity":3,"price":{"id":"price_other","object":"price","currency":"brl","metadata":{}}}]}}""";

        var stub = new StubStripeHandler()
            .Answer("/v1/prices", Price)
            .Answer("/v1/subscription_items/si_1", """{"id":"si_1","object":"subscription_item"}""")
            .Answer("/v1/subscriptions/sub_1", onOldPrice);
        var client = Create(stub);

        var read = await client.GetSubscriptionAsync("sub_1");
        var moved = await client.MoveToCurrentPriceAsync("sub_1", "clinuv_pro_monthly");

        Assert.Equal("clinuv_pro_monthly", read.Data!.PriceLookupKey);
        Assert.True(moved.Succeeded);
        Assert.True(moved.Data);

        var update = Uri.UnescapeDataString(stub.Requests.Single(r => r.Path.StartsWith("/v1/subscription_items", StringComparison.Ordinal)).Body!);

        Assert.Contains("price=price_123", update);
        Assert.Contains("proration_behavior=none", update);
    }

    [Fact]
    public async Task ASubscriptionAlreadyOnTheCurrentPrice_IsLeftAlone()
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/subscriptions/sub_1", """{"id":"sub_1","object":"subscription","customer":"cus_1","status":"active","cancel_at_period_end":false,"metadata":{},"items":{"object":"list","data":[{"id":"si_1","object":"subscription_item","quantity":1,"price":{"id":"price_123","object":"price","currency":"brl","lookup_key":"clinuv_pro_monthly"}}]}}""");

        var moved = await Create(stub).MoveToCurrentPriceAsync("sub_1", "clinuv_pro_monthly");

        Assert.True(moved.Succeeded);
        Assert.False(moved.Data);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Cancelling_EndsAtThePeriodEnd_AndResumingUndoesIt()
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/subscriptions/sub_1", """{"id":"sub_1","object":"subscription","customer":"cus_1","status":"active","cancel_at_period_end":true,"metadata":{},"items":{"object":"list","data":[]}}""");
        var client = Create(stub);

        var cancelled = await client.CancelSubscriptionAsync("sub_1");
        await client.ResumeSubscriptionAsync("sub_1");

        Assert.True(cancelled.Data!.CancelAtPeriodEnd);
        Assert.Contains("cancel_at_period_end=true", stub.Requests[0].Body);
        Assert.Contains("cancel_at_period_end=false", stub.Requests[1].Body);
    }
}
