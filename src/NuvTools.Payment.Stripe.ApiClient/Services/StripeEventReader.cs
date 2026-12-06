using NuvTools.Payment.DTOs;
using NuvTools.Payment.Enumerations;
using Stripe;
using System.Text.Json;

namespace NuvTools.Payment.Stripe.ApiClient.Services;

/// <summary>
/// Turns a verified Stripe event into the few fields a caller acts on.
/// </summary>
/// <remarks>
/// <para>
/// The reading happens here rather than in the caller, deliberately: which field of which payload
/// holds the customer is Stripe's business, and a caller digging it out itself would be coupled to a
/// shape it does not control and cannot version.
/// </para>
/// <para>
/// Values are read by path rather than deserialized into the SDK's models because what is needed is
/// three or four strings, and a model would make this depend on the shape of everything else in the
/// payload.
/// </para>
/// </remarks>
internal static class StripeEventReader
{
    public const string AccountUpdated = "account.updated";
    public const string SetupIntentSucceeded = "setup_intent.succeeded";
    public const string PaymentIntentSucceeded = "payment_intent.succeeded";
    public const string PaymentIntentFailed = "payment_intent.payment_failed";

    /// <summary>
    /// Raised on the charge, not the intent, and that is why the reader reaches for
    /// <c>payment_intent</c> below: a caller stores the intent, so the charge's own id would name
    /// nothing it holds.
    /// </summary>
    public const string ChargeRefunded = "charge.refunded";

    public const string CheckoutSessionCompleted = "checkout.session.completed";
    public const string SubscriptionCreated = "customer.subscription.created";
    public const string SubscriptionUpdated = "customer.subscription.updated";
    public const string SubscriptionDeleted = "customer.subscription.deleted";
    public const string SubscriptionTrialWillEnd = "customer.subscription.trial_will_end";
    public const string InvoicePaid = "invoice.paid";
    public const string InvoicePaymentFailed = "invoice.payment_failed";
    public const string InvoiceFinalized = "invoice.finalized";
    public const string InvoicePaymentActionRequired = "invoice.payment_action_required";
    public const string InvoiceVoided = "invoice.voided";
    public const string InvoiceMarkedUncollectible = "invoice.marked_uncollectible";
    public const string CreditNoteCreated = "credit_note.created";
    public const string PaymentMethodDetached = "payment_method.detached";

    public static PaymentEventDTO Read(Event stripeEvent, string payload)
    {
        var type = Type(stripeEvent.Type);

        // A refund arrives on the charge, and the caller stored the payment intent — so for that one
        // event the object a caller can match on is the intent the charge belongs to, not the charge.
        var objectId = type == PaymentEventType.PaymentRefunded
            ? Value(payload, "payment_intent")
            : (stripeEvent.Data?.Object as IHasId)?.Id ?? Value(payload, "id");

        return new PaymentEventDTO(
            stripeEvent.Id,
            type,
            stripeEvent.Type,

            // A Connect event names the account it came from; account.updated is about the object
            // itself, which is the account.
            stripeEvent.Account ?? (type == PaymentEventType.PayeeAccountUpdated ? objectId : null),
            objectId,
            Value(payload, "customer"),
            Value(payload, "payment_method"),
            Value(payload, "last_payment_error", "message"),
            payload,
            SubscriptionIdOf(type, objectId, payload),
            type == PaymentEventType.CheckoutCompleted ? CheckoutTypeOf(Value(payload, "mode")) : null,
            InvoiceIdOf(type, objectId, payload));
    }

    private static PaymentEventType Type(string? stripeType) => stripeType switch
    {
        AccountUpdated => PaymentEventType.PayeeAccountUpdated,
        SetupIntentSucceeded => PaymentEventType.PaymentMethodSaved,
        PaymentIntentSucceeded => PaymentEventType.PaymentSucceeded,
        PaymentIntentFailed => PaymentEventType.PaymentFailed,
        ChargeRefunded => PaymentEventType.PaymentRefunded,
        CheckoutSessionCompleted => PaymentEventType.CheckoutCompleted,
        SubscriptionCreated or SubscriptionUpdated => PaymentEventType.SubscriptionChanged,
        SubscriptionDeleted => PaymentEventType.SubscriptionEnded,
        SubscriptionTrialWillEnd => PaymentEventType.SubscriptionTrialEnding,
        InvoicePaid => PaymentEventType.InvoicePaid,
        InvoicePaymentFailed => PaymentEventType.InvoicePaymentFailed,
        InvoiceFinalized => PaymentEventType.InvoiceFinalized,
        InvoicePaymentActionRequired => PaymentEventType.InvoicePaymentActionRequired,
        InvoiceVoided => PaymentEventType.InvoiceVoided,
        InvoiceMarkedUncollectible => PaymentEventType.InvoiceUncollectible,
        CreditNoteCreated => PaymentEventType.CreditNoteIssued,
        PaymentMethodDetached => PaymentEventType.PaymentMethodRemoved,
        _ => PaymentEventType.Unknown
    };

    /// <summary>
    /// The subscription an event is about: the object itself on a subscription event, the one a
    /// checkout started, or the one an invoice bills.
    /// </summary>
    /// <remarks>
    /// An invoice names its subscription under <c>parent.subscription_details</c> since API version
    /// 2025-03-31 and directly before it; both are read, so the reader works whichever version the
    /// endpoint is pinned to.
    /// </remarks>
    private static string? SubscriptionIdOf(PaymentEventType type, string? objectId, string payload) => type switch
    {
        PaymentEventType.SubscriptionChanged or PaymentEventType.SubscriptionEnded
            or PaymentEventType.SubscriptionTrialEnding => objectId,
        PaymentEventType.CheckoutCompleted => Value(payload, "subscription"),
        PaymentEventType.InvoicePaid or PaymentEventType.InvoicePaymentFailed or PaymentEventType.InvoiceFinalized
            or PaymentEventType.InvoicePaymentActionRequired or PaymentEventType.InvoiceVoided
            or PaymentEventType.InvoiceUncollectible =>
            Value(payload, "parent", "subscription_details", "subscription") ?? Value(payload, "subscription"),
        _ => null
    };

    /// <summary>The invoice an event is about: the object itself, or the one a credit note credits.</summary>
    private static string? InvoiceIdOf(PaymentEventType type, string? objectId, string payload) => type switch
    {
        PaymentEventType.InvoicePaid or PaymentEventType.InvoicePaymentFailed or PaymentEventType.InvoiceFinalized
            or PaymentEventType.InvoicePaymentActionRequired or PaymentEventType.InvoiceVoided
            or PaymentEventType.InvoiceUncollectible => objectId,
        PaymentEventType.CreditNoteIssued => Value(payload, "invoice"),
        _ => null
    };

    private static PaymentCheckoutType CheckoutTypeOf(string? mode) => mode switch
    {
        "payment" => PaymentCheckoutType.Payment,
        "setup" => PaymentCheckoutType.Setup,
        "subscription" => PaymentCheckoutType.Subscription,
        _ => PaymentCheckoutType.Unknown
    };

    /// <summary>One value out of <c>data.object</c>, by path, or null when it is not there.</summary>
    private static string? Value(string payload, params string[] path)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);

            if (!document.RootElement.TryGetProperty("data", out var data)
                || !data.TryGetProperty("object", out var element)) return null;

            foreach (var name in path)
            {
                if (!element.TryGetProperty(name, out element)) return null;
            }

            // An expanded object rather than an identifier: not a string, and not what the caller
            // asked for.
            return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
