using Microsoft.Extensions.Logging;
using NuvTools.Common.ResultWrapper;
using NuvTools.Payment.Contracts;
using NuvTools.Payment.DTOs;
using NuvTools.Payment.DTOs.Requests;
using Stripe;

namespace NuvTools.Payment.Stripe.ApiClient.Services;

/// <inheritdoc cref="IPaymentPriceClient" />
/// <remarks>
/// One list call for all the keys: Stripe filters prices by up to ten lookup keys at a time, so the
/// keys are sent in batches of ten and only active prices are asked for, which is what a checkout
/// would charge.
/// </remarks>
public class StripePriceApiClient(IStripeClient client, ILogger<StripePriceApiClient> logger) : IPaymentPriceClient
{
    private const int KeysPerCall = 10;

    private readonly PriceService _prices = new(client);

    public async Task<IResult<IReadOnlyList<PaymentPriceDTO>>> GetPricesAsync(
        IReadOnlyCollection<string> lookupKeys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lookupKeys);

        var keys = lookupKeys.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.Ordinal).ToList();
        List<PaymentPriceDTO> found = [];

        foreach (var batch in keys.Chunk(KeysPerCall))
        {
            var page = await StripeCall.RunAsync(logger, nameof(GetPricesAsync), async () =>
                (await _prices.ListAsync(new PriceListOptions
                {
                    LookupKeys = [.. batch],
                    Active = true,
                    Limit = KeysPerCall
                }, cancellationToken: cancellationToken)).Data);

            if (!page.Succeeded || page.Data is null)
                return Result<IReadOnlyList<PaymentPriceDTO>>.Fail(page.Messages);

            found.AddRange(page.Data.Where(e => e.LookupKey is not null).Select(ToDTO));
        }

        return Result<IReadOnlyList<PaymentPriceDTO>>.Success(found, string.Empty);
    }

    public async Task<IResult<PaymentPriceDTO>> ReplacePriceAsync(
        PriceReplaceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.LookupKey);
        ArgumentOutOfRangeException.ThrowIfNegative(request.AmountMinor);

        var found = await StripeCall.RunAsync(logger, nameof(ReplacePriceAsync), async () =>
            (await _prices.ListAsync(new PriceListOptions
            {
                LookupKeys = [request.LookupKey],
                Active = true,
                Limit = 1
            }, cancellationToken: cancellationToken)).Data);

        if (!found.Succeeded || found.Data is null) return Result<PaymentPriceDTO>.Fail(found.Messages);

        var current = found.Data.FirstOrDefault();

        if (current is not null && current.UnitAmount == request.AmountMinor
            && (request.CurrencyCode is null || string.Equals(current.Currency, request.CurrencyCode, StringComparison.OrdinalIgnoreCase)))
            return Result<PaymentPriceDTO>.Success(ToDTO(current), string.Empty);

        if (current is null && (string.IsNullOrWhiteSpace(request.CurrencyCode) || string.IsNullOrWhiteSpace(request.ProductName)))
            return Result<PaymentPriceDTO>.ValidationFail(
                $"The lookup key '{request.LookupKey}' names no price yet: its first price needs a currency and a product name.");

        var created = await StripeCall.RunAsync(logger, nameof(ReplacePriceAsync), () =>
            _prices.CreateAsync(new PriceCreateOptions
            {
                UnitAmount = request.AmountMinor,
                Currency = (request.CurrencyCode ?? current!.Currency).ToLowerInvariant(),
                Product = current?.ProductId,
                ProductData = current is null ? new PriceProductDataOptions { Name = request.ProductName } : null,
                Recurring = current is null
                    ? string.IsNullOrWhiteSpace(request.Interval) ? null : new PriceRecurringOptions { Interval = request.Interval }
                    : current.Recurring is null ? null : new PriceRecurringOptions
                    {
                        Interval = current.Recurring.Interval,
                        IntervalCount = current.Recurring.IntervalCount
                    },
                TaxBehavior = current?.TaxBehavior,
                LookupKey = request.LookupKey,

                // Takes the key from the price that holds it, in the same call: there is no moment at
                // which the key names no price.
                TransferLookupKey = true
            },
            string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : new RequestOptions { IdempotencyKey = request.IdempotencyKey },
            cancellationToken));

        if (!created.Succeeded || created.Data is not { } price) return Result<PaymentPriceDTO>.Fail(created.Messages);

        if (current is not null)
        {
            // Retired, and it remembers its key, which is how the subscriptions still on it are found
            // and moved. The new price is already in force, so a failure here is not the caller's: the
            // old price merely stays listed in the Dashboard.
            var retired = await StripeCall.RunAsync(logger, nameof(ReplacePriceAsync), () =>
                _prices.UpdateAsync(current.Id, new PriceUpdateOptions
                {
                    Active = false,
                    Metadata = new Dictionary<string, string> { [StripePriceKey.ReplacedMetadataKey] = request.LookupKey }
                }, cancellationToken: cancellationToken));

            if (!retired.Succeeded)
                logger.LogWarning("The price {PriceId} replaced under the lookup key {LookupKey} could not be retired.", current.Id, request.LookupKey);
        }

        return Result<PaymentPriceDTO>.Success(ToDTO(price), string.Empty);
    }

    private static PaymentPriceDTO ToDTO(Price price) => new(
        price.LookupKey,
        price.UnitAmount,
        price.Currency.ToUpperInvariant(),
        price.Recurring?.Interval,
        price.Recurring is null ? null : (int)price.Recurring.IntervalCount);
}
