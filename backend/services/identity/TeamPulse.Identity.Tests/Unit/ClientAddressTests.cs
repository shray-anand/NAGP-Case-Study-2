using TeamPulse.Identity.Security;

namespace TeamPulse.Identity.Tests.Unit;

/// <summary>The client address as seen at the public entry point (research R7).</summary>
public sealed class ClientAddressTests
{
    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("   ", 2)]
    public void Without_a_forwarded_header_the_connection_address_is_used(string? header, int hops)
    {
        Assert.Equal("10.0.0.5", ClientAddress.Resolve("10.0.0.5", header, hops));
    }

    [Fact]
    public void Without_a_header_or_a_connection_address_a_constant_is_used()
    {
        Assert.Equal(ClientAddress.Unknown, ClientAddress.Resolve(null, null, 1));
    }

    [Fact]
    public void One_hop_takes_the_entry_the_proxy_appended()
    {
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("172.18.0.9", "203.0.113.7", 1));
    }

    [Fact]
    public void Two_hops_take_the_second_entry_from_the_right()
    {
        // CloudFront appends the viewer, then the ALB appends the CloudFront edge.
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("10.0.1.4", "203.0.113.7, 198.51.100.20", 2));
    }

    [Fact]
    public void With_fewer_entries_than_hops_the_leftmost_entry_is_used()
    {
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("10.0.1.4", "203.0.113.7", 3));
    }

    [Fact]
    public void Spaces_and_empty_entries_are_ignored()
    {
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("10.0.1.4", "  203.0.113.7 ,, 198.51.100.20  ", 2));
    }

    [Fact]
    public void Ipv6_entries_are_kept_as_they_are()
    {
        Assert.Equal("2001:db8::17", ClientAddress.Resolve("10.0.1.4", "2001:db8::17, 2001:db8::1", 2));
        Assert.Equal("2001:db8::1", ClientAddress.Resolve("10.0.1.4", "2001:db8::17, 2001:db8::1", 1));
    }

    [Fact]
    public void A_forged_leftmost_entry_is_ignored()
    {
        // The caller sent "X-Forwarded-For: 1.2.3.4"; nginx appended the real address.
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("172.18.0.9", "1.2.3.4, 203.0.113.7", 1));
    }
}
