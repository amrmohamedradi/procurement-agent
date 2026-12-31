using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application.Reading;

/// <summary>
/// Reads a supplier's message for one RFQ. It saves the message and the result in the history, but never a quote:
/// a person checks the fields first and then records it with PurchasingService.
/// </summary>
public sealed class QuoteReadingService(PurchaseStore store, QuoteReader reader)
{
    public async Task<QuoteReading> ReadAsync(Actor actor, Guid rfqId, string message, CancellationToken cancellationToken)
    {
        if (message.Contains('\0')) throw new DomainException("The message contains an invalid character.");
        var rfq = await store.Db.Rfqs.SingleOrDefaultAsync(r => r.Id == rfqId, cancellationToken) ?? throw new NotFoundException("RFQ");
        await store.RequireNotOrderedAsync(rfq.RequestId, cancellationToken);
        var request = await store.GetRequestAsync(rfq.RequestId, cancellationToken);
        var material = await store.Db.Materials.SingleAsync(m => m.Id == request.MaterialId, cancellationToken);
        var supplier = (await store.Db.Suppliers.SingleAsync(s => s.Id == rfq.SupplierId, cancellationToken)).Name;

        // No lock and no transaction here: the model can take seconds and nothing about the purchase changes.
        try
        {
            var reading = await reader.ReadAsync(message, material, store.Now, cancellationToken);
            store.Audit(actor, "quote.read", rfq, new { supplier, message, terms = reading.Terms, check = reading.Check, quotes = reading.Quotes, usage = reading.Usage }, store.Now);
            await store.SaveAsync(cancellationToken);
            return reading;
        }
        catch (ModelUnavailableException e)
        {
            store.Audit(actor, "quote.read_failed", rfq, new { supplier, message, reason = e.Message, usage = e.Usage }, store.Now);
            await store.SaveAsync(cancellationToken);
            throw;
        }
    }
}
