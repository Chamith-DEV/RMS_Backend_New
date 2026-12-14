# RMS API summary

Generated on 2026-11-12 by reading the code in `RMS.API/Controllers`, `RMS.API/Hubs`, `RMS.API/Program.cs`,
`RMS.Application/DTOs` and `RMS.Application/Services` on branch `fix/review-bugs`, including uncommitted changes.
Nothing was run and no endpoint was called. Statements marked *(framework)* describe standard ASP.NET Core
behaviour that follows from the code but was not verified by running it.

---

## 0. Conventions that apply everywhere

**JSON.** `AddControllers()` with default options: camelCase property names, case-insensitive on input, no
`JsonStringEnumConverter`. Every enum in requests and responses is therefore a plain `string` property on the DTO,
never a C# enum. `DateOnly` = `"yyyy-MM-dd"`, `TimeOnly` = `"HH:mm:ss"`, `DateTime` values are UTC.

**Error body shapes** (each endpoint below says which one it uses):

| Shape | JSON | Where it comes from |
|---|---|---|
| `ErrorDto` | `{ "message": "...", "code": "X" }`, where `code` may be `null` | `new ErrorDto {...}` in a controller or service |
| `{message}` | `{ "message": "..." }` (no `code` key) | `new { message = error }` in a controller |
| ProblemDetails | `{ "type", "title", "status", "traceId" }` (+ `"errors": {field: [..]}` for validation) | `NotFound()` / `BadRequest()` with no body, and automatic model validation *(framework)* |
| 401 | `{"message":"Authentication required. Please provide a valid token.","code":"UNAUTHORIZED"}` | JWT `OnChallenge`, Program.cs |
| 403 | `{"message":"You do not have permission to perform this action.","code":"FORBIDDEN"}` | JWT `OnForbidden`, Program.cs (role check failed) |
| 409 | `ErrorDto` code `CONCURRENCY_CONFLICT` (DbUpdateConcurrencyException) or `CONFLICT` (SQL deadlock 1205) | `GlobalExceptionHandler` |
| 500 | `ErrorDto` code `SERVER_ERROR` | `GlobalExceptionHandler`, for any unhandled exception (FK violations, unique-index violations, ...) |
| 499 | empty | client disconnected |

Every endpoint can additionally return 401, 403 (if it has roles), 409 `CONFLICT`/`CONCURRENCY_CONFLICT` and
500 `SERVER_ERROR`. These are not repeated below.

**Request validation *(framework)*.** Every controller has `[ApiController]` and every project has
`<Nullable>enable</Nullable>`. So every **non-nullable `string`** DTO property (and non-nullable `string` query
parameter) gets an implicit `[Required]`. A missing, `null`, `""` or whitespace-only value is rejected with a 400
ProblemDetails `errors` body **before** the service runs. A missing or empty JSON body on a body-bound action is
also a 400 ProblemDetails. Value-type properties (`int`, `decimal`, `bool`, `DateOnly`) are never implicitly
required: if omitted they take their C# default (`0`, `false`, `0001-01-01`) or the initializer shown.
"required" in the tables below means one of:
- **required** (framework): a non-nullable string, rejected if missing or blank.
- **required** (service): checked by the service, with the stated error.
- **default X**: a value type that falls back to X when omitted.

**Roles** (`RMS.API/Authorization/RoleNames.cs`): `Admin`, `Cashier`, `Waiter`, `Kitchen Staff`, `Storekeeper`.
Combined constants: `AdminOrCashier` = `Admin,Cashier`; `AdminCashierWaiter` = `Admin,Cashier,Waiter`;
`AdminOrKitchenStaff` = `Admin,Kitchen Staff`; `AdminCashierKitchen` = `Admin,Cashier,Kitchen Staff`;
`AdminOrStorekeeper` = `Admin,Storekeeper`. A method-level `[Authorize(Roles=...)]` is **added** to the controller
level one, so both must pass.

**Staff id** comes from the `NameIdentifier` claim (`int.Parse`), and the role from the `Role` claim.

---

## 1. Endpoints

Abbreviations: **Auth** = effective authorization. **Tx** = explicit DB transaction (`BeginTransactionAsync`).
**Lock** = `UPDLOCK, ROWLOCK` row lock. **Shift** = whether an open cashier shift is required.
Responses are 200 unless stated otherwise.

### 1.1 Auth — `AuthController` `[Route("api/auth")]`, no `[Authorize]` (anonymous)

| | |
|---|---|
| **POST /api/auth/login** | Auth: anonymous; `[EnableRateLimiting("LoginRateLimit")]` |
| Request body | `LoginRequestDto { username: string (required), password: string (required) }` |
| Success | `LoginResponseDto { token: string, expiresAt: DateTime (UTC), staff: StaffDto { staffID: int, name: string, username: string, roleName: string, isActive: bool } }` |
| Errors | 401 `{message}` "Invalid username or password." for an unknown user, a wrong password or an inactive account; 429 `{"message":"Too many login attempts. Please try again later.","code":"TOO_MANY_ATTEMPTS"}`; 400 ProblemDetails if a field is blank |
| Side effects | Writes a `LoginLog` row (Success or Failed, User-Agent as `DeviceInfo`). Always runs BCrypt, even for unknown usernames, so response timing doesn't reveal which usernames exist. |

### 1.2 Categories — `[Route("api/categories")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/categories | any logged-in | – | `MenuCategoryDto[]` | – |
| GET /api/categories/{id} | any logged-in | route `id:int` | `MenuCategoryDto` | 404 ProblemDetails |
| POST /api/categories | Admin | `CreateMenuCategoryDto { name: string (required) }` | **201** `MenuCategoryDto` (empty `menuItems`), Location header | – |
| PUT /api/categories/{id} | Admin | `UpdateMenuCategoryDto { name: string (required) }` | `MenuCategoryDto` (empty `menuItems`) | 404 ProblemDetails |
| DELETE /api/categories/{id} | Admin | route `id` | **204** | 400 `ErrorDto` `CATEGORY_HAS_ITEMS`; 404 ProblemDetails |

`MenuCategoryDto { categoryID: int, name: string, menuItems: MenuItemDto[] }`. No SignalR, no Tx.

### 1.3 Menu items — `[Route("api/menuitems")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/menuitems | any logged-in | – | `MenuItemDto[]` | – |
| GET /api/menuitems/available | any logged-in | – | `MenuItemDto[]` where `isAvailable` | – |
| GET /api/menuitems/{id} | any logged-in | route `id` | `MenuItemDto` | 404 ProblemDetails |
| POST /api/menuitems | Admin | `CreateMenuItemDto` | **201** `MenuItemDto` | 400 `ErrorDto` `INVALID_STATION` or `VALIDATION_ERROR` ("Name is required.", "Price cannot be negative."); 500 if `categoryID` doesn't exist or (categoryID, name) is a duplicate |
| PUT /api/menuitems/{id} | Admin | `UpdateMenuItemDto` | `MenuItemDto` | 404 ProblemDetails; 400 `ErrorDto` `INVALID_STATION` / `VALIDATION_ERROR` |
| PATCH /api/menuitems/{id}/toggle-availability | Admin, Cashier, Kitchen Staff | route `id` | `{message:"Availability toggled successfully."}` | 404 ProblemDetails |
| DELETE /api/menuitems/{id} | Admin | route `id` | **204** | 400 `ErrorDto` `MENU_ITEM_HAS_HISTORY`; 404 ProblemDetails |

- `CreateMenuItemDto` and `UpdateMenuItemDto`: `categoryID: int` (default 0, not validated), `name: string` (required), `description: string?`, `price: decimal` (≥ 0), `station: string` (default `"Kitchen"`, `Kitchen`/`Bar`), `isAvailable: bool` (create default `true`, update default `false`).
- `MenuItemDto { menuItemID: int, categoryID: int, categoryName: string, name: string, description: string?, price: decimal, station: string, isAvailable: bool, allowedModifiers: ModifierDto[] }`

### 1.4 Modifiers — `[Route("api/modifiers")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/modifiers | any logged-in | – | `ModifierDto[]` | – |
| POST /api/modifiers | Admin | `CreateModifierDto { name: string (required), extraPrice: decimal (≥0), station: string (default "Kitchen") }` | **200** `ModifierDto` | 400 `ErrorDto` `INVALID_STATION` / `VALIDATION_ERROR` |
| PUT /api/modifiers/{id} | Admin | `UpdateModifierDto` (same fields) | `ModifierDto` | 404 ProblemDetails; 400 `ErrorDto` as above |
| DELETE /api/modifiers/{id} | Admin | route `id` | **204** | 404 ProblemDetails; 500 if still referenced (no check) |
| POST /api/modifiers/link/menuitem/{menuItemId}/modifier/{modifierId} | Admin | route ints | `{message:"Modifier linked successfully."}` | 409 `{message}` "Modifier already linked to this item."; 500 if either id doesn't exist |
| DELETE /api/modifiers/link/menuitem/{menuItemId}/modifier/{modifierId} | Admin | route ints | **204** | 404 ProblemDetails |

`ModifierDto { modifierID: int, name: string, extraPrice: decimal, station: string }`

### 1.5 Tax — `[Route("api/tax")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/tax/current | any logged-in | – | `TaxSettingDto` | 404 `{message}` "No active tax rate configured." |
| GET /api/tax/history | Admin | – | `TaxSettingDto[]` (newest `effectiveFrom` first) | – |
| POST /api/tax | Admin | `SetTaxRateDto { name: string (required), rate: decimal (0–100, e.g. 10.00 = 10%) }` | `TaxSettingDto` | 400 `{message}` "Tax rate must be between 0 and 100." / "Tax setting name is required." |

`TaxSettingDto { taxSettingID: int, name: string, rate: decimal, isActive: bool, effectiveFrom: DateTime, deactivatedAt: DateTime?, createdByStaffName: string }`.
POST deactivates the current active row and inserts a new one in a single `SaveChanges`, with no Tx or lock.

