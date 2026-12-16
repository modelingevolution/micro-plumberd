using KurrentDB.Client;

namespace MicroPlumberd;

/// <summary>
/// A subscription's model that decides itself what happens to a stored event it cannot read. The subscription hands such an event
/// to it once and goes on with the next; it does not retry it. A model without it keeps the error-handle policy's decision.
/// </summary>
internal interface IUnreadableEventHandler
{
    /// <param name="context">The delivery's operation context.</param>
    /// <param name="record">The stored event that could not be read.</param>
    /// <param name="link">The link it was delivered through, if any.</param>
    /// <param name="failure">Why it could not be read: names the stream, the event type, the number and the cause.</param>
    Task HandleUnreadable(OperationContext context, EventRecord record, EventRecord? link, EventDeserializationException failure);
}
