namespace SmartOrderSystem.Helpers
{
    public record ShippingDestination(string? Province, string? City, string? Barangay);

    public static class ShippingHelper
    {
        public const string ServiceProvince = "Misamis Oriental";
        private const string FreeBarangay = "bugo";

        // Cagayan de Oro: malapit sa Bugo
        private static readonly HashSet<string> CdoNearBarangays = new(StringComparer.OrdinalIgnoreCase)
        {
            "puerto", "agusan", "gusa", "camaman-an", "carmen",
            "kauswagan", "macasandig", "nazareth", "lapasan", "balulang"
        };

        private const decimal CdoNearFee = 80m;   // CDO, malapit sa Bugo
        private const decimal CdoFarFee = 100m;   // CDO, ibang barangay

        private static readonly Dictionary<string, decimal> MunicipalityFees = new(StringComparer.OrdinalIgnoreCase)
        {
            // 15-25 km
            ["tagoloan"] = 150m,
            ["opol"] = 150m,
            ["villanueva"] = 150m,

            // 25-45 km
            ["jasaan"] = 200m,
            ["claveria"] = 200m,
            ["balingasag"] = 200m,
            ["el salvador"] = 200m,
            ["laguindingan"] = 200m,
            ["alubijid"] = 200m,
            ["gitagum"] = 200m,
            ["initao"] = 200m,
            ["libertad"] = 200m,
            ["lugait"] = 200m,
            ["manticao"] = 200m,
            ["naawan"] = 200m,

            // malalayo
            ["gingoog"] = 250m,
            ["medina"] = 250m,
            ["talisayan"] = 250m,
            ["magsaysay"] = 250m,
            ["balingoan"] = 250m,
            ["binuangan"] = 250m,
            ["kinoguitan"] = 250m,
            ["sugbongcogon"] = 250m,
            ["salay"] = 250m,
            ["lagonglong"] = 250m
        };

        private const decimal DefaultMisOrFee = 250m; // ibang lugar sa Misamis Oriental

        private static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;

            var s = value.Trim().ToLowerInvariant()
                .Replace("ñ", "n").Replace(".", " ").Replace(",", " ");

            foreach (var junk in new[] { "city of ", " city", "municipality of ", " municipality", "barangay ", "brgy " })
                s = s.Replace(junk, " ");

            return string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        private static bool IsCagayanDeOro(string normalizedCity) =>
            normalizedCity is "cagayan de oro" or "cdo";

        public static bool IsServiceable(string? province, string? city)
        {
            var p = Normalize(province);
            if (p == "misamis oriental") return true;
            if (string.IsNullOrEmpty(p)) return IsCagayanDeOro(Normalize(city));
            return p == "cagayan de oro" && IsCagayanDeOro(Normalize(city));
        }

        public static decimal CalculateShipping(ShippingDestination? destination)
        {
            if (destination == null || !IsServiceable(destination.Province, destination.City))
                throw new InvalidOperationException("Shipping cannot be calculated for an unserviceable destination.");

            var city = Normalize(destination.City);
            var barangay = Normalize(destination.Barangay);

            if (IsCagayanDeOro(city) || IsCagayanDeOro(Normalize(destination.Province)))
            {
                if (barangay == FreeBarangay) return 0m;
                return CdoNearBarangays.Contains(barangay) ? CdoNearFee : CdoFarFee;
            }

            return MunicipalityFees.TryGetValue(city, out var fee) ? fee : DefaultMisOrFee;
        }

        public static (decimal Subtotal, decimal Shipping, decimal Total) CalculateTotals(
            decimal subtotal,
            ShippingDestination? destination)
        {
            var shipping = CalculateShipping(destination);
            return (subtotal, shipping, subtotal + shipping);
        }
    }
}