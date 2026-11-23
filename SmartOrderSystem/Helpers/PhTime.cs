namespace SmartOrderSystem.Helpers
{
    public static class PhTime
    {
        private static readonly TimeZoneInfo Tz = Resolve();

        private static TimeZoneInfo Resolve()
        {
            foreach (var id in new[] { "Singapore Standard Time", "Asia/Manila" })
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
            }
            return TimeZoneInfo.CreateCustomTimeZone("PH", TimeSpan.FromHours(8), "PH", "PH");
        }

        public static DateTime Now => TimeZoneInfo.ConvertTime(DateTime.UtcNow, Tz);
    }
}
