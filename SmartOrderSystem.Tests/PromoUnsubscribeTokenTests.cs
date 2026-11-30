using SmartOrderSystem.Helpers;

namespace SmartOrderSystem.Tests;

public class PromoUnsubscribeTokenTests
{
    [Fact]
    public void Verify_AcceptsOnlyTheMatchingCustomerToken()
    {
        const string secret = "test signing secret";
        const int customerId = 42;
        var token = PromoUnsubscribeToken.Create(customerId, secret);
        var tamperedToken = (token[0] == 'A' ? "B" : "A") + token[1..];

        Assert.True(PromoUnsubscribeToken.Verify(customerId, token, secret));
        Assert.False(PromoUnsubscribeToken.Verify(customerId, tamperedToken, secret));
        Assert.False(PromoUnsubscribeToken.Verify(customerId + 1, token, secret));
    }
}
