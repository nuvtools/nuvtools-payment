namespace NuvTools.Payment.DTOs.Requests;

/// <summary>A new amount for the price a lookup key names, or the first price of a key that names none yet.</summary>
/// <param name="LookupKey">The lookup key the caller's catalogue names the price by.</param>
/// <param name="AmountMinor">What it charges from now on, in the currency's minor units.</param>
/// <param name="CurrencyCode">
/// ISO 4217. Needed for a key's first price; <see langword="null"/> keeps the currency of the price replaced.
/// </param>
/// <param name="Interval">
/// How often it charges (<c>month</c>, <c>year</c>). Used for a key's first price only, where
/// <see langword="null"/> makes a one-off price; a replacement keeps the interval of the price replaced.
/// </param>
/// <param name="ProductName">
/// The name of the provider-side product a key's first price is created under. Needed for a first
/// price; a replacement stays under the product of the price replaced.
/// </param>
/// <param name="IdempotencyKey">Makes a retried request create one price, not two.</param>
public record PriceReplaceRequest(
    string LookupKey,
    long AmountMinor,
    string? CurrencyCode = null,
    string? Interval = null,
    string? ProductName = null,
    string? IdempotencyKey = null);