### 1.6 Tables — `[Route("api/tables")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/tables | any logged-in | – | `RestaurantTableDto[]` | – |
| GET /api/tables/available | any logged-in | – | `RestaurantTableDto[]` with status Available | – |
| GET /api/tables/{id} | any logged-in | route `id` | `RestaurantTableDto` | 404 ProblemDetails |
| POST /api/tables | Admin | `CreateTableDto { tableNumber: string (required, unique), section: string? }` | **201** `RestaurantTableDto` (status Available) | 400 `{message}` "Table number 'X' already exists." |
| PUT /api/tables/{id} | Admin | `UpdateTableDto { tableNumber: string (required), section: string?, status: string (default "Available") }` | `RestaurantTableDto` | 400 `{message}` "Table not found.", duplicate number, "Invalid status. Use Available, Occupied, Reserved, or Cleaning."; 400 `ErrorDto` `TABLE_HAS_OPEN_ORDER`, `INVALID_TABLE_TRANSITION` |
| PATCH /api/tables/{id}/status | Admin, Cashier, Waiter | `UpdateTableStatusDto { status: string (required) }` | `RestaurantTableDto` | same as PUT, minus the duplicate check |
| DELETE /api/tables/{id} | Admin | route `id` | **204** | 400 `{message}` "Table not found.", "Cannot delete a table that is currently occupied.", "Cannot delete a table that has upcoming reservations."; 400 `ErrorDto` `TABLE_HAS_HISTORY` |

`RestaurantTableDto { tableID: int, tableNumber: string, section: string?, status: string }`. No SignalR broadcast for table changes.

### 1.7 Customers — `[Route("api/customers")]`, `[Authorize(Roles = "Admin,Cashier,Waiter")]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/customers | Admin, Cashier, Waiter | query `search: string?` (optional; case-insensitive on name/email, contains on phone) | `CustomerDto[]` ordered by name | – |
| GET /api/customers/{id} | same | route `id` | `CustomerDetailDto` (last 10 orders and reservations) | 404 ProblemDetails |
| GET /api/customers/by-phone | same | query `phone: string` (required; trimmed exact match) | `CustomerDto` | 400 `{message}` "Phone number is required." (or ProblemDetails if missing); 404 `{message}` "No customer found with this phone number." |
| POST /api/customers | same | `CreateCustomerDto { name: string (required), email: string?, phone: string (required, unique) }` | **201** `CustomerDto` | 400 `{message}` "Customer name is required.", "Phone number is required.", "A customer with this phone number already exists." |
| PUT /api/customers/{id} | same | `UpdateCustomerDto` (same fields) | `CustomerDto` | 400 `{message}` "Customer not found.", name/phone required, "Another customer with this phone number already exists." |
| GET /api/customers/{id}/orders | same | route `id` | `CustomerOrderSummaryDto[]` (an unknown id gives `[]`) | – |
| GET /api/customers/{id}/reservations | same | route `id` | `CustomerReservationSummaryDto[]` (an unknown id gives `[]`) | – |

- `CustomerDto { customerID: int, name: string, email: string?, phone: string, createdAt: DateTime, totalOrders: int, totalReservations: int, totalSpent: decimal, lastVisit: DateTime? }`
- `CustomerDetailDto`: `CustomerDto` + `recentOrders: CustomerOrderSummaryDto[]` + `recentReservations: CustomerReservationSummaryDto[]`
- `CustomerOrderSummaryDto { orderID: int, dailyOrderNumber: int, orderBusinessDate: DateOnly, orderType: "DineIn"|"Takeaway", tableNumber: string?, totalAmount: decimal, isPaid: bool, status: "Cancelled"|"Paid"|"Open", invoiceNumber: string?, orderDateTime: DateTime }`
- `CustomerReservationSummaryDto { reservationID: int, tableNumber: string?, reservationDate: DateOnly, reservationTime: TimeOnly, status: string, reservationFee: decimal, createdAt: DateTime }`

### 1.8 Discounts — `[Route("api/discounts")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/discounts | any logged-in | – | `DiscountDto[]` | – |
| GET /api/discounts/{id:int} | any logged-in | route `id:int` | `DiscountDto` | 404 ProblemDetails |
| POST /api/discounts | Admin | `CreateDiscountDto` | **200** `DiscountDto` | 400 `{message}`: see the list after this table |
| PUT /api/discounts/{id:int} | Admin | `UpdateDiscountDto` | `DiscountDto` | 404 ProblemDetails; 400 `{message}` as for POST |
| PATCH /api/discounts/{id:int}/toggle-active | Admin | route `id` | `DiscountDto` | 404 ProblemDetails |
| DELETE /api/discounts/{id:int} | Admin | route `id` | **204** | 404 ProblemDetails; 400 `{message}` "Cannot delete a discount that has been applied to orders." / "... to order items." |

POST and PUT validation messages:
- "Valid To date cannot be earlier than Valid From date."
- "Invalid discount category. Use Seasonal, BankCard, Quantity, or Manual."
- "Invalid discount type. Use Percentage or FixedAmount."
- "Discount value must be greater than zero."
- "A percentage discount cannot exceed 100."

`CreateDiscountDto` fields:
- `name: string` (required)
- `discountCategory: string` (required: Seasonal/BankCard/Quantity/Manual)
- `discountType: string` (required: Percentage/FixedAmount)
- `value: decimal` (> 0, ≤ 100 if Percentage)
- `validFrom: DateOnly?`, `validTo: DateOnly?` (validTo ≥ validFrom)
- `isActive: bool` (default `true`)
- `bankName: string?`
- `minQuantity: int?`
- `minOrderAmount: decimal?`

`UpdateDiscountDto` has the same fields, but `isActive` defaults to `false` if omitted.

