using RMS.Application.Interfaces;

namespace RMS.Application.Services;

// One entry per discount taken off automatically. The signed-in user is the actor.
public static class DiscountAudit
{
    public static void RecordRemoved(
        IAuditService audit, int orderId, IEnumerable<RemovedDiscount> removed, string trigger)
    {
        foreach (var r in removed)
            audit.Record(new AuditEntry(AuditActions.DiscountRemoved,
                r.OrderItemID == null ? "Order" : "OrderItem", r.OrderItemID ?? orderId,
                $"Removed {r.Name} from order #{orderId} automatically: {r.Reason}")
            {
                Details = AuditEntry.D(("scope", r.OrderItemID == null ? "order" : "item"),
                    ("discount", r.Name), ("amount", r.Amount), ("reason", r.Reason),
                    ("automatic", true), ("during", trigger)),
                CorrelationType = "Order", CorrelationId = orderId
            });
    }
}
