using NuvTools.Common.ResultWrapper;
using NuvTools.Payment.DTOs;

namespace NuvTools.Payment.Contracts;

/// <summary>
/// Reading the prices kept by the provider, found by the lookup keys the caller's catalogue names
/// them by.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read only.</b> Prices are created and replaced in the provider's dashboard; a caller only needs
/// to show what a plan costs before it is bought, and the checkout or the subscription charges what
/// the provider holds whatever the caller showed.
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
}