`DiscountDto` adds `discountID: int` and `isExpired: bool` (validTo < today's business date).
Seasonal discounts are not forced to have dates at creation; they just never qualify without them.

### 1.9 Orders — `[Route("api/orders")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors | Side effects |
|---|---|---|---|---|---|
| GET /api/orders/active | any logged-in | query `orderType: string?` (`DineIn`/`Takeaway`, case-insensitive; **any other value is ignored**), `tableId: int?`, `date: DateOnly?` (business date, filtered by the `orderDateTime` UTC range) | `OrderDto[]` that are unpaid and not cancelled, newest first | – | – |
| GET /api/orders/{id} | any logged-in | route `id` | `OrderDto` | 404 ProblemDetails | – |
| GET /api/orders/table/{tableId} | any logged-in | route `tableId` | latest unpaid, uncancelled `OrderDto` on the table | 404 `{message}` "No active order for this table." | – |
| POST /api/orders/dinein | Admin, Cashier, Waiter | `CreateDineInOrderDto` | **201** `OrderDto` | 400 `ErrorDto`: "Table N not found." (code null), `TABLE_NOT_AVAILABLE`, `RESERVATION_NOT_LINKABLE` (not found / not checked in / different table / already has an order), "Customer N not found." (code null) | Daily order number allocated (no Tx); then Tx + reservation row Lock; conditional table claim → Occupied; **OrderHub `OrderCreated`** (OrderDto) |
| POST /api/orders/takeaway | Admin, Cashier, Waiter | `CreateTakeawayOrderDto { customerID: int? }` | **201** `OrderDto` | 400 `{message}` "Customer N not found." | Daily order number; no Tx; **OrderHub `OrderCreated`** |
| POST /api/orders/{id}/items | Admin, Cashier, Waiter | body is a **JSON array** of `AddOrderItemDto` | `OrderDto` | 400 `ErrorDto` `INVALID_ITEM` (also used for "Order not found."), `ORDER_CANCELLED`, `ORDER_ALREADY_PAID` | Tx + order Lock; recalculates total and discounts; **OrderHub `OrderItemsAdded`** (OrderDto) |
| PATCH /api/orders/{orderId}/items/{itemId}/void | Admin, Cashier, Waiter | `VoidOrderItemDto { reason: string (required) }` | `{message:"Item voided successfully."}` | 400 `ErrorDto` `ORDER_CANCELLED`, `ALREADY_VOIDED`, `ORDER_ALREADY_PAID`, `NOT_FOUND`, `VOID_EXCEEDS_PAID_AMOUNT`, `VOID_ERROR` | Tx + order Lock. An item not yet sent to the kitchen is **hard-deleted** (and the reason discarded); one already sent is soft-voided. **OrderHub `OrderItemVoided`** (OrderDto). **KitchenHub `TicketItemVoided`** (KitchenTicketDto) to each affected station. |
| POST /api/orders/{id}/cancel | Admin, Cashier | `CancelOrderDto { reason: string? (optional, trimmed, ≤500) }` | `OrderDto` | 400 `ErrorDto` `REASON_TOO_LONG`, `ORDER_CANCELLED`, `ORDER_HAS_PAYMENTS`; **404** `ErrorDto` `NOT_FOUND` | Tx + order Lock; non-Ready KOTs → Cancelled; dine-in table → Available when no other active order is on it; with server printing, cancellation slips are queued in the same Tx; **OrderHub `OrderCancelled`** (OrderDto); **KitchenHub `TicketUpdated`** (KitchenTicketDto) per cancelled ticket, sent to group = station |
| POST /api/orders/{id}/send-to-kitchen | Admin, Cashier, Waiter | route `id` | `{ message: "N ticket(s) sent to kitchen.", tickets: KitchenTicketDto[] }` | 400 `ErrorDto` `ORDER_CANCELLED`; 400 `{message}` "Order not found.", "Takeaway orders must be fully paid before sending to kitchen.", "No new items to send to kitchen." | Tx + order Lock; one KOT per station with a daily KOT number allocated inside the Tx; **KitchenHub `NewTicket`** (KitchenTicketDto) to group = station |

Request DTOs:
- `CreateDineInOrderDto { tableID: int (default 0), customerID: int?, reservationID: int? }`
- `AddOrderItemDto` fields:
  - `menuItemID: int`
  - `quantity: int` (default 1, must be > 0)
  - `specialInstructions: string?`
  - `modifiers: AddOrderItemModifierDto[]` (default `[]`), each `{ modifierID: int, quantity: int (default 1, > 0) }`

  The menu item must exist and be available. Each modifier must exist and be linked to that menu item. An empty array is accepted, saves nothing, and still broadcasts.

`OrderDto` fields:
- `orderID: int`, `dailyOrderNumber: int`, `orderBusinessDate: DateOnly`
- `orderType: "DineIn"|"Takeaway"`, `tableNumber: string?`
- `customerID: int?`, `customerName: string?`
- `createdByStaffID: int`, `createdByStaffName: string`, `orderDateTime: DateTime`
- `totalAmount: decimal`: the **pre-tax, pre-discount subtotal while open**; the GrandTotal snapshot once paid
- `isPaid: bool`, `amountPaid: decimal` (sum of Completed + Refunded payments; refunds not subtracted)
- `isCancelled: bool`, `cancelReason: string?`
- `invoiceNumber: string?` (null until the first payment), `paidAt: DateTime?`
- `items: OrderItemDto[]`, `kitchenTickets: KitchenTicketSummaryDto[]`

Nested DTOs:
- `OrderItemDto { orderItemID: int, menuItemID: int, menuItemName: string, station: string, quantity: int, unitPrice: decimal, specialInstructions: string?, createdAt: DateTime, isVoided: bool, voidReason: string?, sentToKitchen: bool, modifiers: OrderItemModifierDto[] }`
- `OrderItemModifierDto { modifierID: int, modifierName: string, station: string, quantity: int, priceAtOrder: decimal }`
- `KitchenTicketSummaryDto { kotid: int, station: string, status: string, sentAt: DateTime }`. The JSON key is `kotid`, from C# `KOTID` camel-cased *(framework)*.

### 1.10 Payments — `[Route("api/payments")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors | Side effects |
|---|---|---|---|---|---|
| GET /api/payments/order/{orderId}/bill | any logged-in | route `orderId` | `BillPreviewDto` | 400 `{message}` "Order not found." | read-only |
| GET /api/payments/order/{orderId}/available-discounts | any logged-in | route `orderId` | `AvailableDiscountDto[]` (unknown order gives `[]`) | – | read-only |
| POST /api/payments/order/{orderId}/apply-discount | Admin, Cashier | `ApplyDiscountDto { discountID: int }` | `BillPreviewDto` | 400 `ErrorDto` `DISCOUNT_EXPIRED`, `ORDER_CANCELLED`, `ORDER_ALREADY_PAID`, `DISCOUNT_ALREADY_APPLIED`, `DISCOUNT_EXCEEDS_PAID_AMOUNT`, `DISCOUNT_NOT_APPLICABLE` (covers every other message, including "Order not found." and "Discount not found.") | Tx + order Lock; recalculates all discounts |
| POST /api/payments/items/{orderItemId}/apply-item-discount | Admin, Cashier | `ApplyDiscountDto { discountID: int }` | `BillPreviewDto` | same codes as above (a voided item or unknown item gives `DISCOUNT_NOT_APPLICABLE`) | Tx + order Lock |
| DELETE /api/payments/applied-discount/{orderDiscountId} | Admin, Cashier | route id | **204** | 400 `ErrorDto` `ORDER_CANCELLED`, `ORDER_ALREADY_PAID`, `NOT_FOUND`, `DISCOUNT_EXCEEDS_PAID_AMOUNT`, `DISCOUNT_ERROR` | Tx + order Lock |
| DELETE /api/payments/applied-item-discount/{orderItemDiscountId} | Admin, Cashier | route id | **204** | same as above | Tx + order Lock |
| POST /api/payments/order/{orderId}/pay | Admin, Cashier | `ProcessPaymentDto` | `PaymentDto` (`orderFullyPaid: true`, `remainingAmount: 0`) | see "Payment errors" below | Tx + order Lock; invoice number (first payment only); table → Cleaning; reservation CheckedIn → Completed; **OrderHub `OrderPaid`** |
| POST /api/payments/order/{orderId}/pay-partial | Admin, Cashier | `ProcessPartialPaymentDto` | `PaymentDto` | see "Payment errors"; also "Payment amount must be greater than zero." and "Payment amount exceeds the remaining balance of X." | Tx + order Lock; invoice number on the first payment; if it closes the order, same side effects as `/pay` and **`OrderPaid`**, otherwise **OrderHub `OrderPartiallyPaid`** |
| POST /api/payments/refund | Admin, Cashier | `CreateRefundDto { paymentID: int, amount: decimal (> 0), reason: string? }` | `RefundDto` | 400 `ErrorDto` `SHIFT_REQUIRED`, `INVALID_REFUND_AMOUNT`, `NOT_FOUND`, `INVALID_PAYMENT_STATUS`, `REFUND_EXCEEDS_AMOUNT`, `REFUND_ERROR` | Tx + payment Lock; payment → Refunded when the cumulative refund equals the amount. **Shift**: required for role Cashier. No SignalR. |

**Payment errors** (`PaymentError`, used by both pay endpoints):
- 409 `ErrorDto` `PAYMENT_CONFLICT` (deadlock)
- 400 `ErrorDto` `ORDER_CANCELLED`
- 400 `ErrorDto` `SHIFT_REQUIRED`, "Open a shift before taking payments.", returned when the caller has role Cashier and no open shift. Admin can pay without a shift; `ShiftID` is then null.
- Everything else is 400 `{message}`:
  - "Invalid payment method. Use Cash, Card, or QR."
  - "Staff member N not found." (bad `collectedByStaffID`)
  - "Order not found."
  - "This order has already been fully paid."
  - "There are no billable items on this order."

Payment request DTOs:
- `ProcessPaymentDto { paymentMethod: string (required: Cash/Card/QR), bankName: string? (**accepted but never used**), collectedByStaffID: int? (must exist) }`. It has no amount; the server charges the full remaining balance.
- `ProcessPartialPaymentDto { amount: decimal (rounded to 2 dp, > 0, ≤ remaining), paymentMethod: string (required), collectedByStaffID: int? }`. It has no `bankName`.

Response DTOs:
- `BillPreviewDto { orderID, subtotal, discountAmount (item + order), taxRate, taxAmount, reservationFee, grandTotal, totalAlreadyPaid, remainingAmount: decimal; taxSettingName: string; appliedDiscounts: AppliedDiscountDto[]; itemDiscounts: AppliedItemDiscountDto[] }`. `appliedDiscounts` holds order-level discounts, `itemDiscounts` item-level ones on non-voided items.
- `AppliedDiscountDto { discountID: int, name: string, amountApplied: decimal, orderDiscountID: int }`
- `AppliedItemDiscountDto { orderItemDiscountID: int, orderItemID: int, menuItemName: string, discountID: int, name: string, amountApplied: decimal }`
- `AvailableDiscountDto { discountID: int, name: string, discountCategory: string, discountType: string, value: decimal }`
- `PaymentDto` fields:
  - `paymentID: int`, `orderID: int`
  - `amount`, `taxAmount`, `discountAmount`, `reservationFee`: decimal (the last three are 0 on non-closing partial payments)
  - `paymentMethod: string`, `paymentStatus: string`, `invoiceNumber: string`
  - `processedByStaffName: string`, `collectedByStaffName: string?`
  - `paymentDate: DateTime`, `orderFullyPaid: bool`, `remainingAmount: decimal`
- `RefundDto { refundID: int, paymentID: int, amount: decimal, reason: string?, approvedByStaffName: string, refundDate: DateTime }`

### 1.11 Kitchen — `[Route("api/kitchen")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors | Side effects |
|---|---|---|---|---|---|
| GET /api/kitchen/tickets | any logged-in | query `station: string` (default `"Kitchen"`) | `KitchenTicketDto[]` (all statuses, newest first) | 400 `ErrorDto` `INVALID_STATION` | – |
| GET /api/kitchen/tickets/active | any logged-in | query `station` (default `"Kitchen"`) | `KitchenTicketDto[]` with status New/Accepted, oldest first | 400 `ErrorDto` `INVALID_STATION` | – |
| PATCH /api/kitchen/tickets/{id}/accept | Admin, Kitchen Staff | route `id` | `KitchenTicketDto` | 400 `{message}` "Ticket not found.", "Ticket is already 'X'." | New → Accepted; **KitchenHub `TicketUpdated`** to group = station. No Tx or lock. |
| PATCH /api/kitchen/tickets/{id}/ready | Admin, Kitchen Staff | route `id` | `KitchenTicketDto` | 400 `{message}` "Ticket not found.", "Ticket is already marked Ready.", "Ticket was cancelled.", "Ticket must be Accepted before it can be marked Ready." | Accepted → Ready; **KitchenHub `TicketUpdated`** |
| GET /api/kitchen/tickets/{id}/pdf | any logged-in | query `format: string` (default `"Thermal80mm"`; Thermal80mm/Thermal58mm/A4), `isReprint: bool` (default false) | `application/pdf`, file `KOT-{kot:D3}_ORDER-{order:D4}[_REPRINT]_{format}.pdf` | 404 `{message}` "Kitchen ticket not found."; 400 `{message}` "Invalid format. Use Thermal80mm, Thermal58mm, or A4." | – |

`KitchenTicketDto` fields:
- `kotid: int`, `dailyKOTNumber: int`, `kotBusinessDate: DateOnly` (JSON keys camel-cased by the framework)
- `orderID: int`, `dailyOrderNumber: int`, `orderType: string`, `tableNumber: string?`
- `station: string`, `status: string`
- `sentAt: DateTime`, `acceptedAt: DateTime?`, `readyAt: DateTime?`, `acceptedByStaffName: string?`
- `items: KitchenTicketItemDto[]`

`KitchenTicketItemDto { orderItemID: int, menuItemName: string, quantity: int, specialInstructions: string?, isVoided: bool, modifiers: string[] }`. Each modifier string is `"Name xQty"`.

### 1.12 Receipts — `[Route("api/receipts")]`, `[Authorize]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/receipts/{paymentId} | any logged-in | route `paymentId` | `ReceiptDto` | 400 `{message}` "Payment not found.", "Receipt is only available for completed payments.", "Order not found." |
| GET /api/receipts/{paymentId}/pdf | any logged-in | query `format` (default `"Thermal80mm"`) | `application/pdf`, file `{invoiceNumber}_{format}.pdf` | as above + 400 `{message}` invalid format |
| GET /api/receipts/{paymentId}/print | any logged-in | query `format` (default `"Thermal80mm"`) | same as `/pdf` | same |

`ReceiptDto` fields:
- `receiptID` (= paymentID), `invoiceNumber`, `issuedAt`, `restaurantName` (constant `"My Restaurant"`)
- `orderID`, `orderType`, `tableNumber?`, `orderDateTime`, `customerName?`
- `processedByStaffName`, `collectedByStaffName?`
- `lineItems: ReceiptLineItemDto[]`
- `subtotal`, `discountAmount`, `taxRate`, `taxAmount`, `reservationFee`, `grandTotal`
- `discounts: ReceiptDiscountDto[]`
- `paymentMethod`, `paymentStatus`
- `refunds: ReceiptRefundDto[]`, `totalRefunded`, `netPaid` (= this payment's amount − its refunds)
- `dailyOrderNumber`, `orderBusinessDate`
- `paymentAmount`, `splitPaymentCount`, `splitPaymentIndex` (1-based), `amountPaidToDate`, `remainingBalance`, `orderFullyPaid`

Nested receipt DTOs:
- `ReceiptLineItemDto { menuItemName, station, quantity, unitPrice, lineTotal, itemDiscount, isVoided, modifiers: ReceiptModifierDto[] { name, quantity, priceAtOrder } }`
- `ReceiptDiscountDto { name, amountApplied }`
- `ReceiptRefundDto { refundID, amount, reason?, approvedByStaffName, refundDate }`

### 1.13 Reservations — `[Route("api/reservations")]`, `[Authorize(Roles = "Admin,Cashier")]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/reservations | Admin, Cashier | – | `ReservationDto[]` by date and time | – |
| GET /api/reservations/today | Admin, Cashier | – | `ReservationDto[]` for today's business date, excluding Cancelled and NoShow | – |
| GET /api/reservations/{id} | Admin, Cashier | route `id` | `ReservationDto` | 404 ProblemDetails |
| POST /api/reservations | Admin, Cashier | `CreateReservationDto` | **201** `ReservationDto` (status Confirmed) | 400 `{message}`: see the list after this table |
| PUT /api/reservations/{id} | Admin, Cashier | `UpdateReservationDto { tableID: int, reservationDate: DateOnly, reservationTime: TimeOnly }` | `ReservationDto` | 400 `{message}` "Reservation not found.", "Cannot update a reservation with status 'X'.", the 2-hour conflict; 500 if `tableID` doesn't exist |
| PATCH /api/reservations/{id}/checkin | Admin, Cashier | route `id` | `{message:"Customer checked in successfully."}` | 400 `{message}` "Reservation not found.", "Cannot check in a reservation with status 'X'." |
| PATCH /api/reservations/{id}/cancel | Admin, Cashier | route `id` | `{message:"Reservation cancelled."}` | 400 `ErrorDto` `NOT_FOUND`, `INVALID_RESERVATION_STATUS` (Confirmed only) |
| PATCH /api/reservations/{id}/noshow | Admin, Cashier | route `id` | `{message:"Reservation marked as no-show."}` | 400 `ErrorDto` `NOT_FOUND`, `INVALID_RESERVATION_STATUS` (Confirmed only) |
| GET /api/reservations/customer | Admin, Cashier | query `phone: string` (required) | `CustomerDto` (**the totals fields are always 0/null here**) | 404 `{message}` "No customer found with that phone number." |

POST validation messages:
- "Either ExistingCustomerID or NewCustomer must be provided."
- "Table N not found."
- "Reservation fee cannot be negative."
- "That table already has a reservation within 2 hours of this time slot."
- "Customer N not found."
- customer-creation errors

Reservation request fields:
- `CreateReservationDto` fields:
  - `existingCustomerID: int?`
  - `newCustomer: CreateCustomerDto?`
  - `tableID: int`
  - `reservationDate: DateOnly`, `reservationTime: TimeOnly`
  - `reservationFee: decimal` (default 0, ≥ 0)

  One of `existingCustomerID` and `newCustomer` is required; `existingCustomerID` wins if both are sent.

Reservation response fields:
- `ReservationDto` fields:
  - `reservationID`, `customerID`, `customerName`, `customerPhone`
  - `tableID`, `tableNumber`, `section?`
  - `createdByStaffID`, `createdByStaffName`
  - `reservationDate`, `reservationTime`, `status`, `reservationFee`, `createdAt`

No reservation endpoint uses a Tx. Check-in sets the table to Occupied unconditionally.

### 1.14 Shifts — `[Route("api/shifts")]`, `[Authorize(Roles = "Admin,Cashier")]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| POST /api/shifts/open | Admin, Cashier | `OpenShiftDto { openingCash: decimal (≥ 0), notes: string? }` | `CashierShiftDto` | 400 `{message}` "You already have an open shift. Close your current shift before opening a new one.", "Opening cash cannot be negative." |
| POST /api/shifts/{shiftID}/close | Admin, Cashier (owner or Admin) | `CloseShiftDto { closingCash: decimal (≥ 0), notes: string?, differenceReason: string? (≤ 500) }` | `CashierShiftDto` | **403** `ErrorDto` `NOT_SHIFT_OWNER`; 400 `ErrorDto`: `SHIFT_NOT_FOUND`, `CASH_DIFFERENCE_REASON_REQUIRED` ("Cash difference is -200.00. Enter a reason to close the shift."); `code: null` for "This shift is already closed.", "Closing cash cannot be negative.", reason too long |
| GET /api/shifts/{shiftID}/close-preview | Admin, Cashier (owner or Admin) | query `closingCash: decimal` | `ShiftClosePreviewDto { expectedCash, closingCash, cashDifference: decimal, reasonRequired: bool }` | **404** `ErrorDto` `SHIFT_NOT_FOUND`; **403** `ErrorDto` `NOT_SHIFT_OWNER`; 400 `ErrorDto` already closed / negative cash |
| GET /api/shifts/current | Admin, Cashier | – | caller's open `CashierShiftDto` | 404 `{message}` "No open shift found for this staff member." |
| GET /api/shifts/{shiftID} | Admin (any shift), Cashier (own only) | route | `CashierShiftDto` | 404 ProblemDetails (also when a Cashier asks for someone else's shift) |
| GET /api/shifts/history | Admin (all), Cashier (own) | query `startDate: DateOnly?`, `endDate: DateOnly?` (filters by `openedAt` within the business-day range) | `CashierShiftDto[]` (newest first) | – |
| POST /api/shifts/{shiftID}/cash-movement | Admin, Cashier (owner or Admin) | `RecordCashMovementDto { direction: string (required: In/Out), amount: decimal (> 0), reason: string (required) }` | `CashMovementDto` | **403** `ErrorDto` `NOT_SHIFT_OWNER`; 400 `{message}` "Shift not found.", "Cannot record cash movement on a closed shift.", "Invalid direction. Use 'In' or 'Out'.", "Amount must be greater than zero.", "A reason is required for cash movements." |

On close, a blank `differenceReason` falls back to a non-blank `notes` value. Both close and preview use the same
`LoadShiftForCloseAsync` + `CalculateCloseFigures`. Preview reads with `AsNoTracking` and never saves.

`CashierShiftDto` fields:
- `shiftID`, `staffID`, `staffName`
- `openedAt`, `closedAt?`
- `openingCash`, `closingCash?`, `expectedCash?`, `cashDifference?`
- `status: "Open"|"Closed"`, `notes?`, `differenceReason?`
- `totalCashSales`, `totalCardSales`, `totalQRSales`, `totalSales`
- `totalCashIn`, `totalCashOut`, `totalCashRefunds`, `totalRefunds`
- `cashMovements: CashMovementDto[]`

`CashMovementDto { cashMovementID, shiftID, direction, amount, reason, recordedByStaffName, recordedAt }`

No shift endpoint uses a Tx. Open relies on the filtered unique index `(StaffID) WHERE Status = 0`.

### 1.15 Expenses — `[Route("api/expenses")]`, `[Authorize(Roles = "Admin,Cashier")]`

| Method + route | Auth | Request | Success | Errors |
|---|---|---|---|---|
| GET /api/expenses/categories | Admin, Cashier | – | `ExpenseCategoryDto[]` (totals exclude voided expenses) | – |
| POST /api/expenses/categories | Admin | `CreateExpenseCategoryDto { name: string (required, unique case-insensitive), description: string? }` | `ExpenseCategoryDto` | 400 `{message}` "Category name is required.", "An expense category with this name already exists." |
| PATCH /api/expenses/categories/{id}/toggle | Admin | route `id` | `ExpenseCategoryDto` | 400 `{message}` "Expense category not found." |
| GET /api/expenses | Admin, Cashier | query `startDate: DateOnly?`, `endDate: DateOnly?`, `categoryID: int?`, `includeVoided: bool` (default false) | `ExpenseDto[]` | – |
| GET /api/expenses/{id} | Admin, Cashier | route `id` | `ExpenseDto` (voided ones too) | 404 ProblemDetails |
| POST /api/expenses | Admin, Cashier | `CreateExpenseDto` | **201** `ExpenseDto` | 400 `{message}` "Expense amount must be greater than zero.", "Description is required.", "Payment method is required.", "Expense category not found or inactive." |
| PUT /api/expenses/{id} | Admin | `UpdateExpenseDto` (same fields as create) | `ExpenseDto` | 400 `ErrorDto`: `EXPENSE_VOIDED`; `code: null` for "Expense not found." and the create validations |
| PATCH /api/expenses/{id}/void | Admin | body `VoidExpenseDto { reason: string? }`; a body is required, `{}` is enough | `ExpenseDto` | 400 `{message}` "Expense not found.", "This expense has already been voided." |
| GET /api/expenses/summary | Admin | query `startDate: DateOnly`, `endDate: DateOnly` (not validated) | `ExpenseSummaryDto { startDate, endDate, totalExpenses: decimal, expenseCount: int, byCategory: ExpenseByCategoryDto[] { categoryName, count, totalAmount } }` | – |

- `CreateExpenseDto` and `UpdateExpenseDto`: `expenseCategoryID: int`, `amount: decimal`, `expenseDate: DateOnly`, `description: string` (required), `paymentMethod: string` (required, **free text, not an enum**), `reference: string?`.
- `ExpenseDto` fields:
  - `expenseID`, `expenseCategoryID`, `categoryName`, `createdByStaffName`
  - `amount`, `expenseDate`, `description`, `paymentMethod`, `reference?`
  - `createdAt`, `updatedAt?`
  - `isVoided`, `voidedAt?`, `voidedByStaffName?`, `voidReason?`
- `ExpenseCategoryDto { expenseCategoryID, name, description?, isActive, totalExpenses: int, totalAmount: decimal }`

### 1.16 Inventory — `[Route("api/inventory")]`, `[Authorize(Roles = "Admin,Storekeeper")]` (every action)

| Method + route | Request | Success | Errors | Side effects |
|---|---|---|---|---|
| GET /api/inventory/suppliers | – | `SupplierDto[]` | – | – |
| POST /api/inventory/suppliers | `CreateSupplierDto { name: string (required), contactPerson?, phone?, email? }` | `SupplierDto` | – (no service validation) | – |
| GET /api/inventory/items | query `includeInactive: bool` (default false) | `InventoryItemDto[]` | – | – |
| GET /api/inventory/items/low-stock | – | `InventoryItemDto[]` | – | – |
| GET /api/inventory/items/{id} | route `id` | `InventoryItemDto` | 404 ProblemDetails | – |
| POST /api/inventory/items | `CreateInventoryItemDto { itemCode: string (required, unique), name: string (required), category?, unitOfMeasure: string (required), reorderLevel: decimal (≥ 0), supplierID: int (must exist) }` | `InventoryItemDto` | 400 `{message}` "Name is required.", "Reorder level cannot be negative.", "Supplier N not found.", "Item code 'X' already exists." | – |
| PUT /api/inventory/items/{id} | `UpdateInventoryItemDto { name (required), category?, unitOfMeasure (required), reorderLevel ≥ 0, supplierID }` | `InventoryItemDto` | 400 `{message}` "Item not found.", same validations | **StockAlertHub `LowStockAlert`** if now low |
| PATCH /api/inventory/items/{id}/deactivate | route | `{message:"Item deactivated."}` | 400 `{message}` "Item not found." | – |
| PATCH /api/inventory/items/{id}/reactivate | route | `{message:"Item reactivated."}` | 400 `{message}` "Item not found." | – |
| GET /api/inventory/grn | – | `GrnDto[]` | – | – |
| GET /api/inventory/grn/{id} | route | `GrnDto` | 404 ProblemDetails | – |
| POST /api/inventory/grn | `CreateGrnDto { supplierID: int, notes?, items: CreateGrnItemDto[] { itemID, quantity > 0, unitCost ≥ 0 } }` (at least one item, no duplicate itemID, items active) | `GrnDto` | 400 `{message}`: at least one item, quantity, unit cost, duplicate item, supplier / item not found, item inactive | Tx + item Locks; stock += qty; **`LowStockAlert`** per item still low |
| POST /api/inventory/grn/{id}/reverse | `CreateGrnReversalDto { reason: string (required), items: { itemID, quantityToReverse > 0 }[] (empty = reverse everything remaining) }` | `GrnReversalDto` | 400 `ErrorDto` `ALREADY_FULLY_REVERSED`, `INSUFFICIENT_STOCK`, `ITEM_NOT_IN_GRN`, `INVALID_QUANTITY`, `REASON_REQUIRED`, `REVERSAL_ERROR` (includes "GRN N not found." and "Only X remain unreversed.") | Tx + GRN Lock + item Locks; writes compensating StockAdjustments; **`LowStockAlert`** |
| GET /api/inventory/grn/{id}/reversals | route | `GrnReversalDto[]` | – | – |
| GET /api/inventory/stock-issues | – | `StockIssueDto[]` | – | – |
| POST /api/inventory/stock-issues | `CreateStockIssueDto { department: string (default "Kitchen"; Kitchen/Bar/Other), items: { itemID, quantity > 0 }[] }` (duplicate lines merged) | `StockIssueDto` | 400 `{message}` "Invalid department. Use Kitchen, Bar, or Other.", at least one item, quantity, "Inventory item N not found.", "Insufficient stock for 'X'. ..." | Tx + item Locks; stock −= qty; **`LowStockAlert`** |
| GET /api/inventory/items/{itemId}/adjustments | route | `StockAdjustmentDto[]` | – | – |
| POST /api/inventory/adjustments | `CreateStockAdjustmentDto { itemID: int, quantityChange: decimal (≠ 0, +found / −lost), reason?: string }` | `StockAdjustmentDto` | 400 `{message}` "Adjustment quantity cannot be zero.", "Inventory item N not found.", "Adjustment would result in negative stock (...)." | **no Tx or lock**; **`LowStockAlert`** |

Inventory response DTOs:
- `InventoryItemDto { itemID, itemCode, name, category?, unitOfMeasure, stockQuantity, reorderLevel, isLowStock (stock < reorder), supplierID, supplierName, isActive }`
- `SupplierDto { supplierID, name, contactPerson?, phone?, email? }`
- `GrnDto { grnid, supplierID, supplierName, receivedByStaffName, receivedDate, notes?, items: GrnItemDto[], totalCost }`
- `GrnItemDto { grnItemID, itemID, itemName, itemCode, unitOfMeasure, quantity, unitCost, lineTotal }`
- `StockIssueDto { stockIssueID, department, issuedByStaffName, issuedDate, items: { stockIssueItemID, itemID, itemName, itemCode, unitOfMeasure, quantity }[] }`
- `StockAdjustmentDto { adjustmentID, itemID, itemName, adjustedByStaffName, quantityChange, reason?, adjustmentDate }`
- `GrnReversalDto { reversalID, originalGRNID, reversedByStaffName, reason, reversedAt, items: { itemID, itemName, itemCode, unitOfMeasure, quantityReversed, stockQuantityAfter }[] }`

### 1.17 Reports — `[Route("api/reports")]`, `[Authorize(Roles = "Admin")]` (every action)

All date ranges are **business dates**, converted with `IBusinessClock.ToUtcRange` (Asia/Colombo, day starts at
`BusinessDayStartHour` = 0). `startDate`/`endDate` are non-nullable `DateOnly`: if omitted they bind to
`0001-01-01` with no validation error *(framework)*. Where the table says "range check", startDate > endDate
gives 400 `ErrorDto` `INVALID_DATE_RANGE`.

| Method + route | Query | Success | Errors |
|---|---|---|---|
| GET /api/reports/dashboard | – | `DashboardDto { todaySales: SalesSummaryDto, lowStockItemCount, todaysReservationCount, activeKitchenTickets, occupiedTables, totalTables }` | – |
| GET /api/reports/sales/summary | `date: DateOnly?` (default: today's business date) | `SalesSummaryDto` | – |
| GET /api/reports/sales/trend | `startDate`, `endDate` | `SalesTrendPointDto[]` | range check |
| GET /api/reports/sales/weekly | `year: int`, `week: int` (1..ISO weeks in year) | `WeeklySalesDto` | 400 `ErrorDto` `INVALID_PARAMETER`; 500 for a year outside 1–9999 |
| GET /api/reports/sales/monthly | `year: int`, `month: int` (1–12) | `MonthlySalesDto` | 400 `ErrorDto` `INVALID_PARAMETER` |
| GET /api/reports/sales/yearly | `year: int` (not validated) | `YearlySalesDto` | – |
| GET /api/reports/sales/transactions | `startDate`, `endDate`, `menuItemId: int?` | `TransactionRowDto[]` (orders whose `PaidAt` is in range) | range check |
| GET /api/reports/sales/by-payment-method | `startDate`, `endDate` | `SalesByPaymentMethodDto[] { paymentMethod, count, totalAmount }` | range check |
| GET /api/reports/sales/by-category | `startDate`, `endDate` | `SalesByCategoryDto[] { categoryName, revenue, quantitySold }` | range check |
| GET /api/reports/items/best-selling | `startDate`, `endDate`, `topN: int` (default 10, 1–100) | `BestSellingItemDto[] { menuItemID, menuItemName, quantitySold, revenue }` | range check; `INVALID_PARAMETER` |
| GET /api/reports/items/worst-selling | `startDate`, `endDate`, `bottomN: int` (default 10, 1–100) | `BestSellingItemDto[]` | same |
| GET /api/reports/staff/sales-performance | `startDate`, `endDate` | `StaffSalesPerformanceDto[] { staffID, staffName, orderCount, totalRevenue }` | range check |
| GET /api/reports/discounts | `startDate`, `endDate` | `DiscountsGivenReportDto[] { discountCategory, timesUsed, totalAmountGiven }` | range check |
| GET /api/reports/refunds | `startDate`, `endDate` | `RefundReportItemDto[] { refundID, paymentID, orderID, amount, reason?, approvedByStaffName, refundDate }` | range check |
| GET /api/reports/voids | `startDate`, `endDate` | `VoidReportItemDto[] { orderItemID, orderID, menuItemName, lostValue, voidReason?, voidedByStaffName, voidedAt }` | range check |
| GET /api/reports/kitchen/timing | `startDate`, `endDate` | `KitchenTimingReportDto[] { station, ticketCount, avgAcceptMinutes, avgPrepMinutes, avgTotalMinutes: double }` | range check |
| GET /api/reports/reservations/stats | `startDate`, `endDate` | `ReservationStatsDto { totalReservations, confirmed, checkedIn, noShow, cancelled: int, noShowRate: double (%) }` | range check |

Report response DTOs:
- `SalesSummaryDto { date, orderCount, grossRevenue, totalDiscount, totalTax, netRevenue, totalRefunds, netRevenueAfterRefunds, averageOrderValue, dineInCount, takeawayCount }`
- `SalesTrendPointDto { date, netRevenue, totalRefunds, netRevenueAfterRefunds, orderCount }`
- `SalesPeriodSummary` has the same fields as `SalesSummaryDto` minus `date`. It is the base of the next three:
  - `WeeklySalesDto` adds `year`, `week`, `startDate`, `endDate`, `dailyBreakdown: SalesTrendPointDto[]`
  - `MonthlySalesDto` adds `year`, `month`, `dailyBreakdown`
  - `YearlySalesDto` adds `year` and `monthlyBreakdown: MonthlyBreakdownDto[] { month, orderCount, grossRevenue, totalDiscount, totalTax, netRevenue, totalRefunds, netRevenueAfterRefunds }`
- `TransactionRowDto` fields:
  - `orderID`, `dailyOrderNumber`, `orderBusinessDate`, `invoiceNumber`
  - `orderType`, `tableNumber?`, `customerName?`, `processedByStaffName?`, `paymentDate?`
  - `subtotal`, `discountAmount`, `taxAmount`, `reservationFee`, `netAmount`
  - `paymentMethod` ("Cash"/"Card"/"QR" or "Split")
  - `payments: { paymentID, paymentMethod, amount, paymentDate }[]`
  - `totalRefunded`

I only skimmed the internals of `ReportService`. The DTO shapes and the filter on paid orders / refund dates above are taken from the code; the exact aggregation formulas were not traced line by line.

---

### 1.18 Printing — server print queue and browser print claims

All errors are `ErrorDto { message, code }`.

| Endpoint | Roles | Body / query | Success | Errors |
|---|---|---|---|---|
| GET /api/printing/printers | Admin | – | printer names installed on the API PC | – |
| GET /api/printing/config | Admin, Cashier, Kitchen Staff | – | `PrinterConfigDto { supported, printFromServer, kitchenPrinter, barPrinter, receiptPrinter }` | – |
| PUT /api/printing/config | Admin | `{ kitchenPrinter, barPrinter, receiptPrinter }` | `PrinterConfigDto` | 400 `PRINTER_NOT_FOUND`, `PRINTER_NOT_SUPPORTED` |
| POST /api/printing/test | Admin, Cashier, Kitchen Staff | `{ target, printerName? }` (name: Admin only) | 204 | 400 `INVALID_PARAMETER`, `PRINTER_NOT_CONFIGURED`, `PRINTER_NOT_FOUND`, `PRINTER_NOT_SUPPORTED`, `SERVER_PRINT_FORMAT_UNSUPPORTED`, `PRINT_FAILED`; 403 `FORBIDDEN` |
| GET /api/print-jobs | Admin, Cashier, Kitchen Staff | `status?`, `hours=24` | `PrintJobDto[]` (newest first, max 300) | 400 `INVALID_PARAMETER` |
| POST /api/print-jobs/{id}/retry, /dismiss | Cashier: receipts; Kitchen Staff: tickets; Admin: all | – | `PrintJobDto` | 404 `NOT_FOUND`; 403 `FORBIDDEN`; 409 `PRINT_JOB_NOT_FAILED`, `SERVER_PRINTING_DISABLED` |
| POST /api/print-jobs/reprint | as above | `{ type: "Kot"|"Receipt", kotid?, paymentID? }` | `PrintJobDto` | 400 `INVALID_PARAMETER`; 404; 403; 409 `SERVER_PRINTING_DISABLED` |
| GET /api/kitchen/print-claims | Admin, Kitchen Staff | – | `{ kotid, kind, state }[]` | – |
| POST /api/kitchen/tickets/{id}/print-claim | Admin, Kitchen Staff | `{ kind: "Kot"|"Cancel", manual }` | `{ kind, token }` | 400 `INVALID_PARAMETER`; 404 `NOT_FOUND`; 409 `PRINT_ALREADY_DONE`, `PRINT_IN_PROGRESS`, `PRINT_NEEDS_CONFIRMATION`, `SERVER_PRINTING_ENABLED` |
| POST .../print-claim/complete, /release | Admin, Kitchen Staff | `{ kind, token }` | 204 | 409 `PRINT_CLAIM_NOT_HELD` |

`PUT /api/settings` also takes `printFromServer?: bool` (omitted = unchanged; 400 `SERVER_PRINT_FORMAT_UNSUPPORTED`
with A4 paper). `PaymentDto.receiptQueued` is true when the server queued the receipt.
OrderHub event `PrintJobChanged { printJobID, type, status }`.

### 1.19 Suppliers and open shifts

| Endpoint | Roles | Body | Success | Errors (`ErrorDto`) |
|---|---|---|---|---|
| GET /api/inventory/suppliers | Admin, Storekeeper | – | `SupplierDto[]` by name, inactive included | – |
| POST /api/inventory/suppliers, PUT .../{id} | Admin, Storekeeper | `{ name, contactPerson?, phone?, email?, address?, notes? }` | `SupplierDto` | 400 `SUPPLIER_NAME_REQUIRED`, `SUPPLIER_NAME_TAKEN`, `SUPPLIER_FIELD_TOO_LONG`, `SUPPLIER_EMAIL_INVALID`; 404 `SUPPLIER_NOT_FOUND` |
| PATCH /api/inventory/suppliers/{id}/deactivate, /activate | Admin, Storekeeper | – | `SupplierDto` | 404 `SUPPLIER_NOT_FOUND` |
| GET /api/shifts/open | Admin | – | `OpenShiftSummaryDto[]`, oldest first, with `expectedCashSoFar` | – |

* An inactive supplier is refused (400 `SUPPLIER_INACTIVE`) for a new GRN and for a new or re-assigned inventory item.
* `GrnDto.supplierName` is the name at the time of receipt.
* Closing or previewing a closed shift returns 400 `SHIFT_ALREADY_CLOSED`; closing locks the shift row.
* OrderHub event `ShiftChanged { shiftID }` (id only; null after a refund).

### 1.20 Reservation fee, reservation orders, held tables

| Endpoint | Roles | Body | Success | Errors (`ErrorDto`) |
|---|---|---|---|---|
| POST /api/reservations/{id}/order | Admin, Cashier, Waiter | – | `OrderDto` (the existing one when already open) | 404 `NOT_FOUND`; 400 `RESERVATION_NOT_CHECKED_IN`, `RESERVATION_ORDER_PAID`, `TABLE_HAS_OPEN_ORDER` |
| POST /api/orders/dinein | Admin, Cashier, Waiter | adds `overrideReservation?` (Admin only) | `OrderDto` | adds 400 `TABLE_RESERVED`, `RESERVATION_NOT_CHECKED_IN`, `TABLE_HAS_OPEN_ORDER` |
| PATCH /api/reservations/{id}/checkin | Admin, Cashier | – | `MessageDto` | 400 `NOT_FOUND`, `INVALID_RESERVATION_STATUS`, `RESERVATION_CHECKIN_TOO_EARLY`, `RESERVATION_CHECKIN_EXPIRED`, `TABLE_HAS_OPEN_ORDER` |
| PUT /api/settings | Admin | adds `reservationFee?` (omitted = unchanged) | `SettingsDto` | 400 `RESERVATION_FEE_INVALID` |

* `reservationFee` is no longer accepted on POST /api/reservations: a new booking copies the setting.
* `ReservationDto` adds `orderID?`. Table DTOs add `reservation?: { reservationID, date, time, state, blocked, customerName? }`;
  `state` is Upcoming, Due, Overdue or CheckedIn. Date and time are restaurant (Colombo) wall-clock values.
* A table is held from 60 minutes before until 15 minutes after the booking time (and while a checked-in
  booking has no order). A booking still Confirmed 2 hours after its time becomes NoShow.
* PATCH cancel is also allowed for a CheckedIn booking that has no order.
* OrderHub event `ReservationsChanged {}`.

### 1.21 Work time (clock in / clock out)

| Endpoint | Roles | Body | Success | Errors (`ErrorDto`) |
|---|---|---|---|---|
| GET /api/work-sessions/me | any signed-in | – | `MyWorkDto` | – |
| POST /api/work-sessions/clock-in | any signed-in | – | `WorkSessionDto` | 400 `ALREADY_CLOCKED_IN` |
| POST /api/work-sessions/clock-out | any signed-in | – | `WorkSessionDto` | 400 `NOT_CLOCKED_IN` |
| GET /api/work-sessions/open | Admin | – | `WorkSessionDto[]` | – |
| GET /api/work-sessions?startDate&endDate&staffId | Admin | – | `WorkReportDto` | 400 `INVALID_DATE_RANGE`, `DATE_RANGE_TOO_LARGE` |
| POST /api/work-sessions/{id}/close | Admin | `{ clockOutLocal, note }` | `WorkSessionDto` | 404 `WORK_SESSION_NOT_FOUND`; 400 `WORK_SESSION_ALREADY_CLOSED`, `CLOCK_OUT_TIME_INVALID`, `NOTE_REQUIRED`, `NOTE_TOO_LONG` |
| PUT /api/work-sessions/{id}/clock-out | Admin | `{ clockOutLocal, note }` | `WorkSessionDto` | as above, with `WORK_SESSION_STILL_OPEN` instead of already closed |

* `clockOutLocal` is restaurant (Colombo) wall-clock time without an offset. It must be after clock in, not in
  the future, and not later than the person's next clock in. `note` is required, at most 200 characters.
* `WorkSessionDto { workSessionID, staffID, staffName, roleName, clockInAt, clockOutAt?, date, minutes?, isLong,
  changedByAdmin, adminChangedByName?, adminChangedAt?, note? }`. Times are UTC; `date` is the restaurant date
  of the clock in. `isLong` = over 16 hours. Nothing is closed automatically.
* OrderHub event `WorkSessionChanged { workSessionID }`.

## A. Enums and string enums

| Name | Allowed values (numeric value) | Where used | How it is parsed |
|---|---|---|---|
| PaymentMethod | Cash(0), Card(1), QR(2) | `ProcessPaymentDto.paymentMethod`, `ProcessPartialPaymentDto.paymentMethod`; responses | `Enum.TryParse(ignoreCase: true)` + `Enum.IsDefined`. Case-insensitive. **Numeric strings accepted** (`"1"` = Card). Surrounding whitespace and comma lists that combine to a defined value (e.g. `"Cash,Card"` = 1 = Card) are also accepted *(framework behaviour of Enum.TryParse)* |
| PaymentStatus | Completed(0), Refunded(1) | responses only | – |
| DiscountCategory | Seasonal(0), BankCard(1), Quantity(2), Manual(3) | `CreateDiscountDto` / `UpdateDiscountDto.discountCategory` | TryParse ignoreCase + IsDefined; numeric strings accepted |
| DiscountType | Percentage(0), FixedAmount(1) | `CreateDiscountDto` / `UpdateDiscountDto.discountType` | same as above |
| TableStatus | Available(0), Occupied(1), Reserved(2), Cleaning(3) | `UpdateTableDto.status`, `UpdateTableStatusDto.status` | TryParse ignoreCase + IsDefined; numeric strings accepted |
| ReservationStatus | Confirmed(0), CheckedIn(1), NoShow(2), Cancelled(3), Completed(4) | responses only (changed through the PATCH endpoints) | – |
| Ticket status (`KotStatus`) | New(0), Accepted(1), Ready(2), Cancelled(3) | responses only | – |
| Station | Kitchen(0), Bar(1) | `station` on menu item and modifier bodies; `?station=` on kitchen GETs | `StationParser.TryParse`: TryParse ignoreCase + IsDefined + **rejects any integer string**. Case-insensitive. |
| Department | Kitchen(0), Bar(1), Other(2) | `CreateStockIssueDto.department` | TryParse ignoreCase + IsDefined; numeric strings accepted |
| CashMovementDirection | In(0), Out(1) | `RecordCashMovementDto.direction` | TryParse ignoreCase + IsDefined; numeric strings accepted |
| ShiftStatus | Open(0), Closed(1) | responses only | – |
| ReceiptFormat | Thermal80mm(0), Thermal58mm(1), A4(2) | `?format=` on receipt and KOT PDFs | TryParse ignoreCase + IsDefined; numeric strings accepted (the filename then uses the raw string, e.g. `_2.pdf`) |
| LoginStatus | (internal, LoginLog) | not exposed | – |
| OrderType | `"DineIn"`, `"Takeaway"` | `?orderType=` on `/orders/active`; responses | `string.Equals(OrdinalIgnoreCase)`; any other value is **silently ignored** (no filter) |
| Customer order status | `"Cancelled"`, `"Paid"`, `"Open"` | `CustomerOrderSummaryDto.status` | response only |
| Expense category | **not an enum**: a DB table (`ExpenseCategory`) managed by `/api/expenses/categories` | `expenseCategoryID: int` | must exist and be active on create/update |
| Expense payment method | **free text** | `CreateExpenseDto.paymentMethod` | only checked for non-blank |
| Roles | Admin, Cashier, Waiter, Kitchen Staff, Storekeeper | JWT `role` claim | from `Role.RoleName` in DB |

---

## B. SignalR

Hubs are mapped in `Program.cs`. Each one is `[Authorize]` (any valid JWT, no role restriction on connecting).
Browsers pass the token as `?access_token=<jwt>`; it is read only for paths starting with `/hubs`.
CORS for hubs uses the same `Frontend` policy (credentials allowed). Payloads are JSON camelCase *(framework)*.
Every broadcast goes through `HubBroadcast.TrySendAsync` after the DB commit. A failed send is logged and
swallowed, and the HTTP response still succeeds.

| Hub | Route | Server methods (client → server) | Who receives what |
|---|---|---|---|
| `KitchenHub` | `/hubs/kitchen` | `JoinStation(string station)`, `LeaveStation(string station)`: adds or removes the connection to a group with that **exact string**. No validation and no role check, so any logged-in user can join any group. | Group `"Kitchen"` or `"Bar"` (from `Station.ToString()`, case-sensitive) |
| `OrderHub` | `/hubs/orders` | none | `Clients.All` |
| `StockAlertHub` | `/hubs/stock-alerts` | none. `OnConnectedAsync` adds the connection to group `"StockAlerts"` only if the role claim is exactly `Admin` or `Storekeeper` | group `"StockAlerts"`; other roles can connect but receive nothing |

| Event | Hub / target | Sent by | Payload |
|---|---|---|---|
| `OrderCreated` | OrderHub / All | POST /api/orders/dinein, /takeaway | `OrderDto` |
| `OrderItemsAdded` | OrderHub / All | POST /api/orders/{id}/items | `OrderDto` |
| `OrderItemVoided` | OrderHub / All | PATCH /api/orders/{orderId}/items/{itemId}/void | `OrderDto` (reloaded) |
| `OrderCancelled` | OrderHub / All | POST /api/orders/{id}/cancel | `OrderDto` |
| `OrderPaid` | OrderHub / All | /pay, or /pay-partial when it closes the order | `{ orderID: int, dailyOrderNumber: int, orderBusinessDate: "yyyy-MM-dd", paymentID: int, amount: decimal, paymentMethod: string }` |
| `OrderPartiallyPaid` | OrderHub / All | /pay-partial when it doesn't close the order | `{ orderID: int, dailyOrderNumber: int, amountPaid: decimal, remainingAmount: decimal }` |
| `NewTicket` | KitchenHub / group = station | POST /api/orders/{id}/send-to-kitchen | `KitchenTicketDto` (one event per station ticket) |
| `TicketUpdated` | KitchenHub / group = station | PATCH /kitchen/tickets/{id}/accept and /ready; order cancel (per cancelled ticket) | `KitchenTicketDto` |
| `LowStockAlert` | StockAlertHub / group `StockAlerts` | inventory PUT item, POST grn, POST grn/{id}/reverse, POST stock-issues, POST adjustments, only when `isLowStock` | `InventoryItemDto` |

Nothing is broadcast for: table status changes, reservations, discounts, refunds, menu changes, shift actions,
item voids (on the KitchenHub), or the table becoming Cleaning after payment.

---

## C. Auth, rate limiting, CORS

- **Login**: POST /api/auth/login, see 1.1. The account must exist, be `IsActive`, and the BCrypt hash must match.
- **Token**: HS256 JWT signed with `Jwt:Key` (from config or user-secrets; the value is not shown here).
  - Issuer `RMS.API`, audience `RMS.Client` (from `appsettings.json`).
  - Lifetime `Jwt:ExpiryMinutes` = **480 minutes (8 h)**; the code falls back to 480 if the setting is missing.
  - Validation checks issuer, audience, lifetime and signing key, with the default 5-minute clock skew *(framework)*.
  - There is no refresh token and no revocation; a deactivated user's token stays valid until it expires.
- **Claims**: `ClaimTypes.NameIdentifier` = StaffID, `ClaimTypes.Name` = Username, `ClaimTypes.Role` = RoleName.
  In the serialized JWT these appear as the short names `nameid`, `unique_name` and `role` *(framework:
  JwtSecurityTokenHandler outbound claim mapping)*.
- **Rate limiting**: only the `LoginRateLimit` policy exists, used only on POST /api/auth/login.
  - Fixed window of **5 requests per 1 minute per remote IP** (partition `"unknown"` if there is no IP), with no queue.
  - Rejections get a 429 JSON body with code `TOO_MANY_ATTEMPTS`.
  - Successful logins count toward the limit too.
- **CORS**: policy `Frontend`, origin **`http://localhost:3000` only**, any method, any header, credentials allowed.
  It is applied globally (`app.UseCors("Frontend")`).
- **Pipeline order**: CORS → ExceptionHandler → HttpsRedirection → RateLimiter → Authentication → Authorization → controllers and hubs. OpenAPI and Scalar UI are mapped only in Development.

---

## D. Business rules in code

### D.1 Billing (`BillingCalculator.CalculateAsync`)
The calculation applies to **open** orders, and to legacy paid orders that have no snapshot:
1. **Line total** = `(UnitPrice + Σ(modifier.PriceAtOrder × modifier.Quantity)) × Quantity`, over non-voided items.
   `UnitPrice` and `PriceAtOrder` are copied from the menu when the item is added.
2. **Subtotal** = Σ line totals (not rounded).
3. **Item discounts**: each applied item discount stores `AmountApplied` = `round2(line × pct/100)` or the fixed
   `Value`. `RecalculateDiscountsAsync` rescales them proportionally if they exceed the line total.
   `CalculateAsync` caps each line's total item discount at the line total.
4. **Order discount base** = subtotal − item discount total. Each order discount = `round2(base × pct/100)` or the
   fixed value. If their sum exceeds the base they are scaled down, then capped with `min(sum, base)`.
5. **Taxable** = base − order discount total.
6. **Tax** = `round2(taxable × rate / 100)`, using the single `TaxSetting` with `IsActive`. If there is none, the rate is 0 and the name is "No Tax".
7. **Reservation fee** = `Reservation.ReservationFee` of the linked reservation. It is added **after tax and is not taxed**.
8. **GrandTotal** = taxable + tax + reservation fee. There is no final rounding.
9. **PaidSoFar** = Σ `Payment.Amount` with status Completed **or Refunded**; refunds are not subtracted.
   **Remaining** = `max(0, GrandTotal − PaidSoFar)`.

Rounding notes:
- `Math.Round(x, 2)` uses the .NET default **banker's rounding (MidpointRounding.ToEven)**: 0.125 → 0.12.
- Partial payment amounts are rounded to 2 dp. Refund amounts are not rounded.
- **Discounts are recalculated** from each discount's *current* type and value whenever items are added or voided,
  or discounts change. Editing a discount definition therefore changes open orders the next time they recalculate.

**Snapshot.** When the order closes (full pay, or a partial payment that reaches GrandTotal):
- `PaidAt`, `TotalAmount` (= GrandTotal), `Subtotal`, `ItemDiscountTotal`, `OrderDiscountTotal`, `TaxRate`,
  `TaxAmount` and `ReservationFee` are written to the order.
- After that, `CalculateAsync` returns the snapshot rather than recalculating.

**Discount eligibility** (`CheckEligibility`):
- The discount must be `IsActive`.
- *Seasonal*: needs both dates, with validFrom ≤ today ≤ validTo (today = business date).
- *Quantity*: needs `MinQuantity` and a quantity ≥ it. For an order discount this is the total quantity of non-voided items; for an item discount it is that item's quantity.
- *BankCard*: no bank or card check at all. *Manual*: no condition.
- `MinOrderAmount` is compared with the subtotal. For an order discount that is the computed subtotal; for an item discount it is `order.TotalAmount` (the stored subtotal).
- The same discount can't be applied twice to the same order, or twice to the same item.
- After any discount change, the request is rejected and rolled back if `PaidSoFar > GrandTotal`.

### D.2 Invoice number
- Format **`INV-{yyyy}-{n:D6}`**, e.g. `INV-2026-000042`. `yyyy` = the **business-date year**, and `n` restarts at 1 each year (`InvoiceCounters`, key `Year`).
- It is allocated on the **first payment** (full or partial) of an order, inside the payment transaction, through an atomic `UPDATE … OUTPUT`. If the counter row is missing it is inserted, with a retry on a duplicate key.
- It is stored on `Order.InvoiceNumber` (unique index) and shared by every payment and receipt of that order. A rolled-back payment also rolls back the counter, so there are no gaps from failed payments.

### D.3 Daily order and KOT numbers
- **Daily order number**: `DailyOrderCounters` keyed by business date. It starts at 1 each business day, and it is allocated with an atomic `UPDATE … OUTPUT` when the order is created.
  - Dine-in allocates it **before** its transaction starts, so a failed table claim or reservation check burns a number and leaves a gap.
  - Takeaway has no transaction.
- **Daily KOT number**: `DailyKOTCounters` keyed by (business date, station string). It starts at 1 per station per day, and it is allocated inside the send-to-kitchen transaction.
- **Business date** = local time in `Restaurant:TimeZoneId` (`Asia/Colombo`) minus `BusinessDayStartHour` (0).
- PDF names pad numbers as KOT `D3` and order `D4`.

### D.4 When an order counts as paid
- An order is paid when `Order.PaidAt != null` (`OrderDto.isPaid`). This is set only when a payment makes
  `PaidSoFar + amount ≥ GrandTotal`: either `/pay`, which always charges the remaining balance, or `/pay-partial`.
- Refunds never reopen an order.
- Once paid, an order can't be changed: no adding items, voiding, discounts or cancelling.
- A cancelled order (`CancelledAt != null`) blocks every mutation, with code `ORDER_CANCELLED`.
- An order that has any Completed or Refunded payment can't be cancelled (`ORDER_HAS_PAYMENTS`).
- **Takeaway** orders must be fully paid before they can be sent to the kitchen. Dine-in orders can be sent unpaid.
- The receipt's `orderFullyPaid` = `PaidAt != null && remainingBalance ≤ 0` up to that payment.

### D.5 Shift rules
- Only Admin and Cashier can use the shift endpoints. One open shift per staff member, enforced by a check plus a filtered unique index.
- **Payments and refunds**: role `Cashier` must have an open shift of their own (the *processing* staff member's, not `collectedByStaffID`'s), otherwise `SHIFT_REQUIRED`. `Admin` can pay or refund without a shift; `ShiftID` is then null and the money appears in no shift.
- **Expected cash**:
  - Formula: `OpeningCash + Σ cash payments on the shift (status Completed or Refunded) + Σ cash-in − Σ cash-out − Σ cash refunds on the shift`.
  - A refund counts on the shift of the person who refunded, which may differ from the shift of the original payment.
- **Close**:
  - Allowed for the owner or an Admin. The shift must be Open and `closingCash` must be ≥ 0.
  - `cashDifference = closingCash − expected`. If it is ≠ 0, a reason is required (`differenceReason`, or a non-blank `notes` as a fallback).
  - Saves `ClosedAt`, `ClosedByStaffID` and `DifferenceReason`.
- **Cash movement**: owner or Admin; the shift must be open; direction In/Out, amount > 0, reason required.

### D.6 Table status rules
Automatic changes, which bypass the manual rules:
- Dine-in create: Available → Occupied, as a conditional UPDATE. For a linked CheckedIn reservation it sets Occupied unconditionally.
- Reservation check-in → Occupied, unconditionally.
- Payment that closes a dine-in order → Cleaning.
- Cancelling a dine-in order → Cleaning.
- `Reserved` is **never** set automatically. Creating a reservation does not change the table.

Manual changes (PUT /tables/{id} and PATCH /tables/{id}/status, `CheckManualStatusChangeAsync`):
1. Setting the current status again is always allowed.
2. Moving to Available, Reserved or Cleaning is blocked while the table has an unpaid, uncancelled dine-in order (`TABLE_HAS_OPEN_ORDER`). This applies to Admin too.
3. Admin may make any other change.
4. Everyone else may only move **Cleaning → Available**. Anything else, including setting Occupied, gives `INVALID_TABLE_TRANSITION`.

Delete is allowed only if the table isn't Occupied, has no Confirmed reservation today or later, and has **no order or reservation history at all**.

Reservation conflicts: another Confirmed or CheckedIn reservation on the same table within **±2 hours**. The window works across midnight.

---

## E. Mismatches and the claims list

### E.1 Claims you supplied
The list in the request was cut off after its first claim. Only this one could be checked:

| Claim | Verdict | Evidence |
|---|---|---|
| "pay-partial body is a plain object {paymentMethod, …" (text cut off) | **TRUE** for the visible part | `PaymentsController.PayPartial(int orderId, ProcessPartialPaymentDto dto)` binds a plain JSON object `{ amount: decimal, paymentMethod: string, collectedByStaffID: int? }`. There is no wrapper, no array and no `bankName`. I can't judge the rest of the claim. |

Send the remaining claims and I'll mark each one TRUE / FALSE / UNSURE.

### E.2 Mismatches found in the code (controller vs DTO vs service vs comments)
1. **`ProcessPaymentDto.bankName` is accepted but ignored.** It is never stored or checked, and BankCard discounts never check a bank either.
2. **Unreachable 404 branches.** In these cases the service returns an error string, so the controller sends **400**, not 404:
   - `POST /orders/{id}/items` → `INVALID_ITEM`
   - `PUT` and `PATCH /tables/{id}` and `DELETE /tables/{id}` → "Table not found."
   - `PUT /reservations/{id}` → "Reservation not found."
   - `GET /receipts/{paymentId}` → "Payment not found."
   - `PUT /inventory/items/{id}` → "Item not found."
   - `GET /payments/order/{id}/bill` → "Order not found."
3. **`OrderDto.totalAmount` means two different things**: the pre-discount, pre-tax subtotal while the order is open, and the GrandTotal after it is paid. `CustomerOrderSummaryDto.totalAmount` has the same issue.
4. **Voiding an item that was already sent to the kitchen** is described as "soft void so kitchen sees the cancellation", but no `KitchenHub` event is sent; only `OrderHub.OrderItemVoided`. A void on an item not yet sent hard-deletes it, so the void reason is lost and it never appears in the voids report.
5. **`CancelOrderDto.reason` longer than 500** returns code `REASON_REQUIRED`, the same code as a missing reason.
6. **The `ReceiptDto` class comment** says every value is a frozen snapshot "not recalculated fresh". Receipts for payments on an order that is still open use the **live** calculation. Also, the `NetPaid` comment says `GrandTotal − TotalRefunded`, but the code is `payment.Amount − TotalRefunded`.
7. **`GET /api/reservations/customer`** returns a `CustomerDto` with `totalOrders`, `totalReservations`, `totalSpent` and `lastVisit` always 0 or null. `GET /api/customers/by-phone` fills them in.
8. **Inconsistent enum parsing.** `Station` rejects numeric strings; every other string enum accepts `"0"`, `"1"` and so on (see section A). The error messages ("Use Cash, Card, or QR.") suggest only names are valid.
9. ~~Inconsistent shift-owner status.~~ Fixed on 2026-11-12: `NOT_SHIFT_OWNER` is now **403** on close as well as on cash-movement and close-preview.
10. **Daily order numbers** are allocated outside any transaction for dine-in, so numbers are burned when creation fails. The project rule says number services join an open transaction, but there isn't one to join here.
11. **`AddItems` accepts an empty array**: it returns 200 and broadcasts `OrderItemsAdded` with nothing added.
12. **`Customer.totalSpent`** drops payments whose status is Refunded entirely, but counts partially refunded (still Completed) payments in full.
13. **`orderType` filter** on `/orders/active`: an unknown value returns all orders instead of 400.
14. **GRN reversal over-quantity.** The message "Only X … remain unreversed." maps to `REVERSAL_ERROR`, not `INVALID_QUANTITY`. "GRN N not found." is also a 400 `REVERSAL_ERROR`.
15. **Error body shapes vary within one controller.** For example, Orders uses `ErrorDto` for dine-in and items but `{message}` for takeaway and some send-to-kitchen errors, and Payments uses `{message}` for most pay errors but `ErrorDto` for three of them. Clients must handle both shapes.
16. **Non-nullable string fields are rejected by framework validation** (ProblemDetails `errors` shape) before the service runs *(framework)*. Service messages such as "A cancellation reason is required." or "Description is required." are only reached for inputs that pass framework validation. For example, `CancelOrderDto.reason = "   "` gets a ProblemDetails, not `REASON_REQUIRED`.

---

## F. Other issues noticed (not fixed; read-only task)
- **No-lock check-then-write operations**, which can race:
  - kitchen accept and ready (two staff can both accept)
  - stock adjustment (stock can go negative)
  - tax rate change (two active rates are possible unless an index prevents it; `TaxSettings.IsActive` has a non-unique index in the part I read)
  - reservation create/update conflict check (double booking)
- **Database errors that surface as 500** instead of a 400:
  - menu item with an unknown `categoryID` or a duplicate (category, name)
  - modifier link with unknown ids
  - modifier delete while in use
  - reservation update with an unknown `tableID`
  - customer phone race on update
- **Refund messages** use `:C` currency formatting, so they depend on the server culture. Refund amounts are not rounded to 2 dp.
- **`GET /kitchen/tickets/{id}/pdf`** loads every ticket of both stations to find one, and checks the format only after that work.
- **Cancelling reservations**: `CancelAsync` allows cancelling a Completed or NoShow reservation.
- **Reservation check-in** marks the table Occupied even if another open order is on it.
- **Stock issue** doesn't reject inactive items (GRN does).
- **`ISOWeek.GetWeeksInYear`** throws for years outside 1–9999, which gives a 500 on `/reports/sales/weekly`.
- **KitchenHub `JoinStation`** lets any logged-in role subscribe to the kitchen and bar feeds.
- **Payments by an Admin with no open shift** carry no `ShiftID`, so that cash is never part of any shift's expected cash.
