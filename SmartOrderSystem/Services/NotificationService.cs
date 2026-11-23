using Microsoft.EntityFrameworkCore;
using SmartOrderSystem.Data;
using SmartOrderSystem.Helpers;
using SmartOrderSystem.Models;

namespace SmartOrderSystem.Services
{
    public interface INotificationService
    {
        Task NotifyCustomerAsync(
            int? customerId,
            string type,
            string title,
            string message,
            int? orderId = null,
            int? promotionId = null,
            int? shoeId = null);

        Task NotifyAllCustomersAsync(
            string type,
            string title,
            string message,
            int? promotionId = null,
            int? shoeId = null,
            bool onlyPromoOptIn = false);
    }

    public class NotificationService : INotificationService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<NotificationService> _logger;

        public NotificationService(
            ApplicationDbContext context,
            ILogger<NotificationService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task NotifyCustomerAsync(
            int? customerId,
            string type,
            string title,
            string message,
            int? orderId = null,
            int? promotionId = null,
            int? shoeId = null)
        {
            if (customerId == null)
                return;

            try
            {
                if (IsPromotion(type, promotionId) &&
                    !await _context.Customers.AnyAsync(c =>
                        c.customer_id == customerId &&
                        c.receive_promotions))
                {
                    return;
                }

                _context.Notifications.Add(new Notification
                {
                    customer_id = customerId,
                    order_id = orderId,
                    promotion_id = promotionId,
                    shoe_id = shoeId,
                    type = type,
                    title = title,
                    message = message,
                    created_at = PhTime.Now,
                    is_read = false
                });

                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to notify customer {CustomerId}",
                    customerId);
            }
        }

        public async Task NotifyAllCustomersAsync(
            string type,
            string title,
            string message,
            int? promotionId = null,
            int? shoeId = null,
            bool onlyPromoOptIn = false)
        {
            try
            {
                var query = _context.Customers.AsQueryable();

                if (onlyPromoOptIn || IsPromotion(type, promotionId))
                {
                    query = query.Where(c => c.receive_promotions);
                }

                var customerIds = await query
                    .Select(c => c.customer_id)
                    .ToListAsync();

                if (customerIds.Count == 0)
                    return;

                var now = PhTime.Now;

                foreach (var id in customerIds)
                {
                    _context.Notifications.Add(new Notification
                    {
                        customer_id = id,
                        promotion_id = promotionId,
                        shoe_id = shoeId,
                        type = type,
                        title = title,
                        message = message,
                        created_at = now,
                        is_read = false
                    });
                }

                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to broadcast notification (type={Type})",
                    type);
            }
        }

        private static bool IsPromotion(
            string type,
            int? promotionId) =>
            promotionId.HasValue ||
            string.Equals(
                type,
                "Promotion",
                StringComparison.OrdinalIgnoreCase);
    }
}