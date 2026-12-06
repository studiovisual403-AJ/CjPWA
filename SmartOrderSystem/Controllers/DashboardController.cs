using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SmartOrderSystem.Data;
using SmartOrderSystem.Helpers;

namespace SmartOrderSystem.Controllers
{
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true, Duration = 0)]
    public class DashboardController : AdminBaseController
    {
        private readonly ApplicationDbContext _context;

        public DashboardController(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            // --- RECENT ORDERS ---
            ViewBag.RecentOrders = await _context.Orders
                .Include(o => o.Customer)
                .OrderByDescending(o => o.order_id)
                .Take(3)
                .Select(o => new
                {
                    OrderId = "#ORD-" + o.order_id.ToString("D4"),
                    CustomerName = o.Customer != null ? o.Customer.full_name : "Walk-in Customer",
                    Amount = o.total_amount,
                    Status = o.status
                })
                .ToListAsync();

            var rawCriticalStocks = await _context.ShoeInventories
            .Include(s => s.ShoeCatalog)
            .Where(s => s.quantity_in_stock <= 4)
            .ToListAsync();

            ViewBag.CriticalStock = rawCriticalStocks
                .GroupBy(s => s.shoe_id)
                .Select(g =>
                {
                    var firstItem = g.First();
                    var lowest = g.OrderBy(x => x.quantity_in_stock).FirstOrDefault();

                    return new
                    {
                        ProductId = firstItem.shoe_id,
                        ProductName = firstItem.ShoeCatalog?.model_name ?? "Unknown Shoe",
                        Brand = firstItem.ShoeCatalog?.brand ?? "Unknown Brand",
                        Color = firstItem.ShoeCatalog?.color ?? "Standard",

                        ImageUrl = firstItem.ShoeCatalog?.image_path ?? "/images/default-shoe.png",

                        CriticalCount = g.Count(),
                        LowestSize = lowest?.size,
                        LowestQuantity = lowest?.quantity_in_stock ?? 0,
                        BadSizes = g.Select(z => new { Size = z.size, Quantity = z.quantity_in_stock }).ToList()
                    };
                })
                .Take(5)
                .ToList();

            // --- METRICS ---
            ViewBag.OutOfStockCount = await _context.ShoeInventories.CountAsync(s => s.quantity_in_stock == 0);
            ViewBag.ActiveReservations = await _context.Reservations
                .CountAsync(r => (r.status == "Pending" || r.status == "Approved")
                                 && (!r.expires_at.HasValue || r.expires_at > PhTime.Now));
            ViewBag.TotalProducts = await _context.ShoeCatalogs.CountAsync();
            ViewBag.UrgentAlerts = ViewBag.OutOfStockCount;
            var monthStart = new DateTime(PhTime.Now.Year, PhTime.Now.Month, 1);
            var nextMonthStart = monthStart.AddMonths(1);
            ViewBag.TotalMonthlySales = await _context.OrderItems
                .Where(i => i.Order!.status == "Completed" &&
                            i.Order.order_date >= monthStart &&
                            i.Order.order_date < nextMonthStart)
                .SumAsync(i => (decimal?)(i.quantity * i.item_price)) ?? 0;

            ViewBag.SalesMonth = PhTime.Now.ToString("MMMM yyyy");

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Summary()
        {
            var now = PhTime.Now;
            var monthStart = new DateTime(now.Year, now.Month, 1);
            var nextMonthStart = monthStart.AddMonths(1);
            var totalMonthlySales = await _context.OrderItems
                .Where(item => item.Order!.status == "Completed" &&
                               item.Order.order_date >= monthStart &&
                               item.Order.order_date < nextMonthStart)
                .SumAsync(item => (decimal?)(item.quantity * item.item_price)) ?? 0;

            return Json(new
            {
                activeReservations = await _context.Reservations.CountAsync(reservation =>
                    (reservation.status == "Pending" || reservation.status == "Approved") &&
                    (!reservation.expires_at.HasValue || reservation.expires_at > now)),
                outOfStockCount = await _context.ShoeInventories.CountAsync(inventory => inventory.quantity_in_stock == 0),
                totalMonthlySales,
                totalProducts = await _context.ShoeCatalogs.CountAsync(),
                salesMonth = now.ToString("MMMM yyyy")
            });
        }
    }
}
