using Microsoft.Extensions.Logging;
using NuvTools.Common.ResultWrapper;
using NuvTools.Payment.Contracts;
using NuvTools.Payment.DTOs;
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

    private static PaymentPriceDTO ToDTO(Price price) => new(
        price.LookupKey,
        price.UnitAmount,
        price.Currency.ToUpperInvariant(),
        price.Recurring?.Interval,
        price.Recurring is null ? null : (int)price.Recurring.IntervalCount);
}
