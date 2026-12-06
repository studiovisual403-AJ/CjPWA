namespace SmartOrderSystem.Helpers
{
    public record ShippingDestination(string? Province, string? City, string? Barangay);

    public static class ShippingHelper
    {
        public const string ServiceProvince = "Misamis Oriental";
        private const string FreeBarangay = "bugo";

        private const decimal CourierFlatFee = 180m;

        private static readonly Dictionary<string, decimal> CdoBarangayFees = new(StringComparer.OrdinalIgnoreCase)
        {
            ["bugo"] = 0m,
            ["puerto"] = 45m,
            ["agusan"] = 53m,
            ["tablon"] = 77m,
            ["balubal"] = 85m,
            ["cugman"] = 101m,
            ["f s catanico"] = 109m,
            ["gusa"] = 125m,
            ["lapasan"] = 141m,
            ["camaman-an"] = 149m,
            ["consolacion"] = 157m,
            ["macabalan"] = 157m,
            ["nazareth"] = 157m,
            ["puntod"] = 157m,
            ["carmen"] = 173m,
            ["kauswagan"] = 173m,
            ["macasandig"] = 173m,
            ["bayabas"] = 181m,
            ["bonbon"] = 181m,
            ["patag"] = 189m,
            ["balulang"] = 197m,
            ["indahag"] = 197m,
            ["bulua"] = 205m,
            ["canito-an"] = 205m,
            ["iponan"] = 213m,
            ["pagatpat"] = 221m,
            ["lumbia"] = 237m,
            ["san simon"] = 245m,
            ["baikingon"] = 250m,
            ["bayanga"] = 250m,
            ["besigan"] = 250m,
            ["dansolihon"] = 250m,
            ["mambuaya"] = 250m,
            ["pagalungan"] = 250m,
            ["pigsag-an"] = 250m,
            ["taglimao"] = 250m,
            ["tagpangi"] = 250m,
            ["tignapoloan"] = 250m,
            ["tuburan"] = 250m,
            ["tumpagon"] = 250m
        };

        private const decimal CdoPoblacionDefaultFee = 165m;

        private static readonly Dictionary<string, decimal> MunicipalityFees = new(StringComparer.OrdinalIgnoreCase)
        {
            ["tagoloan"] = 69m,
            ["villanueva"] = 117m,

            ["alubijid"] = CourierFlatFee,
            ["balingasag"] = CourierFlatFee,
            ["balingoan"] = CourierFlatFee,
            ["binuangan"] = CourierFlatFee,
            ["claveria"] = CourierFlatFee,
            ["el salvador"] = CourierFlatFee,
            ["gingoog"] = CourierFlatFee,
            ["gitagum"] = CourierFlatFee,
            ["initao"] = CourierFlatFee,
            ["jasaan"] = CourierFlatFee,
            ["kinoguitan"] = CourierFlatFee,
            ["lagonglong"] = CourierFlatFee,
            ["laguindingan"] = CourierFlatFee,
            ["libertad"] = CourierFlatFee,
            ["lugait"] = CourierFlatFee,
            ["magsaysay"] = CourierFlatFee,
            ["manticao"] = CourierFlatFee,
            ["medina"] = CourierFlatFee,
            ["naawan"] = CourierFlatFee,
            ["opol"] = CourierFlatFee,
            ["salay"] = CourierFlatFee,
            ["sugbongcogon"] = CourierFlatFee,
            ["talisayan"] = CourierFlatFee
        };

        private const decimal DefaultMisOrFee = CourierFlatFee;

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

        public static bool IsServiceable(string? province, string? city) =>
            Normalize(province) == "misamis oriental";

        public static decimal CalculateShipping(ShippingDestination? destination)
        {
            if (destination == null || !IsServiceable(destination.Province, destination.City))
                throw new InvalidOperationException("Shipping cannot be calculated for an unserviceable destination.");

            var city = Normalize(destination.City);
            var barangay = Normalize(destination.Barangay);

            if (IsCagayanDeOro(city))
            {
                if (barangay == FreeBarangay) return 0m;

                var cdoFee = CdoBarangayFees.TryGetValue(barangay, out var f) ? f : CdoPoblacionDefaultFee;
                return Math.Min(cdoFee, CourierFlatFee); // hindi lalampas sa courier rate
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