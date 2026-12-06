using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartOrderSystem.Data;
using SmartOrderSystem.Helpers;
using SmartOrderSystem.Models;
using SmartOrderSystem.ViewModels;
using MySqlConnector;
using System.Data;

namespace SmartOrderSystem.Controllers
{
    public class OrderController : Controller
    {
        public static readonly string[] CancelReasons = { "Changed my mind", "Ordered by mistake", "Wrong size or variant selected", "Found a better price elsewhere", "Delivery takes too long", "Need to change address or contact details", "Others" };

        private readonly ApplicationDbContext _context;

        public OrderController(ApplicationDbContext context)
        {
            _context = context;
        }

        private static bool IsRetryableLockFailure(Exception exception)
        {
            for (Exception? current = exception; current != null; current = current.InnerException)
            {
                if (current is MySqlException mysqlException &&
                    (mysqlException.Number == 1213 || mysqlException.Number == 1205))
                    return true;
            }

            return false;
        }

        private async Task<int?> GetCurrentCustomerIdAsync()
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrWhiteSpace(email))
                return null;

            return await _context.Customers
                .Where(c => c.email == email)
                .Select(c => (int?)c.customer_id)
                .FirstOrDefaultAsync();
        }

        // GET: /Order - "My Orders"
        public async Task<IActionResult> Index(string? tab, string? sort)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var normalizedTab = string.IsNullOrWhiteSpace(tab) ? "All" : tab;
            var normalizedSort = string.IsNullOrWhiteSpace(sort) ? "recent" : sort;

            var orders = await _context.Orders
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.ShoeInventory)
                        .ThenInclude(si => si!.ShoeCatalog)
                .Where(o => o.customer_id == customerId)
                .ToListAsync();

            var vm = new CustomerOrderListViewModel
            {
                CurrentTab = normalizedTab,
                CurrentSort = normalizedSort,
                AllCount = orders.Count,
                PendingCount = orders.Count(o => o.status == "Pending"),
                ConfirmedCount = orders.Count(o => o.status == "Confirmed"),
                PreparingCount = orders.Count(o => o.status == "Preparing"),
                InTransitCount = orders.Count(o => o.status == "In Transit"),
                DeliveredCount = orders.Count(o => o.status == "Delivered"),
                CompletedCount = orders.Count(o => o.status == "Completed"),
                CancelledCount = orders.Count(o => o.status == "Cancelled")
            };

            var filtered = normalizedTab == "All"
                ? orders
                : orders.Where(o => o.status == normalizedTab).ToList();

            filtered = normalizedSort switch
            {
                "oldest" => filtered.OrderBy(o => o.order_date).ToList(),
                _ => filtered.OrderByDescending(o => o.order_date).ToList()
            };

            vm.Orders = filtered.Select(o =>
            {
                var firstItem = o.OrderItems.FirstOrDefault();
                var catalog = firstItem?.ShoeInventory?.ShoeCatalog;

                return new CustomerOrderCardViewModel
                {
                    OrderId = o.order_id,
                    OrderDate = o.order_date,
                    TotalAmount = o.total_amount,
                    Status = o.status,
                    FirstItemName = catalog?.model_name ?? "Unknown",
                    FirstItemBrand = catalog?.brand ?? "Unknown",
                    FirstItemImagePath = catalog?.image_path,
                    FirstItemSize = firstItem?.ShoeInventory?.size,
                    FirstItemQuantity = firstItem?.quantity ?? 0,
                    TotalDistinctItems = o.OrderItems.Count
                };
            }).ToList();

            return View(vm);
        }

        // POST: /Order/Cancel
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id, string? reason)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var finalReason = CancelReasons.FirstOrDefault(r => string.Equals(r, reason?.Trim(), StringComparison.Ordinal));
            if (finalReason == null)
            {
                TempData["OrderError"] = "Select a reason for cancelling.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var customerIdValue = customerId.Value;

            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                var order = await _context.Orders
                    .FromSqlInterpolated($"SELECT * FROM orders WHERE order_id = {id} AND customer_id = {customerIdValue} FOR UPDATE")
                    .FirstOrDefaultAsync();

                if (order == null)
                    return NotFound();

                await _context.Entry(order).Collection(o => o.OrderItems).LoadAsync();

                var currentStatus = order.status?.Trim();
                var isPending = string.Equals(currentStatus, "Pending", StringComparison.OrdinalIgnoreCase);
                var isConfirmed = string.Equals(currentStatus, "Confirmed", StringComparison.OrdinalIgnoreCase);
                if (!isPending && !isConfirmed)
                {
                    TempData["OrderError"] = $"This order can't be cancelled anymore. Current status: {order.status}.";
                    return RedirectToAction(nameof(Details), new { id });
                }

                if (isConfirmed)
                {
                    var refundedQuantities = order.OrderItems
                        .GroupBy(item => item.inventory_id)
                        .ToDictionary(group => group.Key, group => group.Sum(item => item.quantity));

                    var inventoryIds = refundedQuantities.Keys.OrderBy(x => x).ToList();
                    var lockedInventory = await _context.LockInventoryRowsAsync(inventoryIds);

                    foreach (var refunded in refundedQuantities)
                    {
                        if (lockedInventory.TryGetValue(refunded.Key, out var shoe))
                            shoe.quantity_in_stock += refunded.Value;
                    }
                }

                order.status = "Cancelled";
                order.shipping_status = "Cancelled";
                order.cancellation_reason = finalReason;
                order.updated_at = PhTime.Now;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (Exception ex) when (IsRetryableLockFailure(ex))
            {
                await transaction.RollbackAsync();
                TempData["OrderError"] = "Your order couldn't be cancelled right now. Try again.";
                return RedirectToAction(nameof(Details), new { id });
            }

            TempData["OrderSuccess"] = "Your order has been cancelled.";
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestReturn(int id, string? reason)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.order_id == id && o.customer_id == customerId.Value);

            if (order == null)
                return NotFound();

            if (!string.Equals(order.status?.Trim(), "Delivered", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(order.status?.Trim(), "Completed", StringComparison.OrdinalIgnoreCase))
            {
                TempData["OrderError"] = "Returns can only be requested for delivered or completed orders.";
                return RedirectToAction(nameof(Details), new { id });
            }

            const string existingReturnMessage = "A return request has already been submitted for this order.";
            if (await _context.OrderReturns.AnyAsync(returnRequest => returnRequest.order_id == id))
            {
                TempData["OrderError"] = existingReturnMessage;
                return RedirectToAction(nameof(Details), new { id });
            }

            var selectedReason = ReturnPolicy.Reasons.FirstOrDefault(returnReason =>
                string.Equals(returnReason.Name, reason?.Trim(), StringComparison.Ordinal));
            if (selectedReason == null)
            {
                TempData["OrderError"] = "Select a valid return reason.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var now = PhTime.Now;
            var deliveredAt = order.updated_at ?? order.order_date;
            if (!ReturnPolicy.IsWithinWindow(selectedReason.Name, deliveredAt, now))
            {
                TempData["OrderError"] = "The return period for this reason has passed.";
                return RedirectToAction(nameof(Details), new { id });
            }

            _context.OrderReturns.Add(new OrderReturn
            {
                order_id = order.order_id,
                customer_id = customerId.Value,
                reason = selectedReason.Name,
                status = "Requested",
                requested_at = now,
                updated_at = now
            });
            _context.Notifications.Add(new Notification
            {
                customer_id = customerId.Value,
                order_id = order.order_id,
                type = "ReturnRequested",
                title = "Return Requested",
                message = $"Your return request for order #ORD-{order.order_id:D4} has been received and is awaiting review.",
                created_at = now,
                is_read = false
            });

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (
                ex.GetBaseException() is MySqlException { Number: 1062 })
            {
                TempData["OrderError"] = existingReturnMessage;
                return RedirectToAction(nameof(Details), new { id });
            }

            TempData["OrderSuccess"] = "Your return request has been submitted for review.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // GET: /Order/Details
        public async Task<IActionResult> Details(int id, string? tab, string? sort)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var order = await _context.Orders
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.ShoeInventory)
                        .ThenInclude(si => si!.ShoeCatalog)
                .FirstOrDefaultAsync(o => o.order_id == id && o.customer_id == customerId);

            if (order == null)
                return NotFound();

            var shoeIds = order.OrderItems
                .Select(i => i.ShoeInventory?.ShoeCatalog?.shoe_id ?? 0)
                .Distinct()
                .ToList();

            var ratingsByShoeId = await _context.ProductRatings
                .Where(r => shoeIds.Contains(r.shoe_id) && r.customer_id == customerId.Value)
                .ToDictionaryAsync(r => r.shoe_id, r => (int?)r.rating);

            var returnRequest = await _context.OrderReturns
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.order_id == order.order_id);
            var deliveredAt = order.updated_at ?? order.order_date;
            var canRequestReturn =
                (string.Equals(order.status?.Trim(), "Delivered", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(order.status?.Trim(), "Completed", StringComparison.OrdinalIgnoreCase)) &&
                returnRequest == null;

            var vm = new CustomerOrderDetailsViewModel
            {
                OrderId = order.order_id,
                OrderDate = order.order_date,
                UpdatedAt = order.updated_at,
                Status = order.status ?? string.Empty,
                PaymentMethod = order.payment_method,
                PaymentStatus = order.payment_status,
                Courier = order.courier,
                TrackingNumber = order.tracking_number,
                CancellationReason = order.cancellation_reason,
                ReturnStatus = returnRequest?.status,
                ReturnReason = returnRequest?.reason,
                ReturnResolution = returnRequest?.resolution,
                ReturnAdminResponse = returnRequest?.admin_response,
                CanRequestReturn = canRequestReturn,
                DeliveredAt = deliveredAt,
                TotalAmount = order.total_amount,
                ShippingFee = order.shipping_fee,
                ReturnTab = string.IsNullOrWhiteSpace(tab) ? "All" : tab,
                ReturnSort = string.IsNullOrWhiteSpace(sort) ? "recent" : sort,
                Items = order.OrderItems.Select(i =>
                {
                    var shoeId = i.ShoeInventory?.ShoeCatalog?.shoe_id ?? 0;

                    return new CustomerOrderItemViewModel
                    {
                        ShoeId = shoeId,
                        ShoeName = i.ShoeInventory?.ShoeCatalog?.model_name ?? "Unknown",
                        Brand = i.ShoeInventory?.ShoeCatalog?.brand ?? "Unknown",
                        Category = i.ShoeInventory?.ShoeCatalog?.category ?? "Unknown",
                        ImagePath = i.ShoeInventory?.ShoeCatalog?.image_path,
                        Size = i.ShoeInventory?.size ?? 0,
                        Quantity = i.quantity,
                        ItemPrice = i.item_price,
                        ExistingRating = ratingsByShoeId.TryGetValue(shoeId, out var rating) ? rating : null
                    };
                }).ToList()
            };

            return View(vm);
        }
    }
}