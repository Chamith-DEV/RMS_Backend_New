/* ============================================================================
   REPORT_CROSSCHECK.sql      READ-ONLY.  NOT COMMITTED.  Run in SSMS.
   Compares the monthly report with the sum of the daily summaries, and the
   transactions report with the payments, for ONE month.  Contains only SELECTs
   (and a table variable); it changes nothing.

   EDIT the four values below.  They must equal the API's settings:
     @OffsetMinutes   Restaurant:TimeZoneId offset.  Asia/Colombo = 330 (UTC+05:30, no daylight saving).
     @StartHour       Restaurant:BusinessDayStartHour (0 if not set).
   Business date of a UTC time = CAST(DATEADD(MINUTE, @OffsetMinutes - @StartHour*60, utc) AS date)
   (the same rule as BusinessClock.ToBusinessDate).

   Definitions: REPORTS_DEFINITIONS.md.  A "payment" here = Completed (0) or Refunded (1).
   Expected result: every "Diff" column is 0, EXCEPT where the notes below say a difference is normal.
   ============================================================================ */

SET NOCOUNT ON;

DECLARE @Year          int = 2026;
DECLARE @Month         int = 11;
DECLARE @OffsetMinutes int = 330;
DECLARE @StartHour     int = 0;
DECLARE @Day           date = '2026-11-17';   -- section E: one fixed day (compare with GET /api/reports/sales/summary?date=...)

PRINT N'Server  : ' + @@SERVERNAME;
PRINT N'Database: ' + DB_NAME();

DECLARE @MonthStart date = DATEFROMPARTS(@Year, @Month, 1);
DECLARE @MonthEnd   date = EOMONTH(@MonthStart);
DECLARE @Shift int = @OffsetMinutes - @StartHour * 60;

-- Business-day range as UTC (half-open), identical to IBusinessClock.ToUtcRange
DECLARE @StartUtc datetime2 = DATEADD(MINUTE, -@OffsetMinutes, DATEADD(HOUR, @StartHour, CAST(@MonthStart AS datetime2)));
DECLARE @EndUtc   datetime2 = DATEADD(MINUTE, -@OffsetMinutes, DATEADD(HOUR, @StartHour, CAST(DATEADD(DAY, 1, @MonthEnd) AS datetime2)));
SELECT @StartUtc AS MonthStartUtc, @EndUtc AS MonthEndExclusiveUtc;

-- ---- per-day figures: what GET sales/summary?date=D returns for each day -------------------------
DECLARE @Daily TABLE (
    BusinessDate date PRIMARY KEY,
    OrderCount int, GrossRevenue decimal(18,2), TotalDiscount decimal(18,2), TotalTax decimal(18,2),
    NetRevenue decimal(18,2), ReservationFeeTotal decimal(18,2), TotalRefunds decimal(18,2));

INSERT INTO @Daily (BusinessDate, OrderCount, GrossRevenue, TotalDiscount, TotalTax, NetRevenue, ReservationFeeTotal, TotalRefunds)
SELECT d.BusinessDate,
       ISNULL(p.OrderCount, 0), ISNULL(p.GrossRevenue, 0), ISNULL(p.TotalDiscount, 0), ISNULL(p.TotalTax, 0),
       ISNULL(p.NetRevenue, 0), ISNULL(p.Fee, 0), ISNULL(r.TotalRefunds, 0)
FROM (
    SELECT CAST(DATEADD(MINUTE, @Shift, PaymentDate) AS date) AS BusinessDate FROM dbo.Payments
      WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc
    UNION
    SELECT CAST(DATEADD(MINUTE, @Shift, RefundDate) AS date) FROM dbo.Refunds
      WHERE RefundDate >= @StartUtc AND RefundDate < @EndUtc
) d
LEFT JOIN (
    SELECT CAST(DATEADD(MINUTE, @Shift, PaymentDate) AS date) AS BusinessDate,
           COUNT(DISTINCT OrderID)                          AS OrderCount,
           SUM(Amount + DiscountAmount - TaxAmount)         AS GrossRevenue,
           SUM(DiscountAmount) AS TotalDiscount, SUM(TaxAmount) AS TotalTax,
           SUM(Amount) AS NetRevenue, SUM(ReservationFee) AS Fee
    FROM dbo.Payments
    WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc
    GROUP BY CAST(DATEADD(MINUTE, @Shift, PaymentDate) AS date)
) p ON p.BusinessDate = d.BusinessDate
LEFT JOIN (
    SELECT CAST(DATEADD(MINUTE, @Shift, RefundDate) AS date) AS BusinessDate, SUM(Amount) AS TotalRefunds
    FROM dbo.Refunds WHERE RefundDate >= @StartUtc AND RefundDate < @EndUtc
    GROUP BY CAST(DATEADD(MINUTE, @Shift, RefundDate) AS date)
) r ON r.BusinessDate = d.BusinessDate;

