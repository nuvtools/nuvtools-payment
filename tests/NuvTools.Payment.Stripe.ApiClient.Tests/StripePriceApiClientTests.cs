using Microsoft.Extensions.Logging.Abstractions;
using NuvTools.Payment.Stripe.ApiClient.Services;
using Stripe;

namespace NuvTools.Payment.Stripe.ApiClient.Tests;

/// <summary>Prices read by their lookup keys, as a catalogue shows them before anything is bought.</summary>
public class StripePriceApiClientTests
{
    private const string Prices = """{"object":"list","data":[{"id":"price_1","object":"price","lookup_key":"clinuv_pro_monthly","unit_amount":9900,"currency":"brl","recurring":{"interval":"month","interval_count":1}},{"id":"price_2","object":"price","lookup_key":"clinuv_setup","unit_amount":15000,"currency":"brl"}],"has_more":false}""";

    private static StripePriceApiClient Create(StubStripeHandler stub) =>
        new(new StripeClient("sk_test_stub", httpClient: new SystemNetHttpClient(new HttpClient(stub), maxNetworkRetries: 0)),
            NullLogger<StripePriceApiClient>.Instance);

    [Fact]
    public async Task APrice_IsReadAsItsAmountCurrencyAndInterval()
    {
        var stub = new StubStripeHandler().Answer("/v1/prices", Prices);

        var result = await Create(stub).GetPricesAsync(["clinuv_pro_monthly", "clinuv_setup"]);

        Assert.True(result.Succeeded);

        var monthly = result.Data!.Single(e => e.LookupKey == "clinuv_pro_monthly");
        var oneOff = result.Data!.Single(e => e.LookupKey == "clinuv_setup");

        Assert.Equal(9900, monthly.AmountMinor);
        Assert.Equal("BRL", monthly.CurrencyCode);
        Assert.Equal("month", monthly.Interval);
        Assert.Equal(1, monthly.IntervalCount);
        Assert.Null(oneOff.Interval);
        Assert.Null(oneOff.IntervalCount);
    }

    [Fact]
    public async Task ManyKeys_AreAskedForTenAtATime()
    {
        var stub = new StubStripeHandler().Answer("/v1/prices", """{"object":"list","data":[],"has_more":false}""");

        var result = await Create(stub).GetPricesAsync([.. Enumerable.Range(0, 11).Select(e => $"key_{e}")]);

        Assert.True(result.Succeeded);
        Assert.Equal(2, stub.Requests.Count);
    }

    [Fact]
    public async Task StripeRefusing_IsAFailedResult()
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/prices", """{"error":{"message":"Invalid API Key provided.","type":"invalid_request_error"}}""", System.Net.HttpStatusCode.Unauthorized);

        var result = await Create(stub).GetPricesAsync(["clinuv_pro_monthly"]);

        Assert.False(result.Succeeded);
    }
}
