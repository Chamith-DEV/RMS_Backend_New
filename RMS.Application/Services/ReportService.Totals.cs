using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Domain.DEntities;

namespace RMS.Application.Services;

// "with-totals" report variants and the paged transactions report.
// Items come from the SAME methods as the plain routes, so they cannot drift apart.
public partial class ReportService
{
    // ---------------------------------------------------------------
    // WITH-TOTALS ENVELOPES
    // ---------------------------------------------------------------

    public async Task<SalesTrendWithTotalsDto> GetSalesTrendWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var items = await GetSalesTrendAsync(startDate, endDate);          // 2 queries
        var peak = items.OrderByDescending(i => i.NetRevenue).ThenBy(i => i.Date).FirstOrDefault();
        return new SalesTrendWithTotalsDto
        {
            Items = items,
            Totals = new SalesTrendTotalsDto
            {
                DayCount = items.Count,
                OrderCount = items.Sum(i => i.OrderCount),
                NetRevenue = items.Sum(i => i.NetRevenue),
                TotalRefunds = items.Sum(i => i.TotalRefunds),
                NetRevenueAfterRefunds = items.Sum(i => i.NetRevenueAfterRefunds),
                PeakDate = peak?.Date,
                PeakNetRevenue = peak?.NetRevenue ?? 0
            }
        };
    }

    public async Task<PaymentMethodWithTotalsDto> GetSalesByPaymentMethodWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var items = await GetSalesByPaymentMethodAsync(startDate, endDate); // 1 query
        return new PaymentMethodWithTotalsDto
        {
            Items = items,
            Totals = new PaymentMethodTotalsDto
            {
                Count = items.Sum(i => i.Count),
                TotalAmount = items.Sum(i => i.TotalAmount),
                MaxAmount = items.Count > 0 ? items.Max(i => i.TotalAmount) : 0
            }
        };
    }

    public async Task<CategoryWithTotalsDto> GetSalesByCategoryWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var items = await GetSalesByCategoryAsync(startDate, endDate);      // 2 queries
        return new CategoryWithTotalsDto
        {
            Items = items,
            Totals = new CategoryTotalsDto
            {
                CategoryCount = items.Count,
                Revenue = items.Sum(i => i.Revenue),
                QuantitySold = items.Sum(i => i.QuantitySold),
                MaxRevenue = items.Count > 0 ? items.Max(i => i.Revenue) : 0
            }
        };
    }

    public async Task<ItemsWithTotalsDto> GetBestSellingItemsWithTotalsAsync(DateOnly startDate, DateOnly endDate, int topN)
    {
        var all = await GetSoldItemsInRangeAsync(startDate, endDate);       // 2 queries
        return BuildItemsEnvelope(all, all.OrderByDescending(x => x.QuantitySold).Take(topN).ToList());
    }

    public async Task<ItemsWithTotalsDto> GetWorstSellingItemsWithTotalsAsync(DateOnly startDate, DateOnly endDate, int bottomN)
    {
        var all = await GetSoldItemsInRangeAsync(startDate, endDate);       // 2 queries
        return BuildItemsEnvelope(all, all.OrderBy(x => x.QuantitySold).Take(bottomN).ToList());
    }

    private static ItemsWithTotalsDto BuildItemsEnvelope(List<BestSellingItemDto> all, List<BestSellingItemDto> shown) =>
        new()
        {
            Items = shown,
            Totals = new ItemsTotalsDto
            {
                ItemsShown = shown.Count,
                QuantitySold = shown.Sum(i => i.QuantitySold),
                Revenue = shown.Sum(i => i.Revenue),
                MaxQuantitySold = shown.Count > 0 ? shown.Max(i => i.QuantitySold) : 0,
                RangeDistinctItems = all.Count,
                RangeQuantitySold = all.Sum(i => i.QuantitySold),
                RangeRevenue = all.Sum(i => i.Revenue)
            }
        };

    public async Task<StaffWithTotalsDto> GetStaffSalesPerformanceWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var items = await GetStaffSalesPerformanceAsync(startDate, endDate); // 1 query
        return new StaffWithTotalsDto
        {
            Items = items,
            Totals = new StaffTotalsDto
            {
                StaffCount = items.Count,
                OrderCount = items.Sum(i => i.OrderCount),
                TotalRevenue = items.Sum(i => i.TotalRevenue),
                TopRevenue = items.Count > 0 ? items.Max(i => i.TotalRevenue) : 0
            }
        };
    }

    public async Task<DiscountsWithTotalsDto> GetDiscountsGivenWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var items = await GetDiscountsGivenReportAsync(startDate, endDate); // 1 query
        return new DiscountsWithTotalsDto
        {
            Items = items,
            Totals = new DiscountsTotalsDto
            {
                TimesUsed = items.Sum(i => i.TimesUsed),
                TotalAmountGiven = items.Sum(i => i.TotalAmountGiven),
                MaxAmountGiven = items.Count > 0 ? items.Max(i => i.TotalAmountGiven) : 0
            }
        };
    }

    public async Task<RefundsWithTotalsDto> GetRefundsWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var items = await GetRefundReportAsync(startDate, endDate);         // 1 query
        return new RefundsWithTotalsDto
        {
            Items = items,
            Totals = new RefundsTotalsDto
            {
                Count = items.Count,
                TotalAmount = items.Sum(i => i.Amount),
                LargestRefund = items.Count > 0 ? items.Max(i => i.Amount) : 0
            }
        };
    }

    public async Task<VoidsWithTotalsDto> GetVoidsWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        // Same filter and order as GetVoidReportAsync, plus the modifiers (1 query).
        var voided = await _db.OrderItems
            .AsNoTracking()
            .Include(oi => oi.MenuItem)
            .Include(oi => oi.VoidedByStaff)
            .Include(oi => oi.Modifiers)
            .Where(oi => oi.IsVoided && oi.VoidedAt >= start && oi.VoidedAt < endExclusive)
            .OrderByDescending(oi => oi.VoidedAt)
            .ToListAsync();

        var items = voided.Select(oi => new VoidReportItemExDto
        {
            OrderItemID = oi.OrderItemID,
            OrderID = oi.OrderID,
            MenuItemName = oi.MenuItem.Name,
            LostValue = oi.UnitPrice * oi.Quantity,
            LostValueWithModifiers =
                (oi.UnitPrice + oi.Modifiers.Sum(m => m.PriceAtOrder * m.Quantity)) * oi.Quantity,
            VoidReason = oi.VoidReason,
            VoidedByStaffName = oi.VoidedByStaff?.Name ?? "Unknown",
            VoidedAt = oi.VoidedAt!.Value
        }).ToList();

        return new VoidsWithTotalsDto
        {
            Items = items,
            Totals = new VoidsTotalsDto
            {
                Count = items.Count,
                TotalLostValue = items.Sum(i => i.LostValue),
                TotalLostValueWithModifiers = items.Sum(i => i.LostValueWithModifiers),
                LargestLostValue = items.Count > 0 ? items.Max(i => i.LostValue) : 0
            }
        };
    }

    public async Task<KitchenTimingWithTotalsDto> GetKitchenTimingWithTotalsAsync(DateOnly startDate, DateOnly endDate)
    {
        var items = await GetKitchenTimingReportAsync(startDate, endDate);  // 1 query
        var tickets = items.Sum(i => i.TicketCount);
        double Weighted(Func<KitchenTimingReportDto, double> f) =>
            tickets > 0 ? items.Sum(i => f(i) * i.TicketCount) / tickets : 0;
        var slowest = items.OrderByDescending(i => i.AvgTotalMinutes).FirstOrDefault();
        return new KitchenTimingWithTotalsDto
        {
            Items = items,
            Totals = new KitchenTimingTotalsDto
            {
                StationCount = items.Count,
                TicketCount = tickets,
                AvgAcceptMinutes = Weighted(i => i.AvgAcceptMinutes),
                AvgPrepMinutes = Weighted(i => i.AvgPrepMinutes),
                AvgTotalMinutes = Weighted(i => i.AvgTotalMinutes),
                SlowestStation = slowest?.Station,
                MaxAvgTotalMinutes = slowest?.AvgTotalMinutes ?? 0
            }
        };
    }

    // ---------------------------------------------------------------
    // TRANSACTIONS (paged, filtered)
    // ---------------------------------------------------------------

    // One narrow row per matching order; totals and ordering come from these rows.
    private sealed class TxAgg
    {
        public int OrderID { get; set; }
        public DateTime PaidAt { get; set; }
        public decimal? Subtotal { get; set; }
        public decimal? ItemDiscountTotal { get; set; }
        public decimal? OrderDiscountTotal { get; set; }
        public decimal? TaxAmount { get; set; }
        public decimal? ReservationFee { get; set; }
        public decimal PaySum { get; set; }
        public decimal PayDiscount { get; set; }
        public decimal PayTax { get; set; }
        public decimal PayFee { get; set; }
        public decimal Refunded { get; set; }
    }

    // Order snapshot columns when present; otherwise legacy fallback from the payment rows.
    private static (decimal subtotal, decimal discount, decimal tax, decimal fee, decimal net) TxAmounts(TxAgg a)
    {
        if (a.Subtotal.HasValue)
        {
            var subtotal = a.Subtotal.Value;
            var discount = (a.ItemDiscountTotal ?? 0) + (a.OrderDiscountTotal ?? 0);
            var tax = a.TaxAmount ?? 0;
            var fee = a.ReservationFee ?? 0;
            return (subtotal, discount, tax, fee, subtotal - discount + tax + fee);
        }
        var net = a.PaySum;
        return (net + a.PayDiscount - a.PayTax - a.PayFee, a.PayDiscount, a.PayTax, a.PayFee, net);
    }

    public async Task<TransactionsPageDto> GetTransactionsPagedAsync(TransactionQueryDto q)
    {
        var (startUtc, endExclusiveUtc) = _clock.ToUtcRange(q.StartDate, q.EndDate);

        var orders = _db.Orders.AsNoTracking()
            .Where(o => o.PaidAt != null && o.PaidAt >= startUtc && o.PaidAt < endExclusiveUtc);

        if (!string.IsNullOrWhiteSpace(q.OrderType))
        {
            orders = q.OrderType.Equals("DineIn", StringComparison.OrdinalIgnoreCase)
                ? orders.Where(o => o is DineInOrder)
                : orders.Where(o => !(o is DineInOrder));
        }

        if (!string.IsNullOrWhiteSpace(q.PaymentMethod)
            && Enum.TryParse<PaymentMethod>(q.PaymentMethod, true, out var method))
            orders = orders.Where(o => o.Payments.Any(p => p.PaymentMethod == method));

        if (q.StaffId.HasValue)
        {
            var staffId = q.StaffId.Value;
            // Staff who took the FINAL payment: the one shown as "processed by" on the row.
            orders = orders.Where(o => o.Payments
                .OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.PaymentID)
                .Select(p => p.ProcessedByStaffID)
                .FirstOrDefault() == staffId);
        }

        if (!string.IsNullOrWhiteSpace(q.InvoiceNumber))
        {
            var inv = q.InvoiceNumber.Trim();
            orders = q.InvoiceExact
                ? orders.Where(o => o.InvoiceNumber == inv)
                : orders.Where(o => o.InvoiceNumber.Contains(inv));
        }

        // Query 1: one narrow row per matching order.
        var agg = await orders
            .Select(o => new TxAgg
            {
                OrderID = o.OrderID,
                PaidAt = o.PaidAt!.Value,
                Subtotal = o.Subtotal,
                ItemDiscountTotal = o.ItemDiscountTotal,
                OrderDiscountTotal = o.OrderDiscountTotal,
                TaxAmount = o.TaxAmount,
                ReservationFee = o.ReservationFee,
                PaySum = o.Payments.Sum(p => p.Amount),
                PayDiscount = o.Payments.Sum(p => p.DiscountAmount),
                PayTax = o.Payments.Sum(p => p.TaxAmount),
                PayFee = o.Payments.Sum(p => p.ReservationFee),
                Refunded = _db.Refunds.Where(r => r.Payment.OrderID == o.OrderID).Sum(r => r.Amount)
            })
            .ToListAsync();

        var totals = new TransactionsTotalsDto { OrderCount = agg.Count };
        foreach (var a in agg)
        {
            var (sub, disc, tax, fee, net) = TxAmounts(a);
            totals.Subtotal += sub;
            totals.DiscountAmount += disc;
            totals.TaxAmount += tax;
            totals.ReservationFee += fee;
            totals.NetAmount += net;
            totals.TotalRefunded += a.Refunded;
        }

        var page = agg
            .OrderByDescending(a => a.PaidAt).ThenByDescending(a => a.OrderID)
            .Skip((q.Page - 1) * q.PageSize)
            .Take(q.PageSize)
            .ToList();

        var result = new TransactionsPageDto
        {
            Page = q.Page,
            PageSize = q.PageSize,
            TotalCount = agg.Count,
            TotalPages = (int)Math.Ceiling(agg.Count / (double)q.PageSize),
            Totals = totals
        };
        if (page.Count == 0) return result;

        var ids = page.Select(a => a.OrderID).ToList();

        // Query 2: the page's orders with customer and payments. Query 3: tables of dine-in orders.
        var details = await _db.Orders.AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Payments).ThenInclude(p => p.ProcessedByStaff)
            .Where(o => ids.Contains(o.OrderID))
            .ToDictionaryAsync(o => o.OrderID);

        var tableByOrder = (await _db.DineInOrders.AsNoTracking()
                .Where(d => ids.Contains(d.OrderID))
                .Select(d => new { d.OrderID, d.Table.TableNumber })
                .ToListAsync())
            .ToDictionary(d => d.OrderID, d => d.TableNumber);

        foreach (var a in page)
        {
            var o = details[a.OrderID];
            var payments = o.Payments.OrderBy(p => p.PaymentDate).ThenBy(p => p.PaymentID).ToList();
            var final = payments.LastOrDefault();
            var (sub, disc, tax, fee, net) = TxAmounts(a);

            var methods = payments.Select(p => p.PaymentMethod).Distinct().ToList();
            tableByOrder.TryGetValue(a.OrderID, out var tableNumber);

            result.Items.Add(new TransactionRowDto
            {
                OrderID = o.OrderID,
                DailyOrderNumber = o.DailyOrderNumber,
                OrderBusinessDate = o.OrderBusinessDate,
                InvoiceNumber = o.InvoiceNumber,
                OrderType = tableByOrder.ContainsKey(o.OrderID) ? "DineIn" : "Takeaway",
                TableNumber = tableNumber,
                CustomerName = o.Customer?.Name,
                ProcessedByStaffName = final?.ProcessedByStaff?.Name,
                PaymentDate = final?.PaymentDate,
                Subtotal = sub,
                DiscountAmount = disc,
                TaxAmount = tax,
                ReservationFee = fee,
                NetAmount = net,
                PaymentMethod = methods.Count == 1 ? methods[0].ToString() : "Split",
                Payments = payments.Select(p => new TransactionPaymentDto
                {
                    PaymentID = p.PaymentID,
                    PaymentMethod = p.PaymentMethod.ToString(),
                    Amount = p.Amount,
                    PaymentDate = p.PaymentDate
                }).ToList(),
                TotalRefunded = a.Refunded
            });
        }

        return result;
    }
}
