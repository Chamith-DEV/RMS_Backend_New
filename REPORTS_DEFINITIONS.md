# Report definitions (what each figure means)

Not committed. Use these words for labels in the frontend. All times are business dates in the restaurant's
time zone (Asia/Colombo, honouring `Restaurant:BusinessDayStartHour`): the same rule as the daily summary
(`IBusinessClock`). Admin only.

## Sales summary, weekly, monthly, yearly (`sales/summary`, `sales/weekly|monthly|yearly`)

Built from **payment rows** (status Completed or Refunded) whose `PaymentDate` falls in the period.
Only the closing payment of an order carries that order's discount, tax and reservation fee; earlier
partial payments carry zero for those, so sums over payments are not double counted.

| Field | Definition |
|---|---|
| `grossRevenue` | Σ(Amount + DiscountAmount − TaxAmount). Before discounts, excl. tax. **Includes the reservation fee.** |
| `grossExFee` | `grossRevenue − reservationFeeTotal`. Food and drink only. |
| `reservationFeeTotal` | Σ ReservationFee. Untaxed. |
| `totalDiscount` | Σ DiscountAmount (item and order discounts). |
| `totalTax` | Σ TaxAmount. |
| `netRevenue` | Σ Amount. **The grand total collected, including tax and reservation fee.** Not "ex-tax". |
| `totalRefunds` | Σ Refund.Amount with `RefundDate` in the period. **Refunds land on the day the refund was made**, not the day of the sale. |
| `netRevenueAfterRefunds` | `netRevenue − totalRefunds`. A day can be negative if it refunds more than it sold. |
| `orderCount` | Distinct orders with at least one payment in the period. |
| `averageOrderValue` | `netRevenue / orderCount`. |
| `dineInCount` / `takeawayCount` | `orderCount` split by order type. |
| `byPaymentMethod` | Payment rows per method: `count` (payment rows, not orders) and `amount`, largest first. |

* **Partial payments across days:** an order paid partly on Monday and finished on Tuesday counts in the
  `orderCount` of **both** days. A week/month total counts it once, so the period `orderCount` can be lower
  than the sum of its days. Money figures always add up exactly.
* **Voided items and cancelled orders** never reach a payment, so they are excluded. Item voids reduce the
  order total before it is paid.
* **Paid orders are frozen:** each payment stores the rate-based tax and discounts as they were when the order
  was closed. Later changes to the tax rate or discounts do not change old figures.
* **`dailyBreakdown` / `monthlyBreakdown` / `sales/trend`** list every day (month) that has a payment **or** a
  refund. A refund-only day has `orderCount` 0, zero sales and a negative `netRevenueAfterRefunds`. The rows'
  refunds add up to the period `totalRefunds`.
* **Weeks:** `year` + `week` is the ISO week (Monday to Sunday). `date` + `weekStartsOn` returns the week that
  contains `date`, starting on the given day (default Monday); `year`/`week` in that answer are the ISO
  year/week of the start date.

## Transactions (`sales/transactions/paged`; the old `sales/transactions` list is unchanged)

One row per **order** whose `PaidAt` (the moment it became fully paid) is in the range. Newest first.
This is orders by `PaidAt`; the summaries above are payments by `PaymentDate`, so the two can differ for an
order whose payments are spread over several days.

| Field | Definition |
|---|---|
| `subtotal`, `discountAmount`, `taxAmount`, `reservationFee`, `netAmount` | The order's frozen snapshot (`netAmount = subtotal − discount + tax + fee`). Legacy orders without a snapshot use their payment rows. |
| `paymentMethod` | The method, or `Split` when more than one was used. `payments` lists each. |
| `processedByStaffName`, `paymentDate` | Of the **final** payment. The `staffId` filter uses the same payment. |
| `totalRefunded` | Σ refunds of the order's payments (any date). |
| `totals` | Sum over **every** order matching the filters, not only the current page. |

## Lists with totals (`<route>/with-totals` → `{ items, totals }`)

`items` equals what the plain route returns. `totals`:

* **By category / best / worst selling:** revenue is `(UnitPrice + Σ modifier price × qty) × quantity − item
  discounts`, per non-voided item of orders paid in the range. **Order-level discounts and tax are not
  allocated to items**, so these revenues do not add up to net revenue. For best/worst, `quantitySold` and
  `revenue` in `totals` cover the items **shown**; the `range*` fields cover every item sold.
* **Staff performance:** revenue is attributed to the **waiter who created the order** (not the cashier).
  `orderCount` = orders created by that staff with a payment in range; `totalRevenue` = their orders' payments
  (Completed/Refunded) whose payment date is **inside the range**. **Refunds are not subtracted.** The total of
  all staff equals `netRevenue` of the summary for the same range; it differs only if data changes between calls.
* **Discounts given:** `OrderDiscounts` applied in the range (order-level), by category.
* **Voids:** `lostValue = UnitPrice × quantity` (**ignores modifiers**, unchanged).
  `lostValueWithModifiers = (UnitPrice + Σ modifier price × qty) × quantity`. Modifier-only difference:
  `lostValueWithModifiers − lostValue`.
* **Kitchen timing:** averages in `totals` are weighted by ticket count.
* **Sales trend:** `peakDate` is the day with the highest `netRevenue`.
