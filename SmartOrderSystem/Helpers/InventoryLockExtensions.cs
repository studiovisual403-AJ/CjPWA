using Microsoft.EntityFrameworkCore;
using SmartOrderSystem.Data;
using SmartOrderSystem.Models;

namespace SmartOrderSystem.Helpers
{
    public static class InventoryLockExtensions
    {

        public static async Task<long> GetPendingReservationQuantityAsync(
            this ApplicationDbContext context, int inventoryId, DateTime now)
        {
            return await context.Reservations
                .Where(r => r.inventory_id == inventoryId && r.status == "Pending" &&
                            r.expires_at.HasValue && r.expires_at > now)
                .SumAsync(r => (long?)r.quantity) ?? 0L;
        }

        public static async Task<Dictionary<int, ShoeInventory>> LockInventoryRowsAsync(
            this ApplicationDbContext context, IEnumerable<int> inventoryIds)
        {
            var locked = new Dictionary<int, ShoeInventory>();

            foreach (var id in inventoryIds.Distinct().OrderBy(x => x))
            {
                var wasTracked = context.ChangeTracker.Entries<ShoeInventory>()
                    .Any(e => e.Entity.inventory_id == id);

                var row = (await context.ShoeInventories
                    .FromSqlInterpolated($"SELECT * FROM shoe_inventory WHERE inventory_id = {id} FOR UPDATE")
                    .ToListAsync()).FirstOrDefault();

                if (row == null) continue;

                if (wasTracked) await context.Entry(row).ReloadAsync();

                locked[id] = row;
            }

            return locked;
        }

        public static async Task<ShoeInventory?> LockInventoryBySizeAsync(
            this ApplicationDbContext context, int shoeId, decimal size)
        {
            var row = (await context.ShoeInventories
                .FromSqlInterpolated($"SELECT * FROM shoe_inventory WHERE shoe_id = {shoeId} AND size = {size} FOR UPDATE")
                .ToListAsync()).FirstOrDefault();

            if (row != null && context.Entry(row).State != EntityState.Added)
                await context.Entry(row).ReloadAsync();

            return row;
        }

        public static async Task<Reservation?> LockReservationAsync(
            this ApplicationDbContext context, int reservationId)
        {
            var wasTracked = context.ChangeTracker.Entries<Reservation>()
                .Any(e => e.Entity.reservation_id == reservationId);

            var row = (await context.Reservations
                .FromSqlInterpolated($"SELECT * FROM reservations WHERE reservation_id = {reservationId} FOR UPDATE")
                .ToListAsync()).FirstOrDefault();

            if (row != null && wasTracked) await context.Entry(row).ReloadAsync();

            return row;
        }
    }
}