-- ===== A. Monthly report figures (GET sales/monthly?year=Y&month=M) vs sum of the daily rows ======
;WITH Monthly AS (
    SELECT COUNT(DISTINCT OrderID) AS OrderCount,
           ISNULL(SUM(Amount + DiscountAmount - TaxAmount), 0) AS GrossRevenue,
           ISNULL(SUM(DiscountAmount), 0) AS TotalDiscount, ISNULL(SUM(TaxAmount), 0) AS TotalTax,
           ISNULL(SUM(Amount), 0) AS NetRevenue, ISNULL(SUM(ReservationFee), 0) AS ReservationFeeTotal
    FROM dbo.Payments
    WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc
), MonthlyRefunds AS (
    SELECT ISNULL(SUM(Amount), 0) AS TotalRefunds FROM dbo.Refunds WHERE RefundDate >= @StartUtc AND RefundDate < @EndUtc
), DailySum AS (
    SELECT SUM(OrderCount) AS OrderCount, SUM(GrossRevenue) AS GrossRevenue, SUM(TotalDiscount) AS TotalDiscount,
           SUM(TotalTax) AS TotalTax, SUM(NetRevenue) AS NetRevenue, SUM(ReservationFeeTotal) AS ReservationFeeTotal,
           SUM(TotalRefunds) AS TotalRefunds
    FROM @Daily
)
SELECT N'GrossRevenue'        AS Figure, m.GrossRevenue        AS Monthly, d.GrossRevenue        AS SumOfDaily, m.GrossRevenue - d.GrossRevenue AS Diff FROM Monthly m CROSS JOIN DailySum d
UNION ALL SELECT N'TotalDiscount',       m.TotalDiscount,       d.TotalDiscount,       m.TotalDiscount - d.TotalDiscount       FROM Monthly m CROSS JOIN DailySum d
UNION ALL SELECT N'TotalTax',            m.TotalTax,            d.TotalTax,            m.TotalTax - d.TotalTax                 FROM Monthly m CROSS JOIN DailySum d
UNION ALL SELECT N'NetRevenue',          m.NetRevenue,          d.NetRevenue,          m.NetRevenue - d.NetRevenue             FROM Monthly m CROSS JOIN DailySum d
UNION ALL SELECT N'ReservationFeeTotal', m.ReservationFeeTotal, d.ReservationFeeTotal, m.ReservationFeeTotal - d.ReservationFeeTotal FROM Monthly m CROSS JOIN DailySum d
UNION ALL SELECT N'GrossExFee',          m.GrossRevenue - m.ReservationFeeTotal, d.GrossRevenue - d.ReservationFeeTotal,
                                         (m.GrossRevenue - m.ReservationFeeTotal) - (d.GrossRevenue - d.ReservationFeeTotal) FROM Monthly m CROSS JOIN DailySum d
-- Refunds: period total (Monthly) vs the sum of the breakdown rows' refunds. @Daily includes refund-only days,
-- exactly like dailyBreakdown / sales/trend now do, so this Diff must be 0.
UNION ALL SELECT N'TotalRefunds (period vs sum of breakdown rows)', r.TotalRefunds, d.TotalRefunds, r.TotalRefunds - d.TotalRefunds FROM MonthlyRefunds r CROSS JOIN DailySum d
UNION ALL SELECT N'NetAfterRefunds',     m.NetRevenue - r.TotalRefunds, d.NetRevenue - d.TotalRefunds,
                                         (m.NetRevenue - r.TotalRefunds) - (d.NetRevenue - d.TotalRefunds) FROM Monthly m CROSS JOIN MonthlyRefunds r CROSS JOIN DailySum d
UNION ALL SELECT N'OrderCount (see B)',  m.OrderCount,          d.OrderCount,          m.OrderCount - d.OrderCount             FROM Monthly m CROSS JOIN DailySum d;
-- Money rows must have Diff = 0.  OrderCount Diff is <= 0 and is explained by section B.

