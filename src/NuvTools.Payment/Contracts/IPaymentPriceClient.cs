using NuvTools.Common.ResultWrapper;
using NuvTools.Payment.DTOs;
using NuvTools.Payment.DTOs.Requests;

namespace NuvTools.Payment.Contracts;

/// <summary>
/// The prices kept by the provider, found by the lookup keys the caller's catalogue names them by:
/// reading them, and giving a key a new amount.
/// </summary>
/// <remarks>
/// <para>
/// <b>The provider holds the price.</b> A caller reads it to show what a plan costs before it is
/// bought, and the checkout or the subscription charges what the provider holds whatever the caller
/// showed. A price is replaced here or in the provider's dashboard, by moving the key either way.
/// </para>
/// <para>
/// <b>Its own contract</b>, because a caller that shows a catalogue is not necessarily one that
/// subscribes anybody, and a provider without lookup keys can simply not implement it.
/// </para>
/// </remarks>
public interface IPaymentPriceClient
{
    /// <summary>The active prices holding the given lookup keys.</summary>
    /// <remarks>
    /// A key that names no active price is left out rather than failing the call, so one price retired
    /// in the dashboard does not hide the others.
    /// </remarks>
    /// <param name="lookupKeys">The lookup keys to resolve.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<IResult<IReadOnlyList<PaymentPriceDTO>>> GetPricesAsync(
        IReadOnlyCollection<string> lookupKeys,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives a lookup key a new amount: creates a price, moves the key to it and retires the price that
    /// held the key. A key that names no price yet gets its first one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A provider's price cannot be edited, which is why it is replaced. New subscriptions and checkouts
    /// find the new price by the key at once. Subscriptions already running stay on the retired price
    /// until each is moved with <see cref="IPaymentSubscriptionClient.MoveToCurrentPriceAsync"/>; the
    /// retired price remembers the key it held, so they are still reported under it meanwhile.
    /// </para>
    /// <para>
    /// A key whose price already charges the amount asked for is left alone and returned as it is, so
    /// the call can be repeated.
    /// </para>
    /// </remarks>
    /// <param name="request">The key and its new amount.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<IResult<PaymentPriceDTO>> ReplacePriceAsync(
        PriceReplaceRequest request,
        CancellationToken cancellationToken = default);
}
