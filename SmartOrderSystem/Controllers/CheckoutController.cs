using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using SmartOrderSystem.Data;
using SmartOrderSystem.Helpers;
using SmartOrderSystem.Models;
using SmartOrderSystem.Services;
using SmartOrderSystem.ViewModels;

namespace SmartOrderSystem.Controllers
{
    public class CheckoutController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IEmailService _emailService;
        private readonly ILogger<CheckoutController> _logger;
        private const string SessionKey = "CheckoutState";
        private const string NotServiceableMessage = "Sorry, we currently deliver only within Misamis Oriental, including Cagayan de Oro. Please select an eligible delivery address to continue.";

        public CheckoutController(ApplicationDbContext context, IEmailService emailService, ILogger<CheckoutController> logger)
        {
            _context = context;
            _emailService = emailService;
            _logger = logger;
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

        private CheckoutSessionState? GetState()
        {
            var json = HttpContext.Session.GetString(SessionKey);
            return json == null ? null : JsonSerializer.Deserialize<CheckoutSessionState>(json);
        }

        private void SaveState(CheckoutSessionState state)
        {
            HttpContext.Session.SetString(SessionKey, JsonSerializer.Serialize(state));
        }

        private static bool IsRetryableCheckoutLockFailure(Exception exception)
        {
            for (Exception? current = exception; current != null; current = current.InnerException)
            {
                if (current is MySqlException mysqlException &&
                    (mysqlException.Number == 1213 || mysqlException.Number == 1205))
                    return true;
            }

            return false;
        }

        public async Task<IActionResult> Index()
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var cartItems = await _context.CartItems
                .Include(c => c.Shoe)
                    .ThenInclude(s => s.Promotions)
                .Where(c => c.CustomerId == customerId)
                .ToListAsync();

            if (!cartItems.Any())
            {
                TempData["Error"] = "Your cart is empty.";
                return RedirectToAction("Index", "Cart");
            }

            var state = new CheckoutSessionState { CartItemIds = cartItems.Select(c => c.CartItemId).ToList() };
            await PrefillAddressAsync(state, customerId.Value);
            SaveState(state);

            var address = state.SelectedAddressId.HasValue
                ? await _context.CustomerAddresses.FirstOrDefaultAsync(a =>
                    a.address_id == state.SelectedAddressId.Value && a.customer_id == customerId.Value)
                : null;
            if (address == null || !ShippingHelper.IsServiceable(address.province, address.city))
                return RedirectToAction(nameof(Delivery));

            var destination = new ShippingDestination(address.province, address.city, address.barangay);
            var summary = await BuildOrderSummaryAsync(state, customerId.Value, destination);
            return summary == null ? NotFound() : View(summary);
        }

        private async Task<CheckoutOrderSummaryViewModel?> BuildOrderSummaryFromReservationAsync(
            int reservationId,
            ShippingDestination? destination)
        {
            var reservation = await _context.Reservations
                .Include(r => r.ShoeInventory)
                    .ThenInclude(si => si!.ShoeCatalog)
                        .ThenInclude(catalog => catalog!.Promotions)
                .FirstOrDefaultAsync(r => r.reservation_id == reservationId);

            var catalog = reservation?.ShoeInventory?.ShoeCatalog;
            if (reservation == null || catalog == null)
                return null;

            var pricing = PromotionHelper.CalculatePrice(catalog, reservation.quantity);
            var serviceable = destination != null && ShippingHelper.IsServiceable(destination.Province, destination.City);
            var totals = serviceable
                ? ShippingHelper.CalculateTotals(pricing.Subtotal, destination)
                : (Subtotal: pricing.Subtotal, Shipping: 0m, Total: pricing.Subtotal);

            return new CheckoutOrderSummaryViewModel
            {
                ShoeName = catalog.model_name,
                Brand = catalog.brand,
                ImagePath = catalog.image_path,
                Size = reservation.ShoeInventory!.size,
                Quantity = reservation.quantity,
                UnitPrice = pricing.UnitPrice,
                Subtotal = pricing.Subtotal,
                ShippingFee = totals.Shipping,
                Total = totals.Total,
                IsServiceable = serviceable
            };
        }

