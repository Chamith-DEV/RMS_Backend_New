/* =====================================================================================
   PAID_UNDERPAID_CHECK.sql   READ-ONLY. SELECT statements only: no UPDATE, INSERT, DELETE,
   no temp tables, nothing that changes data. Run it yourself against the TEST database.

   IMPORTANT LIMIT
   Past CASH shortfalls cannot be found directly: the cash a customer handed over ("amount
   tendered") was never stored, only the amount that was recorded as paid. The only trace of
   such a shortfall is a negative cash difference when the cashier closed the shift, which is
   what section 3 lists.

   SECTION 1  Orders marked Paid whose total due exceeds the sum of their payments.
              total due  = Orders.TotalAmount (the closing snapshot)
              total paid = sum of Payments.Amount with PaymentStatus Completed (0) or Refunded (1)
                           (same definition the application uses; refunds are not subtracted)
   SECTION 2  The shortfall of section 1 per business day and per shift.
   SECTION 3  Closed shifts with a negative cash difference (closing cash below expected).

   Dates: stored in UTC. Order business date is the restaurant's local business day.
   Enums: PaymentMethod 0 Cash, 1 Card, 2 QR. ShiftStatus 0 Open, 1 Closed.
   Nothing here fixes any data. How to handle past data is a decision for you and your senior.
   ===================================================================================== */

SET NOCOUNT ON;

/* -------------------------------------------------------------------------------------
   SECTION 1: affected orders
   ------------------------------------------------------------------------------------- */
SELECT
    o.OrderID,
    o.DailyOrderNumber,
    o.OrderBusinessDate,
    o.InvoiceNumber,
    o.TotalAmount                                   AS TotalDue,
    pay.TotalPaid,
    o.TotalAmount - pay.TotalPaid                   AS Shortfall,
    pay.PaymentMethods,
    pay.PaymentCount,
    cashier.Name                                    AS Cashier,        -- processed the last payment
    o.PaidAt                                        AS PaidAtUtc
FROM Orders o
CROSS APPLY (
    SELECT
        COALESCE(SUM(p.Amount), 0)                  AS TotalPaid,
        COUNT(*)                                    AS PaymentCount,
        STUFF((
            SELECT DISTINCT ', ' + CASE p2.PaymentMethod
                                       WHEN 0 THEN 'Cash' WHEN 1 THEN 'Card' WHEN 2 THEN 'QR'
                                       ELSE CAST(p2.PaymentMethod AS varchar(10)) END
            FROM Payments p2
            WHERE p2.OrderID = o.OrderID AND p2.PaymentStatus IN (0, 1)
            FOR XML PATH('')), 1, 2, '')            AS PaymentMethods
    FROM Payments p
    WHERE p.OrderID = o.OrderID AND p.PaymentStatus IN (0, 1)
) pay
OUTER APPLY (
    SELECT TOP (1) s.Name
    FROM Payments lp
    JOIN Staff s ON s.StaffID = lp.ProcessedByStaffID
    WHERE lp.OrderID = o.OrderID AND lp.PaymentStatus IN (0, 1)
    ORDER BY lp.PaymentDate DESC, lp.PaymentID DESC
) cashier
WHERE o.PaidAt IS NOT NULL
  AND o.TotalAmount > pay.TotalPaid
ORDER BY o.OrderBusinessDate DESC, o.OrderID DESC;

/* -------------------------------------------------------------------------------------
   SECTION 2a: shortfall per business day
   ------------------------------------------------------------------------------------- */
SELECT
    o.OrderBusinessDate,
    COUNT(*)                                        AS AffectedOrders,
    SUM(o.TotalAmount)                              AS TotalDue,
    SUM(pay.TotalPaid)                              AS TotalPaid,
    SUM(o.TotalAmount - pay.TotalPaid)              AS Shortfall
FROM Orders o
CROSS APPLY (
    SELECT COALESCE(SUM(p.Amount), 0) AS TotalPaid
    FROM Payments p
    WHERE p.OrderID = o.OrderID AND p.PaymentStatus IN (0, 1)
) pay
WHERE o.PaidAt IS NOT NULL
  AND o.TotalAmount > pay.TotalPaid
GROUP BY o.OrderBusinessDate
ORDER BY o.OrderBusinessDate DESC;

/* -------------------------------------------------------------------------------------
   SECTION 2b: shortfall per shift (the shift of the order's last payment; NULL = no shift,
   for example an Admin payment)
   ------------------------------------------------------------------------------------- */
SELECT
    lastPay.ShiftID,
    COUNT(*)                                        AS AffectedOrders,
    SUM(o.TotalAmount - pay.TotalPaid)              AS Shortfall
FROM Orders o
CROSS APPLY (
    SELECT COALESCE(SUM(p.Amount), 0) AS TotalPaid
    FROM Payments p
    WHERE p.OrderID = o.OrderID AND p.PaymentStatus IN (0, 1)
) pay
OUTER APPLY (
    SELECT TOP (1) lp.ShiftID
    FROM Payments lp
    WHERE lp.OrderID = o.OrderID AND lp.PaymentStatus IN (0, 1)
    ORDER BY lp.PaymentDate DESC, lp.PaymentID DESC
) lastPay
WHERE o.PaidAt IS NOT NULL
  AND o.TotalAmount > pay.TotalPaid
GROUP BY lastPay.ShiftID
ORDER BY lastPay.ShiftID DESC;

/* -------------------------------------------------------------------------------------
   SECTION 3: closed shifts where the counted cash was below the expected cash
   (CashDifference = ClosingCash - ExpectedCash, so negative means cash is missing)
   ------------------------------------------------------------------------------------- */
SELECT
    sh.ShiftID,
    st.Name                                         AS Cashier,
    sh.OpenedAt                                     AS OpenedAtUtc,
    sh.ClosedAt                                     AS ClosedAtUtc,
    closer.Name                                     AS ClosedBy,
    sh.OpeningCash,
    sh.ExpectedCash,
    sh.ClosingCash,
    sh.CashDifference,
    sh.DifferenceReason,
    sh.Notes
FROM CashierShifts sh
JOIN Staff st ON st.StaffID = sh.StaffID
LEFT JOIN Staff closer ON closer.StaffID = sh.ClosedByStaffID
WHERE sh.Status = 1
  AND sh.CashDifference < 0
ORDER BY sh.ClosedAt DESC;
