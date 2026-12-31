using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application.Reading;

/// <summary>Reads a saved supplier message. It never saves a quote.</summary>
public sealed class QuoteReadingService(PurchaseStore store, QuoteReader reader)
{
    /// <summary>For a person who fills in the form. The result also goes into the history.</summary>
    public async Task<QuoteReading> ReadAsync(User user, Guid messageId, CancellationToken cancellationToken)
    {
        var (message, supplier, reading) = await AskAsync(user, messageId, cancellationToken);
        store.AuditReading(user, message, supplier, reading, store.Now);
        await store.SaveAsync(cancellationToken);
        return reading;
    }

    /// <summary>For the agent. PurchasingService.SettleAsync writes the reading down together with its result.</summary>
    public async Task<QuoteReading> ReadForAgentAsync(Guid messageId, CancellationToken cancellationToken) =>
        (await AskAsync(Actor.Agent, messageId, cancellationToken)).Reading;

    // No lock and no transaction here: the model can take seconds and nothing about the purchase changes.
    private async Task<(SupplierMessage Message, string Supplier, QuoteReading Reading)> AskAsync(Actor actor, Guid messageId, CancellationToken cancellationToken)
    {
        var message = await store.Db.SupplierMessages.SingleOrDefaultAsync(m => m.Id == messageId, cancellationToken) ?? throw new NotFoundException("Message");
        if (message.Text == "") throw new ConflictException("This file has no text to read. Open the file itself.");
        await store.RequireNotOrderedAsync(message.RequestId, cancellationToken);
        var request = await store.GetRequestAsync(message.RequestId, cancellationToken);
        var material = await store.Db.Materials.SingleAsync(m => m.Id == request.MaterialId, cancellationToken);
        var supplier = await store.SupplierNameAsync(message.RfqId, cancellationToken);
        try
        {
            // "Tomorrow" counts from the day the message came in, not from the day it is read.
            return (message, supplier, await reader.ReadAsync(message.Text, material, message.ReceivedAt, cancellationToken));
        }
        catch (ModelUnavailableException e)
        {
            store.Audit(actor, "quote.read_failed", message, new { supplier, reason = e.Message, usage = e.Usage }, store.Now);
            await store.SaveAsync(cancellationToken);
            throw;
        }
    }
}
