-- READ-ONLY. Run before applying the migration AddReservationFeeSetting.
-- It creates a unique index: one live (not cancelled) order per reservation.
-- Both queries must return NO ROWS. Nothing here changes data.
--
--   sqlcmd -S <SERVER> -d RMS -E -b -I -i deploy\RESERVATION_PRECHECK.sql

SET NOCOUNT ON;

-- 1. Reservations that have more than one live order.
SELECT ReservationID, COUNT(*) AS LiveOrders
FROM Orders
WHERE ReservationID IS NOT NULL AND CancelledAt IS NULL
GROUP BY ReservationID
HAVING COUNT(*) > 1;

-- 2. The orders involved, to decide what to do with them.
SELECT o.ReservationID, o.OrderID, o.OrderDateTime, o.PaidAt, o.TotalAmount, o.InvoiceNumber
FROM Orders AS o
WHERE o.CancelledAt IS NULL
  AND o.ReservationID IN (
      SELECT ReservationID
      FROM Orders
      WHERE ReservationID IS NOT NULL AND CancelledAt IS NULL
      GROUP BY ReservationID
      HAVING COUNT(*) > 1)
ORDER BY o.ReservationID, o.OrderID;
