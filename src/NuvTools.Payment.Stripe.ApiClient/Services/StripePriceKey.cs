using Stripe;

namespace NuvTools.Payment.Stripe.ApiClient.Services;

/// <summary>
/// The lookup key a Stripe price answers to: the one it holds, or the one it held until it was replaced.
/// </summary>
/// <remarks>
/// Stripe moves a lookup key off a price when another takes it, and the replaced price then has none.
/// A subscription still on it would be reported with no key, and the caller's catalogue could not tell
/// what it is. So the replaced price keeps the key in its metadata.
/// </remarks>
internal static class StripePriceKey
{
    /// <summary>The metadata key under which a replaced price remembers the lookup key it held.</summary>
    public const string ReplacedMetadataKey = "replaced_lookup_key";

    public static string? Of(Price? price) =>
        price is null ? null
        : !string.IsNullOrEmpty(price.LookupKey) ? price.LookupKey
        : Replaced(price);

    /// <summary>The key a price held before it was replaced; <see langword="null"/> for one never replaced.</summary>
    public static string? Replaced(Price price) =>
        price.Metadata is not null && price.Metadata.TryGetValue(ReplacedMetadataKey, out var key) && !string.IsNullOrEmpty(key)
            ? key
            : null;
}