-- ===== B. Orders paid on more than one business day (why OrderCount can differ) ===================
-- An order with partial payments on two days is counted once in EACH daily order count, but once in the month.
SELECT p.OrderID, COUNT(DISTINCT CAST(DATEADD(MINUTE, @Shift, p.PaymentDate) AS date)) AS DaysPaidOn,
       MIN(CAST(DATEADD(MINUTE, @Shift, p.PaymentDate) AS date)) AS FirstDay,
       MAX(CAST(DATEADD(MINUTE, @Shift, p.PaymentDate) AS date)) AS LastDay
FROM dbo.Payments p
WHERE p.PaymentStatus IN (0,1) AND p.PaymentDate >= @StartUtc AND p.PaymentDate < @EndUtc
GROUP BY p.OrderID
HAVING COUNT(DISTINCT CAST(DATEADD(MINUTE, @Shift, p.PaymentDate) AS date)) > 1;
-- Expected: (sum of daily OrderCount) - (monthly OrderCount) = Σ (DaysPaidOn - 1) over the rows above.

-- ===== C. Refund-only days (they DO appear in dailyBreakdown with orderCount 0) ===================
SELECT BusinessDate, TotalRefunds FROM @Daily WHERE OrderCount = 0 AND TotalRefunds <> 0;
-- Each of these must be a row in dailyBreakdown / sales/trend with orderCount 0, netRevenue 0,
-- totalRefunds = the amount above and a negative netRevenueAfterRefunds.

-- ===== D. By payment method: monthly report vs payments ===========================================
SELECT CASE PaymentMethod WHEN 0 THEN 'Cash' WHEN 1 THEN 'Card' WHEN 2 THEN 'QR' ELSE CAST(PaymentMethod AS varchar(10)) END AS PaymentMethod,
       COUNT(*) AS [Count], SUM(Amount) AS TotalAmount
FROM dbo.Payments
WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc
GROUP BY PaymentMethod ORDER BY TotalAmount DESC;
-- Compare with byPaymentMethod in GET sales/monthly and with GET sales/by-payment-method for the same month.

-- ===== E. One fixed day: GET sales/summary?date=@Day ==============================================
-- Same query as the API (BEFORE and AFTER this change the figures come from the same formulas).
DECLARE @DStart datetime2 = DATEADD(MINUTE, -@OffsetMinutes, DATEADD(HOUR, @StartHour, CAST(@Day AS datetime2)));
DECLARE @DEnd   datetime2 = DATEADD(DAY, 1, @DStart);
SELECT @Day AS [Date],
       (SELECT COUNT(DISTINCT OrderID) FROM dbo.Payments WHERE PaymentStatus IN (0,1) AND PaymentDate >= @DStart AND PaymentDate < @DEnd) AS OrderCount,
       (SELECT ISNULL(SUM(Amount + DiscountAmount - TaxAmount),0) FROM dbo.Payments WHERE PaymentStatus IN (0,1) AND PaymentDate >= @DStart AND PaymentDate < @DEnd) AS GrossRevenue,
       (SELECT ISNULL(SUM(DiscountAmount),0) FROM dbo.Payments WHERE PaymentStatus IN (0,1) AND PaymentDate >= @DStart AND PaymentDate < @DEnd) AS TotalDiscount,
       (SELECT ISNULL(SUM(TaxAmount),0)      FROM dbo.Payments WHERE PaymentStatus IN (0,1) AND PaymentDate >= @DStart AND PaymentDate < @DEnd) AS TotalTax,
       (SELECT ISNULL(SUM(Amount),0)         FROM dbo.Payments WHERE PaymentStatus IN (0,1) AND PaymentDate >= @DStart AND PaymentDate < @DEnd) AS NetRevenue,
       (SELECT ISNULL(SUM(Amount),0)         FROM dbo.Refunds  WHERE RefundDate >= @DStart AND RefundDate < @DEnd)                               AS TotalRefunds,
       (SELECT ISNULL(SUM(ReservationFee),0) FROM dbo.Payments WHERE PaymentStatus IN (0,1) AND PaymentDate >= @DStart AND PaymentDate < @DEnd) AS ReservationFeeTotal;
-- These columns must equal the JSON of GET /api/reports/sales/summary?date=@Day (the new fields
-- reservationFeeTotal / grossExFee / byPaymentMethod are additional; the old fields are unchanged).

