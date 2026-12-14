namespace RMS.Application.Interfaces;

public sealed record CashTender(decimal CashReceived, decimal ChangeDue);

// Cash received and change of recent Cash payments, so that the receipt printed at payment time can
// show them. Held in server memory only (never in the database or the logs), keyed by the payment,
// with an expiry. A restart empties it: the receipt then simply prints without the two lines.
public interface ICashTenderMemory
{
    void Remember(int paymentId, decimal cashReceived, decimal changeDue);

    // For a payment whose transaction did not commit.
    void Forget(int paymentId);

    CashTender? Find(int paymentId);

    // Print jobs that are reprints and must still show the amounts (the success screen's Reprint).
    void IncludeInJob(int printJobId);
    bool IsIncludedInJob(int printJobId);
}
