using Microsoft.Extensions.Logging.Abstractions;
using NuvTools.Payment.DTOs.Requests;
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

    private const string Current = """{"object":"list","data":[{"id":"price_1","object":"price","product":"prod_1","lookup_key":"clinuv_pro_monthly","unit_amount":9900,"currency":"brl","tax_behavior":"inclusive","recurring":{"interval":"month","interval_count":1}}],"has_more":false}""";

    private const string Created = """{"id":"price_9","object":"price","product":"prod_1","lookup_key":"clinuv_pro_monthly","unit_amount":14990,"currency":"brl","recurring":{"interval":"month","interval_count":1}}""";

    [Fact]
    public async Task ANewAmount_CreatesAPriceThatTakesTheKey_AndRetiresTheOldOne()
    {
        var stub = new StubStripeHandler()
            .Answer("/v1/prices/price_1", """{"id":"price_1","object":"price","active":false,"currency":"brl"}""")
            .Answer(HttpMethod.Get, "/v1/prices", Current)
            .Answer(HttpMethod.Post, "/v1/prices", Created);

        var result = await Create(stub).ReplacePriceAsync(new PriceReplaceRequest("clinuv_pro_monthly", 14990));

        Assert.True(result.Succeeded);
        Assert.Equal(14990, result.Data!.AmountMinor);
        Assert.Equal("month", result.Data.Interval);

        var create = Uri.UnescapeDataString(stub.Requests.Single(r => r.Method == HttpMethod.Post && r.Path == "/v1/prices").Body!);

        Assert.Contains("unit_amount=14990", create);
        Assert.Contains("currency=brl", create);
        Assert.Contains("product=prod_1", create);
        Assert.Contains("recurring[interval]=month", create);
        Assert.Contains("tax_behavior=inclusive", create);
        Assert.Contains("lookup_key=clinuv_pro_monthly", create);
        Assert.Contains("transfer_lookup_key=true", create);

        var retire = Uri.UnescapeDataString(stub.Requests.Single(r => r.Path == "/v1/prices/price_1").Body!);

        Assert.Contains("active=false", retire);
        Assert.Contains("metadata[replaced_lookup_key]=clinuv_pro_monthly", retire);
    }

    [Fact]
    public async Task TheSameAmount_ChangesNothing()
    {
        var stub = new StubStripeHandler().Answer("/v1/prices", Current);

        var result = await Create(stub).ReplacePriceAsync(new PriceReplaceRequest("clinuv_pro_monthly", 9900));

        Assert.True(result.Succeeded);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task AKeysFirstPrice_IsCreatedUnderANewProduct_AndNeedsItsCurrencyAndName()
    {
        var stub = new StubStripeHandler()
            .Answer(HttpMethod.Get, "/v1/prices", """{"object":"list","data":[],"has_more":false}""")
            .Answer(HttpMethod.Post, "/v1/prices", Created);
        var client = Create(stub);

        var refused = await client.ReplacePriceAsync(new PriceReplaceRequest("clinuv_pro_monthly", 14990));
        var created = await client.ReplacePriceAsync(new PriceReplaceRequest("clinuv_pro_monthly", 14990, "BRL", "month", "Clinuv Pro"));

        Assert.False(refused.Succeeded);
        Assert.True(created.Succeeded);

        var create = Uri.UnescapeDataString(stub.Requests.Single(r => r.Method == HttpMethod.Post).Body!);

        Assert.Contains("product_data[name]=Clinuv", create);
        Assert.Contains("recurring[interval]=month", create);
        Assert.Contains("currency=brl", create);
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
