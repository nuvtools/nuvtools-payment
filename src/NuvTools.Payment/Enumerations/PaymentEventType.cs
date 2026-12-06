namespace NuvTools.Payment.Enumerations;

/// <summary>
/// The kinds of webhook a payment provider sends that a caller is expected to act on.
/// </summary>
/// <remarks>
/// A provider client maps its own event names onto these. Anything it does not recognise arrives as
/// <see cref="Unknown"/> rather than being dropped, because a caller still has to record that a
/// delivery happened — an endpoint that fails on an event it has no use for makes the provider retry
/// it for days.
/// </remarks>
public enum PaymentEventType
{
    /// <summary>Not one of the events below. Record it and ignore it.</summary>
    Unknown = 0,

    /// <summary>What the provider allows a payee to do has changed — being paid out, most of all.</summary>
    PayeeAccountUpdated = 1,

    /// <summary>A customer saved a payment method, and it can now be charged off-session.</summary>
    PaymentMethodSaved = 2,

    /// <summary>A payment settled.</summary>
    PaymentSucceeded = 3,

    /// <summary>A payment was refused.</summary>
    PaymentFailed = 4,

    /// <summary>
    /// A payment was refunded, in whole or in part.
    /// </summary>
    /// <remarks>
    /// Sent for a refund the caller asked for <i>and</i> for one raised at the provider — a dispute
    /// resolved in the customer's favour, or somebody acting in the provider's dashboard. That is
    /// why it is worth acting on rather than inferring from the caller's own refund call: the
    /// caller's records are otherwise the last to know.
    /// </remarks>
    PaymentRefunded = 5,

    /// <summary>
    /// A provider-hosted checkout was completed. Its purpose is in
    /// <see cref="DTOs.PaymentEventDTO.CheckoutType"/>; a caller acts only on the ones it opened.
    /// </summary>
    CheckoutCompleted = 6,

    /// <summary>A subscription was started or changed — its plan, its status, its renewal.</summary>
    SubscriptionChanged = 7,

    /// <summary>A subscription ended.</summary>
    SubscriptionEnded = 8,

    /// <summary>A subscription's invoice was paid.</summary>
    InvoicePaid = 9,

    /// <summary>Paying a subscription's invoice failed; the provider may retry it.</summary>
    InvoicePaymentFailed = 10,

    /// <summary>An invoice was issued: it has its number now, and its charge follows.</summary>
    InvoiceFinalized = 11,

    /// <summary>Paying an invoice needs the customer to confirm it — a card asking for its owner.</summary>
    InvoicePaymentActionRequired = 12,

    /// <summary>An invoice was voided; nobody owes it.</summary>
    InvoiceVoided = 13,

    /// <summary>The provider gave up collecting an invoice.</summary>
    InvoiceUncollectible = 14,

    /// <summary>A credit note was issued against an invoice, refunding part or all of it.</summary>
    CreditNoteIssued = 15,

    /// <summary>A saved payment method was removed from its customer.</summary>
    PaymentMethodRemoved = 16,

    /// <summary>
    /// A subscription's free trial ends in a few days. Sent ahead of the end, so the customer can be
    /// asked for a payment method while there is still time to add one.
    /// </summary>
    SubscriptionTrialEnding = 17
}
