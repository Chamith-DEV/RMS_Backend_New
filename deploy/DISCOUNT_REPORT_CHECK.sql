/* ============================================================================
   Old paid orders whose discount records do not match what was charged.
   READ ONLY: it only selects. Run it whenever you like; nothing is changed.

     sqlcmd -S <SERVER> -d RMS -E -b -I -i deploy\DISCOUNT_REPORT_CHECK.sql

   Expected: all three queries return NO rows.

   Rows in 1 or 2: the Discount report still totals each of these orders to the
   amount on its receipt. A shortfall in the records shows as "Not recorded", and
   a difference of a few cents is put on the order's largest discount.
   Rows in 3: the order and its payments disagree, so the Discount report (which
   follows the receipt) and Sales Summary (which adds up payments) would differ
   by that amount.
   ============================================================================ */
SET NOCOUNT ON;

PRINT N'1. Discount records differ from the totals stored on the order';
SELECT o.OrderID, o.InvoiceNumber, o.PaidAt,
       ISNULL(o.ItemDiscountTotal, 0)  AS ChargedItem,  ISNULL(i.Amount, 0) AS RecordedItem,
       ISNULL(o.OrderDiscountTotal, 0) AS ChargedOrder, ISNULL(w.Amount, 0) AS RecordedOrder
FROM dbo.Orders AS o
LEFT JOIN (SELECT oi.OrderID, SUM(d.AmountApplied) AS Amount
           FROM dbo.OrderItemDiscounts AS d
           JOIN dbo.OrderItems AS oi ON oi.OrderItemID = d.OrderItemID
           WHERE oi.IsVoided = 0
           GROUP BY oi.OrderID) AS i ON i.OrderID = o.OrderID
LEFT JOIN (SELECT OrderID, SUM(AmountApplied) AS Amount
           FROM dbo.OrderDiscounts
           GROUP BY OrderID) AS w ON w.OrderID = o.OrderID
WHERE o.PaidAt IS NOT NULL AND o.CancelledAt IS NULL AND o.Subtotal IS NOT NULL
  AND (ISNULL(o.ItemDiscountTotal, 0)  <> ISNULL(i.Amount, 0)
    OR ISNULL(o.OrderDiscountTotal, 0) <> ISNULL(w.Amount, 0))
ORDER BY o.PaidAt;

PRINT N'2. Older orders with no stored totals: records differ from the payments';
SELECT o.OrderID, o.InvoiceNumber, o.PaidAt,
       ISNULL(p.Amount, 0) AS Charged,
       ISNULL(i.Amount, 0) + ISNULL(w.Amount, 0) AS Recorded
FROM dbo.Orders AS o
LEFT JOIN (SELECT OrderID, SUM(DiscountAmount) AS Amount
           FROM dbo.Payments
           GROUP BY OrderID) AS p ON p.OrderID = o.OrderID
LEFT JOIN (SELECT oi.OrderID, SUM(d.AmountApplied) AS Amount
           FROM dbo.OrderItemDiscounts AS d
           JOIN dbo.OrderItems AS oi ON oi.OrderItemID = d.OrderItemID
           WHERE oi.IsVoided = 0
           GROUP BY oi.OrderID) AS i ON i.OrderID = o.OrderID
LEFT JOIN (SELECT OrderID, SUM(AmountApplied) AS Amount
           FROM dbo.OrderDiscounts
           GROUP BY OrderID) AS w ON w.OrderID = o.OrderID
WHERE o.PaidAt IS NOT NULL AND o.CancelledAt IS NULL AND o.Subtotal IS NULL
  AND ISNULL(p.Amount, 0) <> ISNULL(i.Amount, 0) + ISNULL(w.Amount, 0)
ORDER BY o.PaidAt;

PRINT N'3. Order totals differ from the payments (Sales Summary adds up the payments)';
SELECT o.OrderID, o.InvoiceNumber, o.PaidAt,
       ISNULL(o.ItemDiscountTotal, 0) + ISNULL(o.OrderDiscountTotal, 0) AS OnOrder,
       ISNULL(p.Amount, 0) AS OnPayments
FROM dbo.Orders AS o
LEFT JOIN (SELECT OrderID, SUM(DiscountAmount) AS Amount
           FROM dbo.Payments
           GROUP BY OrderID) AS p ON p.OrderID = o.OrderID
WHERE o.PaidAt IS NOT NULL AND o.CancelledAt IS NULL AND o.Subtotal IS NOT NULL
  AND ISNULL(o.ItemDiscountTotal, 0) + ISNULL(o.OrderDiscountTotal, 0) <> ISNULL(p.Amount, 0)
ORDER BY o.PaidAt;
