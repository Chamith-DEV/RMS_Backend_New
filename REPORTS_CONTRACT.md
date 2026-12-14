# Reports contract: weekly, monthly, yearly, transactions/paged

Not committed. Admin only (401 without a token, 403 for other roles). JSON is camelCase. Dates are
`yyyy-MM-dd` business dates (Asia/Colombo, honouring `BusinessDayStartHour`). Timestamps are UTC with no `Z`.
Money is a decimal number. Errors are `{ "message": string, "code": string }`.
Figure definitions: `REPORTS_DEFINITIONS.md`.

## Shared summary fields (weekly, monthly, yearly)

| Field | Meaning |
|---|---|
| `orderCount` | Distinct orders with a payment in the period. |
| `grossRevenue` | Σ(amount + discount − tax). Before discounts, excl. tax, **includes** the reservation fee. |
| `grossExFee` | `grossRevenue − reservationFeeTotal`. |
| `reservationFeeTotal` | Σ reservation fee. Untaxed. |
| `totalDiscount` | Σ discounts (item + order). |
| `totalTax` | Σ tax. |
| `netRevenue` | Σ payment amounts: grand total collected, **including tax and fee**. |
| `totalRefunds` | Σ refunds made in the period (by refund date). |
| `netRevenueAfterRefunds` | `netRevenue − totalRefunds`. |
| `averageOrderValue` | `netRevenue / orderCount` (0 when no orders). |
| `dineInCount`, `takeawayCount` | `orderCount` by order type. |
| `byPaymentMethod[]` | `{ paymentMethod: "Cash"\|"Card"\|"QR", count, totalAmount }`: payment rows, largest amount first. |

## GET /api/reports/sales/weekly

Parameters (use ONE form):
* `year` (int) + `week` (int, ISO week 1..52/53): Monday to Sunday.
* `date` (yyyy-MM-dd) + optional `weekStartsOn` (day name, default `Monday`): the week containing `date`.

Errors: `INVALID_PARAMETER` (week out of range; none of year/week/date given; bad `weekStartsOn`).

Response = shared summary fields plus:

| Field | Meaning |
|---|---|
| `year`, `week` | ISO year and week (of the start date when `date` is used). |
| `startDate`, `endDate` | First and last day of the week (7 days). |
| `dailyBreakdown[]` | One row per day that has a payment or a refund (see "Rows without sales" below). |

`dailyBreakdown[]` row: `date`, `orderCount`, `grossRevenue`, `grossExFee`, `reservationFeeTotal`,
`totalDiscount`, `totalTax`, `netRevenue`, `totalRefunds` (refunds made that day), `netRevenueAfterRefunds`,
`averageOrderValue`.

## GET /api/reports/sales/monthly

Parameters: `year` (int), `month` (1..12). Errors: `INVALID_PARAMETER`.

Response = shared summary fields plus `year`, `month`, and `dailyBreakdown[]` (same row as weekly).

## GET /api/reports/sales/yearly

Parameter: `year` (int).

Response = shared summary fields plus `year` and `monthlyBreakdown[]`: one row per month that has a payment or a
refund (see "Rows without sales" below): `month` (1..12), `orderCount`, `grossRevenue`, `grossExFee`, `reservationFeeTotal`,
`totalDiscount`, `totalTax`, `netRevenue`, `totalRefunds`, `netRevenueAfterRefunds`, `averageOrderValue`.

### Rows without sales (frontend note)

A day (or month) that has refunds but no payments **does get a row**, in date order. Such a row has
`orderCount = 0`, `netRevenue = 0` (and gross, discount, tax, fee, average all 0), `totalRefunds` = the refunds
made that day, and a **negative** `netRevenueAfterRefunds`. Typical cause: a refund today for yesterday's sale.
Do not assume `orderCount > 0`, and expect negative net values in charts. Rows for days that have sales are
unchanged. The rows' `totalRefunds` always add up to the period `totalRefunds`, and their other money columns
add up to the period totals. The same rule applies to `sales/trend` and `sales/trend/with-totals`.

## Staff performance (`staff/sales-performance` and `/with-totals`)

Row: `staffID`, `staffName`, `orderCount`, `totalRevenue`.
* Revenue is attributed to the **waiter who created the order**, not the cashier who took the payment.
* `orderCount` = orders created by that staff member with at least one payment in the range (unchanged).
* `totalRevenue` = Σ payments (Completed or Refunded) of those orders whose **payment date is inside the range**.
  An order paid partly outside the range is credited only the part paid inside.
* **Refunds are not subtracted** from staff revenue.
* The sum of all staff `totalRevenue` equals `netRevenue` of `sales/summary` (or the monthly report, etc.) for the
  same range. It can only differ if data changes between the two calls (a payment taken in between).

## GET /api/reports/sales/transactions/paged

Parameters:

| Name | Meaning |
|---|---|
| `startDate`, `endDate` | Required. Business dates by the order's paid time. Range at most 366 days. |
| `paymentMethod` | Optional: `Cash`, `Card` or `QR`. Orders with at least one payment by that method. |
| `staffId` | Optional. Staff who took the final payment. |
| `orderType` | Optional: `DineIn` or `Takeaway`. |
| `invoiceNumber` | Optional. Matched with `invoiceMatch`. |
| `invoiceMatch` | `contains` (default) or `exact`. |
| `page` | Default 1. |
| `pageSize` | Default 50, 1..200. |

Errors: `INVALID_DATE_RANGE`, `DATE_RANGE_TOO_LARGE`, `INVALID_PARAMETER`.

Response:

| Field | Meaning |
|---|---|
| `items[]` | The orders on this page, newest paid first. |
| `page`, `pageSize` | As requested. |
| `totalCount`, `totalPages` | All orders matching the filters. |
| `totals` | Sums over **all** matching orders, not only this page: `orderCount`, `subtotal`, `discountAmount`, `taxAmount`, `reservationFee`, `netAmount`, `totalRefunded`. |

`items[]` row:

| Field | Meaning |
|---|---|
| `orderID`, `dailyOrderNumber`, `orderBusinessDate` | Order id, the day's running number, its business day. |
| `invoiceNumber` | Invoice number. |
| `orderType`, `tableNumber` | `DineIn` or `Takeaway`; table number for dine-in. |
| `customerName` | Registered customer, if any. |
| `processedByStaffName`, `paymentDate` | Of the final payment (UTC). |
| `subtotal` | Frozen items total before discounts. |
| `discountAmount` | Item + order discounts. |
| `taxAmount` | Frozen tax. |
| `reservationFee` | Untaxed reservation fee. |
| `netAmount` | `subtotal − discountAmount + taxAmount + reservationFee`: the grand total. |
| `paymentMethod` | The single method, or `Split`. |
| `payments[]` | `{ paymentID, paymentMethod, amount, paymentDate }` for each payment. |
| `totalRefunded` | Σ refunds of the order's payments (any date). |
