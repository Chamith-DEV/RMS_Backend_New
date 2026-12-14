/* ============================================================================
   Menu-item restrictions in use, and OPEN orders carrying a discount they no
   longer qualify for. READ ONLY: it only selects.

     sqlcmd -S <SERVER> -d RMS -E -b -I -i deploy\DISCOUNT_RULES_CHECK.sql

   Query 1 shows the restrictions that already exist in the database. They are
   enforced from this release on, so check each one is intended. (No screen could
   create them before, so none are expected.)
   Queries 2 and 3: rows are open orders whose discount will be removed at their
   next item removal or payment, with the cashier told. No action is required.
   DiscountCategory 2 = Quantity.
   ============================================================================ */
SET NOCOUNT ON;

PRINT N'1. Discounts limited to menu items';
SELECT d.DiscountID, d.Name AS Discount, m.MenuItemID, m.Name AS MenuItem
FROM dbo.DiscountMenuItems AS s
JOIN dbo.Discounts AS d ON d.DiscountID = s.DiscountID
JOIN dbo.MenuItems AS m ON m.MenuItemID = s.MenuItemID
ORDER BY d.Name, m.Name;

PRINT N'2. Open orders: single-item discounts that no longer qualify';
SELECT o.OrderID, d.Name AS Discount, oi.OrderItemID, oi.Quantity, o.TotalAmount
FROM dbo.OrderItemDiscounts AS r
JOIN dbo.OrderItems AS oi ON oi.OrderItemID = r.OrderItemID AND oi.IsVoided = 0
JOIN dbo.Orders AS o ON o.OrderID = oi.OrderID AND o.PaidAt IS NULL AND o.CancelledAt IS NULL
JOIN dbo.Discounts AS d ON d.DiscountID = r.DiscountID
WHERE (EXISTS (SELECT 1 FROM dbo.DiscountMenuItems AS s WHERE s.DiscountID = d.DiscountID)
       AND NOT EXISTS (SELECT 1 FROM dbo.DiscountMenuItems AS s
                       WHERE s.DiscountID = d.DiscountID AND s.MenuItemID = oi.MenuItemID))
   OR (d.DiscountCategory = 2 AND oi.Quantity < ISNULL(d.MinQuantity, 2147483647))
   OR (d.MinOrderAmount IS NOT NULL AND o.TotalAmount < d.MinOrderAmount)
ORDER BY o.OrderID;

PRINT N'3. Open orders: whole-order discounts that no longer qualify';
SELECT o.OrderID, d.Name AS Discount, ISNULL(e.Units, 0) AS EligibleUnits, o.TotalAmount
FROM dbo.OrderDiscounts AS r
JOIN dbo.Orders AS o ON o.OrderID = r.OrderID AND o.PaidAt IS NULL AND o.CancelledAt IS NULL
JOIN dbo.Discounts AS d ON d.DiscountID = r.DiscountID
OUTER APPLY (SELECT SUM(oi.Quantity) AS Units
             FROM dbo.OrderItems AS oi
             WHERE oi.OrderID = o.OrderID AND oi.IsVoided = 0
               AND (NOT EXISTS (SELECT 1 FROM dbo.DiscountMenuItems AS s WHERE s.DiscountID = d.DiscountID)
                    OR EXISTS (SELECT 1 FROM dbo.DiscountMenuItems AS s
                               WHERE s.DiscountID = d.DiscountID AND s.MenuItemID = oi.MenuItemID))) AS e
WHERE (EXISTS (SELECT 1 FROM dbo.DiscountMenuItems AS s WHERE s.DiscountID = d.DiscountID) AND e.Units IS NULL)
   OR (d.DiscountCategory = 2 AND ISNULL(e.Units, 0) < ISNULL(d.MinQuantity, 2147483647))
   OR (d.MinOrderAmount IS NOT NULL AND o.TotalAmount < d.MinOrderAmount)
ORDER BY o.OrderID;
