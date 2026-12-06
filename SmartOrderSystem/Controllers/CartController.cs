using SmartOrderSystem.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartOrderSystem.Data;
using SmartOrderSystem.Models;
using SmartOrderSystem.Models.ViewModels;

namespace SmartOrderSystem.Controllers
{
    public class CartController : Controller
    {
        private readonly ApplicationDbContext _context;

        public CartController(ApplicationDbContext context)
        {
            _context = context;
        }

        private int? GetCurrentCustomerId()
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email)) return null;

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            return customer?.customer_id;
        }

        public async Task<IActionResult> Index()
        {
            var customerId = GetCurrentCustomerId();
            if (customerId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var corruptItems = _context.CartItems.Where(c => c.CustomerId == customerId && c.Quantity <= 0);
            if (await corruptItems.AnyAsync())
            {
                _context.CartItems.RemoveRange(corruptItems);
                await _context.SaveChangesAsync();
            }

            var cartItems = await _context.CartItems
                .Include(c => c.Shoe)
                    .ThenInclude(s => s.Promotions)
                .Where(c => c.CustomerId == customerId)
                .ToListAsync();

            var vm = new CartViewModel();

            foreach (var item in cartItems)
            {
                vm.Items.Add(new CartItemDisplay
                {
                    CartItemId = item.CartItemId,
                    ShoeId = item.ShoeId,
                    Name = item.Shoe.model_name,
                    Variant = item.Shoe.brand,
                    Size = item.Size,
                    Color = item.Color,
                    ImageUrl = item.Shoe.image_path,
                    Quantity = item.Quantity,
                    Price = PromotionHelper.GetEffectivePrice(item.Shoe)
                });
            }

            vm.Subtotal = vm.Items.Sum(i => i.LineTotal);

            var defaultAddress = await _context.CustomerAddresses
                .Where(a => a.customer_id == customerId.Value)
                .OrderByDescending(a => a.is_default)
                .ThenByDescending(a => a.updated_at)
                .FirstOrDefaultAsync();

            if (defaultAddress != null)
            {
                vm.HasDeliveryAddress = true;
                vm.DefaultAddressServiceable = ShippingHelper.IsServiceable(defaultAddress.province, defaultAddress.city);
                if (vm.DefaultAddressServiceable)
                {
                    vm.DefaultShippingFee = ShippingHelper.CalculateShipping(
                        new ShippingDestination(defaultAddress.province, defaultAddress.city, defaultAddress.barangay));
                }
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddToCart(int inventoryId, int quantity = 1)
        {
            if (quantity <= 0)
            {
                return Json(new { success = false, message = "Quantity must be at least 1." });
            }

            var customerId = GetCurrentCustomerId();
            if (customerId == null)
            {
                return Json(new { success = false, redirectToLogin = true });
            }

            var inventory = await _context.ShoeInventories
                .Include(i => i.ShoeCatalog)
                .FirstOrDefaultAsync(i => i.inventory_id == inventoryId);

            if (inventory == null || inventory.ShoeCatalog == null)
                return Json(new { success = false, message = "Item not found." });

            if (inventory.quantity_in_stock < quantity)
                return Json(new { success = false, message = "Not enough stock available." });

            var shoe = inventory.ShoeCatalog;
            var sizeLabel = inventory.size.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            var color = shoe.color ?? "";

            var existing = await _context.CartItems.FirstOrDefaultAsync(c =>
                c.CustomerId == customerId && c.ShoeId == shoe.shoe_id && c.Size == sizeLabel && c.Color == color);

            var requestedTotal = (existing?.Quantity ?? 0) + quantity;
            if (requestedTotal > inventory.quantity_in_stock)
                return Json(new { success = false, message = $"Only {inventory.quantity_in_stock} item(s) are available for this size." });

            if (existing != null)
            {
                existing.Quantity = requestedTotal;
            }
            else
            {
                _context.CartItems.Add(new CartItem
                {
                    CustomerId = customerId.Value,
                    ShoeId = shoe.shoe_id,
                    Size = sizeLabel,
                    Color = color,
                    Quantity = quantity,
                    PriceAtAddTime = PromotionHelper.GetEffectivePrice(shoe),
                    CreatedAt = PhTime.Now
                });
            }

            await _context.SaveChangesAsync();

            var cartCount = await _context.CartItems
                .Where(c => c.CustomerId == customerId)
                .SumAsync(c => c.Quantity);

            return Json(new { success = true, cartCount });
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateQuantity(int cartItemId, int quantity)
        {
            var customerId = GetCurrentCustomerId();
            if (customerId == null) return RedirectToAction("Login", "Account");

            var item = await _context.CartItems
                .Include(c => c.Shoe)
                    .ThenInclude(s => s.Promotions)
                .FirstOrDefaultAsync(c => c.CartItemId == cartItemId && c.CustomerId == customerId);
            if (item == null) return NotFound();

            if (quantity <= 0)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return Json(new { success = false, message = "Quantity must be at least 1." });
                TempData["Error"] = "Quantity must be at least 1.";
                return RedirectToAction("Index");
            }

            var requestedQuantity = quantity;
            if (!decimal.TryParse(item.Size, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var size))
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return Json(new { success = false, message = "The selected cart item has an invalid size." });
                return RedirectToAction("Index");
            }

            var available = await _context.ShoeInventories
                .Where(i => i.shoe_id == item.ShoeId && i.size == size)
                .Select(i => (int?)i.quantity_in_stock)
                .FirstOrDefaultAsync() ?? 0;
            if (requestedQuantity > available)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return Json(new { success = false, message = $"Only {available} item(s) are available for this size.", availableStock = available });
                TempData["Error"] = $"Only {available} item(s) are available for this size.";
                return RedirectToAction("Index");
            }

            item.Quantity = requestedQuantity;
            await _context.SaveChangesAsync();
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return await CartUpdateResultAsync(
                    customerId.Value,
                    item.Quantity,
                    available,
                    PromotionHelper.GetEffectivePrice(item.Shoe) * item.Quantity);
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveItem(int cartItemId)
        {
            var customerId = GetCurrentCustomerId();
            if (customerId == null) return RedirectToAction("Login", "Account");

            var item = await _context.CartItems.FirstOrDefaultAsync(c => c.CartItemId == cartItemId && c.CustomerId == customerId);
            if (item != null)
            {
                _context.CartItems.Remove(item);
                await _context.SaveChangesAsync();
            }
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                return await CartUpdateResultAsync(customerId.Value);
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ClearCart()
        {
            var customerId = GetCurrentCustomerId();
            if (customerId == null) return RedirectToAction("Login", "Account");

            var items = _context.CartItems.Where(c => c.CustomerId == customerId);
            _context.CartItems.RemoveRange(items);
            await _context.SaveChangesAsync();
            return RedirectToAction("Index");
        }

        private async Task<IActionResult> CartUpdateResultAsync(
            int customerId,
            int quantity = 0,
            int availableStock = 0,
            decimal lineTotal = 0)
        {
            var items = await _context.CartItems
                .Include(c => c.Shoe)
                    .ThenInclude(s => s.Promotions)
                .Where(c => c.CustomerId == customerId)
                .ToListAsync();
            var subtotal = items.Sum(c => PromotionHelper.GetEffectivePrice(c.Shoe) * c.Quantity);
            var itemCount = items.Sum(c => c.Quantity);
            var address = await _context.CustomerAddresses
                .Where(a => a.customer_id == customerId)
                .OrderByDescending(a => a.is_default)
                .ThenByDescending(a => a.updated_at)
                .FirstOrDefaultAsync();
            var hasAddress = address != null;
            var serviceable = address != null && ShippingHelper.IsServiceable(address.province, address.city);
            decimal? shippingFee = serviceable
                ? ShippingHelper.CalculateShipping(new ShippingDestination(address!.province, address.city, address.barangay))
                : null;

            return Json(new
            {
                success = true,
                quantity,
                availableStock,
                lineTotal,
                subtotal,
                itemCount,
                cartCount = itemCount,
                hasAddress,
                serviceable,
                shippingFee,
                total = serviceable ? subtotal + shippingFee : (decimal?)null
            });
        }
    }
}
