namespace NuvTools.Payment.DTOs;

/// <summary>One price as the provider holds it.</summary>
/// <param name="LookupKey">The lookup key it was found by.</param>
/// <param name="AmountMinor">
/// What one unit costs, in the currency's minor units, or <see langword="null"/> when the price is not
/// a fixed amount (tiered or metered), which a caller shows as "on request" rather than as zero.
/// </param>
/// <param name="CurrencyCode">ISO 4217, upper case.</param>
/// <param name="Interval">
/// How often a recurring price charges — <c>month</c>, <c>year</c> — or <see langword="null"/> for a
/// one-off price.
/// </param>
/// <param name="IntervalCount">How many intervals between charges — 3 with <c>month</c> is quarterly.</param>
public record PaymentPriceDTO(string LookupKey, long? AmountMinor, string CurrencyCode, string? Interval, int? IntervalCount);