        private async Task<CheckoutOrderSummaryViewModel?> BuildOrderSummaryFromInventoryAsync
        (
            int inventoryId,
            int quantity,
            ShippingDestination? destination)
        {
            var inventory = await _context.ShoeInventories
                .Include(i => i.ShoeCatalog)
                    .ThenInclude(catalog => catalog!.Promotions)
                .FirstOrDefaultAsync(i => i.inventory_id == inventoryId);

            var catalog = inventory?.ShoeCatalog;
            if (inventory == null || catalog == null || quantity <= 0)
                return null;

            var pricing = PromotionHelper.CalculatePrice(catalog, quantity);
            var serviceable = destination != null && ShippingHelper.IsServiceable(destination.Province, destination.City);
            var totals = serviceable
                ? ShippingHelper.CalculateTotals(pricing.Subtotal, destination)
                : (Subtotal: pricing.Subtotal, Shipping: 0m, Total: pricing.Subtotal);

            return new CheckoutOrderSummaryViewModel
            {
                ShoeName = catalog.model_name,
                Brand = catalog.brand,
                ImagePath = catalog.image_path,
                Size = inventory.size,
                Quantity = quantity,
                UnitPrice = pricing.UnitPrice,
                Subtotal = pricing.Subtotal,
                ShippingFee = totals.Shipping,
                Total = totals.Total,
                IsServiceable = serviceable
            };
        }

        private async Task<CheckoutOrderSummaryViewModel?> BuildOrderSummaryFromCartAsync
        (
            List<int> cartItemIds,
            int customerId,
            ShippingDestination? destination)
        {
            var cartItems = await _context.CartItems
                .Include(c => c.Shoe)
                    .ThenInclude(shoe => shoe.Promotions)
                .Where(c => c.CustomerId == customerId && cartItemIds.Contains(c.CartItemId))
                .ToListAsync();

            if (!cartItems.Any())
                return null;

            var summary = new CheckoutOrderSummaryViewModel();
            foreach (var item in cartItems)
            {
                var pricing = PromotionHelper.CalculatePrice(item.Shoe, item.Quantity);
                summary.Items.Add(new CheckoutCartItemViewModel
                {
                    ShoeName = item.Shoe.model_name,
                    Brand = item.Shoe.brand,
                    ImagePath = item.Shoe.image_path,
                    Size = item.Size,
                    Color = item.Color,
                    Quantity = item.Quantity,
                    UnitPrice = pricing.UnitPrice
                });
                summary.Subtotal += pricing.Subtotal;
            }

            var serviceable = destination != null && ShippingHelper.IsServiceable(destination.Province, destination.City);
            var totals = serviceable
                ? ShippingHelper.CalculateTotals(summary.Subtotal, destination)
                : (Subtotal: summary.Subtotal, Shipping: 0m, Total: summary.Subtotal);
            summary.ShippingFee = totals.Shipping;
            summary.Total = totals.Total;
            summary.IsServiceable = serviceable;
            return summary;
        }

        private async Task<CheckoutOrderSummaryViewModel?> BuildOrderSummaryAsync(
            CheckoutSessionState state,
            int customerId,
            ShippingDestination? destination)
        {
            if (state.CartItemIds.Any())
                return await BuildOrderSummaryFromCartAsync(state.CartItemIds, customerId, destination);

            if (state.ReservationId.HasValue)
                return await BuildOrderSummaryFromReservationAsync(state.ReservationId.Value, destination);

            if (state.InventoryId.HasValue && state.Quantity.HasValue)
                return await BuildOrderSummaryFromInventoryAsync(
                    state.InventoryId.Value,
                    state.Quantity.Value,
                    destination);

            return null;
        }

        public async Task<IActionResult> Delivery(int? reservationId, int? inventoryId, int? quantity)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            CheckoutSessionState? state;

