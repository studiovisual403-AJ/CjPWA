using SmartOrderSystem.Helpers;

namespace SmartOrderSystem.Tests;

public class ShippingHelperTests
{
    [Fact]
    public void CalculateShipping_IsFreeForBugoInCagayanDeOro()
    {
        Assert.Equal(0m, ShippingHelper.CalculateShipping(
            new ShippingDestination("Misamis Oriental", "Cagayan de Oro", "Bugo")));
    }

    [Fact]
    public void CalculateShipping_ReturnsNearbyBarangayFeeForPuerto()
    {
        Assert.Equal(80m, ShippingHelper.CalculateShipping(
            new ShippingDestination("Misamis Oriental", "Cagayan de Oro", "Puerto")));
    }

    [Fact]
    public void CalculateShipping_ReturnsStandardFeeForOtherCdoBarangays()
    {
        Assert.Equal(100m, ShippingHelper.CalculateShipping(
            new ShippingDestination("Misamis Oriental", "Cagayan de Oro", "Iponan")));
    }

    [Fact]
    public void CalculateShipping_ReturnsTagoloanFee()
    {
        Assert.Equal(150m, ShippingHelper.CalculateShipping(
            new ShippingDestination("Misamis Oriental", "Tagoloan", null)));
    }

    [Fact]
    public void CalculateShipping_ReturnsGingoogFee()
    {
        Assert.Equal(250m, ShippingHelper.CalculateShipping(
            new ShippingDestination("Misamis Oriental", "Gingoog", null)));
    }

    [Fact]
    public void IsServiceable_BlocksDavaoCebuAndOtherProvinces()
    {
        Assert.False(ShippingHelper.IsServiceable("Davao del Sur", "Davao City"));
        Assert.False(ShippingHelper.IsServiceable("Davao City", "Davao City"));
        Assert.False(ShippingHelper.IsServiceable("Cebu", "Cebu City"));
        Assert.False(ShippingHelper.IsServiceable("Davao del Sur", "Cagayan de Oro"));
    }

    [Fact]
    public void CalculateShipping_RejectsUnserviceableDestination()
    {
        Assert.Throws<InvalidOperationException>(() =>
            ShippingHelper.CalculateShipping(new ShippingDestination("Cebu", "Cebu City", "Lahug")));
    }

    [Fact]
    public void CalculateTotals_UsesShippingFeeForSupportedDestination()
    {
        var totals = ShippingHelper.CalculateTotals(
            5000m,
            new ShippingDestination("  misamis oriental  ", "  TAGOLOAN ", null));

        Assert.Equal(5000m, totals.Subtotal);
        Assert.Equal(150m, totals.Shipping);
        Assert.Equal(5150m, totals.Total);
    }
}
