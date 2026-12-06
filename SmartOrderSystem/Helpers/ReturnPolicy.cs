namespace SmartOrderSystem.Helpers
{
    public sealed record ReturnReason(string Name, int? WindowDays);

    public static class ReturnPolicy
    {
        // The owner may set a number later for reasons with no automatic cutoff.
        public static readonly ReturnReason[] Reasons =
        {
            new("Wrong shoe size", 3),
            new("Wrong item delivered", 3),
            new("Defective or damaged shoes", null),
            new("Change of mind", null)
        };

        public static readonly string[] Resolutions = { "Replacement", "Exchange", "Refund" };

        public static readonly string[] RejectReasons =
        {
            "Return window has passed",
            "Shoes show signs of use or wear",
            "Original box, tags, or packaging is missing",
            "Damage caused by customer misuse",
            "Proof of purchase could not be verified",
            "Does not meet store policy"
        };

        public static bool IsWithinWindow(string reason, DateTime deliveredAt, DateTime now)
        {
            var returnReason = Reasons.FirstOrDefault(r =>
                string.Equals(r.Name, reason, StringComparison.Ordinal));

            return returnReason != null &&
                   (!returnReason.WindowDays.HasValue ||
                    (now - deliveredAt).TotalDays <= returnReason.WindowDays.Value);
        }
    }
}