            if (reservationId.HasValue)
            {
                var reservation = await _context.Reservations
                    .FirstOrDefaultAsync(r => r.reservation_id == reservationId.Value && r.customer_id == customerId);

                if (reservation == null)
                    return NotFound();

                if (reservation.status != "Approved")
                {
                    TempData["Error"] = "Only approved reservations can proceed to checkout.";
                    return RedirectToAction("Details", "Reservation", new { id = reservationId.Value });
                }

                if (reservation.converted_order_id.HasValue)
                {
                    TempData["Error"] = "This reservation has already been converted to an order.";
                    return RedirectToAction("Details", "Reservation", new { id = reservationId.Value });
                }

                state = new CheckoutSessionState { ReservationId = reservationId.Value };
                await PrefillAddressAsync(state, customerId.Value);
                SaveState(state);
            }
            else if (inventoryId.HasValue)
            {
                var qty = quantity.GetValueOrDefault(1);
                if (qty <= 0) qty = 1;

                var inventory = await _context.ShoeInventories
                    .Include(i => i.ShoeCatalog)
                    .FirstOrDefaultAsync(i => i.inventory_id == inventoryId.Value);

                if (inventory == null || inventory.ShoeCatalog == null)
                    return NotFound();

                if (qty > inventory.quantity_in_stock)
                {
                    TempData["Error"] = "Selected quantity exceeds available stock.";
                    return RedirectToAction("Details", "Shop", new { id = inventory.shoe_id });
                }

                state = new CheckoutSessionState { InventoryId = inventoryId.Value, Quantity = qty };
                await PrefillAddressAsync(state, customerId.Value);
                SaveState(state);
            }
            else
            {
                state = GetState();
                if (state == null)
                {
                    TempData["Error"] = "Your checkout session has expired. Please start again.";
                    return RedirectToAction("Index", "Shop");
                }
            }

            var savedAddresses = await _context.CustomerAddresses
                .Where(a => a.customer_id == customerId.Value)
                .OrderByDescending(a => a.is_default)
                .ThenByDescending(a => a.updated_at)
                .ToListAsync();

            var selected = savedAddresses.FirstOrDefault(a => a.address_id == state.SelectedAddressId) ??
                savedAddresses.FirstOrDefault(a =>
                a.recipient_name == state.FullName &&
                a.contact_number == state.PhoneNumber &&
                a.province == state.Province &&
                a.city == state.City &&
                a.barangay == state.Barangay &&
                a.street_address == state.Street &&
                a.landmark == state.Landmark) ?? savedAddresses.FirstOrDefault();

            var destination = selected != null
                ? new ShippingDestination(selected.province, selected.city, selected.barangay)
                : null;

            var summary = await BuildOrderSummaryAsync(state, customerId.Value, destination);
            if (summary == null)
                return NotFound();

            if (selected != null && state.SelectedAddressId != selected.address_id)
            {
                state.SelectedAddressId = selected.address_id;
                SaveState(state);
            }

            var vm = new CheckoutDeliveryViewModel
            {
                FullName = state.FullName ?? string.Empty,
                PhoneNumber = state.PhoneNumber ?? string.Empty,
                Province = state.Province ?? string.Empty,
                City = state.City ?? string.Empty,
                Barangay = state.Barangay ?? string.Empty,
                Street = state.Street ?? string.Empty,
                Landmark = state.Landmark,
                OrderSummary = summary,
                SavedAddresses = savedAddresses,
                SelectedAddressId = selected?.address_id,
                SelectedAddressServiceable = selected != null &&
                    ShippingHelper.IsServiceable(selected.province, selected.city)
            };