-- ===== F. Transactions report totals vs payments (month, by order PaidAt) =========================
-- GET sales/transactions/paged lists ORDERS by Orders.PaidAt; the summaries count PAYMENTS by PaymentDate.
-- They agree except for orders whose payments or closing fall on different business days than PaidAt,
-- and orders with Subtotal NULL (legacy; the report then derives figures from the payments).
SELECT COUNT(*) AS Orders,
       SUM(CASE WHEN o.Subtotal IS NOT NULL
                THEN o.Subtotal - ISNULL(o.ItemDiscountTotal,0) - ISNULL(o.OrderDiscountTotal,0) + ISNULL(o.TaxAmount,0) + ISNULL(o.ReservationFee,0)
                ELSE pay.PaySum END) AS NetAmount_FromOrderSnapshot,
       SUM(pay.PaySum)              AS NetAmount_FromPayments,
       SUM(CASE WHEN o.Subtotal IS NULL THEN 1 ELSE 0 END) AS LegacyOrdersWithoutSnapshot
FROM dbo.Orders o
OUTER APPLY (SELECT ISNULL(SUM(Amount), 0) AS PaySum FROM dbo.Payments WHERE OrderID = o.OrderID) pay
WHERE o.PaidAt >= @StartUtc AND o.PaidAt < @EndUtc;
-- NetAmount_FromOrderSnapshot should equal NetAmount_FromPayments (and totals.netAmount of the API with
-- no filters).  A difference means an order whose payments do not add up to its frozen grand total.

-- ===== G. Staff performance total vs summary net revenue (same range = the month) =================
-- GET staff/sales-performance: orders (grouped by the CREATOR / waiter) with a payment in range; revenue =
-- payments of those orders made INSIDE the range.  The sum over all staff must equal the month's NetRevenue.
-- Refunds are not subtracted.  OldMethod_AllPayments is the previous behaviour (all payments of the order, any
-- date), shown only so you can see how much it differed; the "Diff" below must be 0 for the new method.
;WITH InRange AS (
    SELECT p.OrderID, SUM(p.Amount) AS PaidInRange
    FROM dbo.Payments p
    WHERE p.PaymentStatus IN (0,1) AND p.PaymentDate >= @StartUtc AND p.PaymentDate < @EndUtc
    GROUP BY p.OrderID
), PerStaff AS (
    SELECT o.CreatedByStaffID AS StaffID, COUNT(*) AS OrderCount,
           SUM(i.PaidInRange) AS TotalRevenue,
           SUM((SELECT ISNULL(SUM(Amount),0) FROM dbo.Payments WHERE OrderID = o.OrderID AND PaymentStatus IN (0,1))) AS OldMethod_AllPayments
    FROM InRange i JOIN dbo.Orders o ON o.OrderID = i.OrderID
    GROUP BY o.CreatedByStaffID
)
SELECT s.StaffID, st.Name, s.OrderCount, s.TotalRevenue, s.OldMethod_AllPayments
FROM PerStaff s LEFT JOIN dbo.Staff st ON st.StaffID = s.StaffID
ORDER BY s.TotalRevenue DESC;

SELECT (SELECT ISNULL(SUM(TotalRevenue),0) FROM (
            SELECT SUM(i.PaidInRange) AS TotalRevenue
            FROM (SELECT OrderID, SUM(Amount) AS PaidInRange FROM dbo.Payments
                  WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc GROUP BY OrderID) i
            JOIN dbo.Orders o ON o.OrderID = i.OrderID GROUP BY o.CreatedByStaffID) x) AS StaffTotal,
       (SELECT ISNULL(SUM(Amount),0) FROM dbo.Payments
         WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc) AS SummaryNetRevenue,
       (SELECT ISNULL(SUM(TotalRevenue),0) FROM (
            SELECT SUM(i.PaidInRange) AS TotalRevenue
            FROM (SELECT OrderID, SUM(Amount) AS PaidInRange FROM dbo.Payments
                  WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc GROUP BY OrderID) i
            JOIN dbo.Orders o ON o.OrderID = i.OrderID GROUP BY o.CreatedByStaffID) x)
       - (SELECT ISNULL(SUM(Amount),0) FROM dbo.Payments
           WHERE PaymentStatus IN (0,1) AND PaymentDate >= @StartUtc AND PaymentDate < @EndUtc) AS Diff;
-- Compare StaffTotal with totals.totalRevenue of GET staff/sales-performance/with-totals for the month.