            return View(vm);
        }

        private async Task PrefillAddressAsync(CheckoutSessionState state, int customerId)
        {
            var defaultAddress = await _context.CustomerAddresses
                .Where(a => a.customer_id == customerId)
                .OrderByDescending(a => a.is_default)
                .ThenByDescending(a => a.updated_at)
                .FirstOrDefaultAsync();

            if (defaultAddress != null)
            {
                state.SelectedAddressId = defaultAddress.address_id;
                state.FullName = defaultAddress.recipient_name;
                state.PhoneNumber = defaultAddress.contact_number;
                state.Province = defaultAddress.province;
                state.City = defaultAddress.city;
                state.Barangay = defaultAddress.barangay;
                state.Street = defaultAddress.street_address;
                state.Landmark = defaultAddress.landmark;
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delivery(int SelectedAddressId)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var state = GetState();
            if (state == null)
            {
                TempData["Error"] = "Your checkout session has expired. Please start again.";
                return RedirectToAction("Index", "Shop");
            }

            var address = await _context.CustomerAddresses
                .FirstOrDefaultAsync(a => a.address_id == SelectedAddressId && a.customer_id == customerId.Value);

            if (address == null)
            {
                TempData["Error"] = "Please select a valid delivery address.";
                return RedirectToAction(nameof(Delivery));
            }

            if (!ShippingHelper.IsServiceable(address.province, address.city))
            {
                state.SelectedAddressId = address.address_id;
                state.FullName = address.recipient_name;
                state.PhoneNumber = address.contact_number;
                state.Province = address.province;
                state.City = address.city;
                state.Barangay = address.barangay;
                state.Street = address.street_address;
                state.Landmark = address.landmark;
                state.DeliveryCompleted = false;
                state.PaymentCompleted = false;
                SaveState(state);
                TempData["Error"] = NotServiceableMessage;
                return RedirectToAction(nameof(Delivery));
            }

            state.SelectedAddressId = address.address_id;
            state.FullName = address.recipient_name;
            state.PhoneNumber = address.contact_number;
            state.Province = address.province;
            state.City = address.city;
            state.Barangay = address.barangay;
            state.Street = address.street_address;
            state.Landmark = address.landmark;
            state.DeliveryCompleted = true;
            SaveState(state);

            return RedirectToAction(nameof(Payment));
        }

        [HttpGet]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> AddressServiceability(int? addressId)
        {
            Response.Headers.CacheControl = "no-store, no-cache, max-age=0";

            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return Unauthorized();

            var addresses = _context.CustomerAddresses
                .AsNoTracking()
                .Where(a => a.customer_id == customerId.Value);
            var address = addressId.HasValue
                ? await addresses.FirstOrDefaultAsync(a => a.address_id == addressId.Value)
                : await addresses.OrderByDescending(a => a.is_default)
                    .ThenByDescending(a => a.updated_at)
                    .FirstOrDefaultAsync();
            if (address == null)
                return addressId.HasValue
                    ? NotFound()
                    : Json(new { hasAddress = false, serviceable = false, shippingFee = (decimal?)null, message = (string?)null });

            var serviceable = ShippingHelper.IsServiceable(address.province, address.city);
            return Json(new
            {
                hasAddress = true,
                serviceable,
                shippingFee = serviceable
                    ? ShippingHelper.CalculateShipping(new ShippingDestination(address.province, address.city, address.barangay))
                    : (decimal?)null,
                message = serviceable ? null : NotServiceableMessage
            });
        }

        public async Task<IActionResult> Payment()
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var state = GetState();
            if (state == null || !state.DeliveryCompleted)
            {
                TempData["Error"] = "Please complete delivery details first.";
                return RedirectToAction(nameof(Delivery));
            }

            var address = state.SelectedAddressId.HasValue
                ? await _context.CustomerAddresses.FirstOrDefaultAsync(a =>
                    a.address_id == state.SelectedAddressId.Value && a.customer_id == customerId.Value)
                : null;
            if (address == null || !ShippingHelper.IsServiceable(address.province, address.city))
            {
                state.DeliveryCompleted = false;
                state.PaymentCompleted = false;
                SaveState(state);
                TempData["Error"] = NotServiceableMessage;
                return RedirectToAction(nameof(Delivery));
            }

            var destination = new ShippingDestination(address.province, address.city, address.barangay);
            var summary = await BuildOrderSummaryAsync(state, customerId.Value, destination);
            if (summary == null)
                return NotFound();

            var vm = new CheckoutPaymentViewModel
            {
                PaymentMethod = state.PaymentMethod ?? "Cash on Delivery",
                CheckoutRequestKey = state.CheckoutRequestKey ?? Guid.NewGuid(),
                OrderSummary = summary
            };

            state.CheckoutRequestKey = vm.CheckoutRequestKey;
            SaveState(state);

            return View(vm);
        }

        // POST: /Checkout/Confirmation - creates the order. POST-only: a state-changing
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmation(string PaymentMethod, Guid CheckoutRequestKey)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            var state = GetState();
            if (state == null || !state.DeliveryCompleted)
            {
                TempData["Error"] = "Please complete the checkout steps first.";
                return RedirectToAction(nameof(Delivery));
            }

            var selectedAddress = state.SelectedAddressId.HasValue
                ? await _context.CustomerAddresses.FirstOrDefaultAsync(a =>
                    a.address_id == state.SelectedAddressId.Value && a.customer_id == customerId.Value)
                : null;
            if (selectedAddress == null || !ShippingHelper.IsServiceable(selectedAddress.province, selectedAddress.city))
            {
                state.DeliveryCompleted = false;
                state.PaymentCompleted = false;
                SaveState(state);
                TempData["Error"] = NotServiceableMessage;
                return RedirectToAction(nameof(Delivery));
            }

            if (!string.Equals(PaymentMethod, "Cash on Delivery", StringComparison.Ordinal))
            {
                TempData["Error"] = "Please select a valid payment method.";
                return RedirectToAction(nameof(Payment));
            }

            state.PaymentMethod = string.IsNullOrWhiteSpace(PaymentMethod) ? "Cash on Delivery" : PaymentMethod;
            if (CheckoutRequestKey == Guid.Empty)
                CheckoutRequestKey = state.CheckoutRequestKey ?? Guid.NewGuid();
            state.CheckoutRequestKey = CheckoutRequestKey;
            state.PaymentCompleted = true;
            SaveState(state);

            if (state.CreatedOrderId.HasValue)
                return RedirectToAction(nameof(Confirmation), new { orderId = state.CreatedOrderId.Value });

            async Task<IActionResult?> SaveOrderOrRedirectAsync(Order newOrder)
            {
                _context.Orders.Add(newOrder);
                try
                {
                    await _context.SaveChangesAsync();
                    return null;
                }
                catch (DbUpdateException ex)
                    when (ex.InnerException is MySqlException mysqlException
                        && mysqlException.Number == 1062
                        && mysqlException.Message.Contains("IX_orders_checkout_request_key", StringComparison.OrdinalIgnoreCase))
                {
                    var existingOrder = await _context.Orders
                        .AsNoTracking()
                        .FirstOrDefaultAsync(o => o.checkout_request_key == CheckoutRequestKey.ToString()
                            && o.customer_id == customerId.Value);
                    if (existingOrder == null)
                        throw;

                    return RedirectToAction(nameof(Confirmation), new { orderId = existingOrder.order_id });
                }
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                Order order;
                var orderAddress = state.SelectedAddressId.HasValue
                    ? await _context.CustomerAddresses.FirstOrDefaultAsync(a =>
                        a.address_id == state.SelectedAddressId.Value && a.customer_id == customerId.Value)
                    : null;

                if (orderAddress == null || !ShippingHelper.IsServiceable(orderAddress.province, orderAddress.city))
                {
                    await transaction.RollbackAsync();
                    state.DeliveryCompleted = false;
                    state.PaymentCompleted = false;
                    SaveState(state);
                    TempData["Error"] = NotServiceableMessage;
                    return RedirectToAction(nameof(Delivery));
                }

            if (state.CartItemIds.Any())
            {
                var cartItems = await _context.CartItems
                    .Include(c => c.Shoe)
                        .ThenInclude(shoe => shoe.Promotions)
                    .Where(c => c.CustomerId == customerId && state.CartItemIds.Contains(c.CartItemId))
                    .ToListAsync();

                if (!cartItems.Any())
                    return NotFound();

                var inventoryTargets = new Dictionary<(int ShoeId, decimal Size), int>();
                foreach (var item in cartItems)
                {
                    if (item.Quantity <= 0)
                    {
                        TempData["Error"] = $"Invalid quantity for {item.Shoe.model_name}.";
                        HttpContext.Session.Remove(SessionKey);
                        await transaction.RollbackAsync();
                        return RedirectToAction("Index", "Cart");
                    }

                    if (!decimal.TryParse(item.Size, out var parsedSize))
                    {
                        TempData["Error"] = $"Selected size for {item.Shoe.model_name} is invalid.";
                        HttpContext.Session.Remove(SessionKey);
                        await transaction.RollbackAsync();
                        return RedirectToAction("Index", "Cart");
                    }

                    var inventoryId = await _context.ShoeInventories
                        .Where(i => i.shoe_id == item.ShoeId && i.size == parsedSize)
                        .Select(i => (int?)i.inventory_id)
                        .FirstOrDefaultAsync();

                    if (!inventoryId.HasValue)
                    {
                        TempData["Error"] = $"Selected quantity for {item.Shoe.model_name} is no longer available.";
                        HttpContext.Session.Remove(SessionKey);
                        await transaction.RollbackAsync();
                        return RedirectToAction("Index", "Cart");
                    }

                    inventoryTargets[(item.ShoeId, parsedSize)] = inventoryId.Value;
                }

                var lockedInventory = await _context.LockInventoryRowsAsync(inventoryTargets.Values);
                var cartInventory = new List<(CartItem Item, ShoeInventory Inventory)>();
                foreach (var item in cartItems)
                {
                    if (!decimal.TryParse(item.Size, out var parsedSize))
                    {
                        await transaction.RollbackAsync();
                        return RedirectToAction("Index", "Cart");
                    }

                    var inventoryId = inventoryTargets[(item.ShoeId, parsedSize)];
                    if (!lockedInventory.TryGetValue(inventoryId, out var inventory) ||
                        inventory.quantity_in_stock < item.Quantity)
                    {
                        TempData["Error"] = $"Selected quantity for {item.Shoe.model_name} is no longer available.";
                        HttpContext.Session.Remove(SessionKey);
                        await transaction.RollbackAsync();
                        return RedirectToAction("Index", "Cart");
                    }

                    cartInventory.Add((item, inventory));
                }

                var pricingByCartItemId = cartItems.ToDictionary(
                    item => item.CartItemId,
                    item => PromotionHelper.CalculatePrice(item.Shoe, item.Quantity));
                var subtotal = pricingByCartItemId.Values.Sum(pricing => pricing.Subtotal);
                var totals = ShippingHelper.CalculateTotals(
                    subtotal,
                    new ShippingDestination(orderAddress.province, orderAddress.city, orderAddress.barangay));

                order = new Order
                {
                    customer_id = customerId.Value,
                    address_id = orderAddress.address_id,
                    shipping_fee = totals.Shipping,
                    total_amount = totals.Total,
                    status = "Confirmed",
                    payment_method = state.PaymentMethod ?? "Cash on Delivery",
                    payment_status = "Unpaid",
                    order_date = PhTime.Now,
                    shipping_status = "Confirmed",
                    checkout_request_key = CheckoutRequestKey.ToString()
                };
                var duplicateResult = await SaveOrderOrRedirectAsync(order);
                if (duplicateResult != null) return duplicateResult;

                foreach (var entry in cartInventory)
                {
                    _context.OrderItems.Add(new OrderItem
                    {
                        order_id = order.order_id,
                        inventory_id = entry.Inventory.inventory_id,
                        quantity = entry.Item.Quantity,
                        item_price = pricingByCartItemId[entry.Item.CartItemId].UnitPrice
                    });
                    entry.Inventory.quantity_in_stock -= entry.Item.Quantity;
                    _context.CartItems.Remove(entry.Item);
                }
                await _context.SaveChangesAsync();
            }
            else if (state.ReservationId.HasValue)
            {
                var reservation = await _context.Reservations
                    .Include(r => r.ShoeInventory)
                        .ThenInclude(si => si!.ShoeCatalog)
                            .ThenInclude(catalog => catalog!.Promotions)
                    .FirstOrDefaultAsync(r => r.reservation_id == state.ReservationId.Value && r.customer_id == customerId);

                if (reservation == null)
                    return NotFound();

                if (reservation.status != "Approved" || reservation.converted_order_id.HasValue)
                {
                    TempData["Error"] = "This reservation is no longer eligible for checkout.";
                    HttpContext.Session.Remove(SessionKey);
                    await transaction.RollbackAsync();
                    return RedirectToAction("Index", "Reservation");
                }

                var inventoryId = reservation.inventory_id;
                var lockedInventory = await _context.LockInventoryRowsAsync(new[] { inventoryId });
                if (!lockedInventory.TryGetValue(inventoryId, out var inventory))
                {
                    TempData["Error"] = "This reservation has invalid product information.";
                    await transaction.RollbackAsync();
                    return RedirectToAction("Details", "Reservation", new { id = state.ReservationId.Value });
                }

                inventory = await _context.ShoeInventories
                    .Include(i => i.ShoeCatalog)
                        .ThenInclude(catalog => catalog!.Promotions)
                    .FirstOrDefaultAsync(i => i.inventory_id == inventoryId);

                var catalog = inventory?.ShoeCatalog;
                if (inventory == null || catalog == null || reservation.quantity <= 0)
                {
                    TempData["Error"] = "This reservation has invalid product information.";
                    await transaction.RollbackAsync();
                    return RedirectToAction("Details", "Reservation", new { id = state.ReservationId.Value });
                }

                if (inventory.quantity_in_stock < reservation.quantity)
                {
                    TempData["Error"] = "The reserved item is no longer available in sufficient quantity.";
                    await transaction.RollbackAsync();
                    return RedirectToAction("Details", "Reservation", new { id = state.ReservationId.Value });
                }

                var pricing = PromotionHelper.CalculatePrice(catalog, reservation.quantity);
                var totals = ShippingHelper.CalculateTotals(
                    pricing.Subtotal,
                    new ShippingDestination(orderAddress.province, orderAddress.city, orderAddress.barangay));

                order = new Order
                {
                    customer_id = customerId.Value,
                    address_id = orderAddress.address_id,
                    shipping_fee = totals.Shipping,
                    total_amount = totals.Total,
                    status = "Confirmed",
                    payment_method = state.PaymentMethod ?? "Cash on Delivery",
                    payment_status = "Unpaid",
                    order_date = PhTime.Now,
                    shipping_status = "Confirmed",
                    checkout_request_key = CheckoutRequestKey.ToString()
                };
                var duplicateResult = await SaveOrderOrRedirectAsync(order);
                if (duplicateResult != null) return duplicateResult;

                _context.OrderItems.Add(new OrderItem
                {
                    order_id = order.order_id,
                    inventory_id = inventory.inventory_id,
                    quantity = reservation.quantity,
                    item_price = pricing.UnitPrice
                });

                reservation.status = "Converted";
                reservation.converted_order_id = order.order_id;
                await _context.SaveChangesAsync();
            }
            else if (state.InventoryId.HasValue && state.Quantity.HasValue)
            {
                var lockedInventory = await _context.LockInventoryRowsAsync(new[] { state.InventoryId.Value });
                if (!lockedInventory.TryGetValue(state.InventoryId.Value, out var inventory))
                {
                    await transaction.RollbackAsync();
                    return NotFound();
                }

                inventory = await _context.ShoeInventories
                    .Include(i => i.ShoeCatalog)
                        .ThenInclude(catalog => catalog!.Promotions)
                    .FirstOrDefaultAsync(i => i.inventory_id == state.InventoryId.Value);

                var catalog = inventory?.ShoeCatalog;
                if (inventory == null || catalog == null)
                    return NotFound();

                var qty = state.Quantity.Value;
                if (qty <= 0 || qty > inventory.quantity_in_stock)
                {
                    TempData["Error"] = "Selected quantity is no longer available.";
                    HttpContext.Session.Remove(SessionKey);
                    await transaction.RollbackAsync();
                    return RedirectToAction("Details", "Shop", new { id = inventory.shoe_id });
                }

                var pricing = PromotionHelper.CalculatePrice(catalog, qty);
                var totals = ShippingHelper.CalculateTotals(
                    pricing.Subtotal,
                    new ShippingDestination(orderAddress.province, orderAddress.city, orderAddress.barangay));

                order = new Order
                {
                    customer_id = customerId.Value,
                    address_id = orderAddress.address_id,
                    shipping_fee = totals.Shipping,
                    total_amount = totals.Total,
                    status = "Confirmed",
                    payment_method = state.PaymentMethod ?? "Cash on Delivery",
                    payment_status = "Unpaid",
                    order_date = PhTime.Now,
                    shipping_status = "Confirmed",
                    checkout_request_key = CheckoutRequestKey.ToString()
                };
                var duplicateResult = await SaveOrderOrRedirectAsync(order);
                if (duplicateResult != null) return duplicateResult;

                _context.OrderItems.Add(new OrderItem
                {
                    order_id = order.order_id,
                    inventory_id = inventory.inventory_id,
                    quantity = qty,
                    item_price = pricing.UnitPrice
                });

                inventory.quantity_in_stock -= qty;
                await _context.SaveChangesAsync();
            }
            else
            {
                return NotFound();
            }

                await transaction.CommitAsync();

                state.CreatedOrderId = order.order_id;
                SaveState(state);

                try
                {
                    var customer = await _context.Customers
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c => c.customer_id == order.customer_id);
                    if (customer != null)
                    {
                        await _emailService.SendEmailAsync(
                            customer.email,
                            customer.full_name,
                            $"Order Confirmation - #ORD-{order.order_id:D4}",
                            $@"<div style=""font-family:Arial,sans-serif;color:#1e293b"">
  <h2>Thank you for your order</h2>
  <p>Hi {customer.full_name},</p>
  <p>Your order <strong>#ORD-{order.order_id:D4}</strong> has been confirmed.</p>
  <p>Order total: <strong>{order.total_amount:C}</strong></p>
  <p>Payment method: <strong>{order.payment_method}</strong></p>
</div>");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send order confirmation email for order {OrderId}", order.order_id);
                }

                return RedirectToAction(nameof(Confirmation), new { orderId = order.order_id });
            }
            catch (Exception ex) when (IsRetryableCheckoutLockFailure(ex))
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "Another customer is completing an order for this item. Please retry checkout.";
                return RedirectToAction(nameof(Payment));
            }
        }

        [HttpGet]
        public async Task<IActionResult> Confirmation(int orderId)
        {
            var customerId = await GetCurrentCustomerIdAsync();
            if (customerId == null)
                return RedirectToAction("Login", "Account");

            return await ShowConfirmation(orderId, customerId.Value);
        }

        private async Task<IActionResult> ShowConfirmation(int orderId, int customerId)
        {
            var order = await _context.Orders
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.ShoeInventory)
                        .ThenInclude(si => si!.ShoeCatalog)
                .FirstOrDefaultAsync(o => o.order_id == orderId);

            if (order == null || order.customer_id != customerId)
                return NotFound();

            var firstItem = order.OrderItems.FirstOrDefault();
            var catalog = firstItem?.ShoeInventory?.ShoeCatalog;

            var vm = new CheckoutConfirmationViewModel
            {
                OrderId = order.order_id,
                OrderDate = order.order_date,
                PaymentMethod = order.payment_method ?? "Cash on Delivery",
                TotalAmount = order.total_amount,
                ShippingFee = order.shipping_fee,
                ShoeName = catalog?.model_name ?? "Unknown",
                Brand = catalog?.brand ?? "Unknown",
                ImagePath = catalog?.image_path,
                Size = firstItem?.ShoeInventory?.size ?? 0,
                Quantity = firstItem?.quantity ?? 0,
                UnitPrice = firstItem?.item_price ?? 0
            };

            return View("Confirmation", vm);
        }
    }
}