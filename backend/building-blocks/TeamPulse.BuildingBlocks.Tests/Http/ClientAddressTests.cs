using TeamPulse.BuildingBlocks.Http;

namespace TeamPulse.BuildingBlocks.Tests.Http;

/// <summary>The client address as seen at the public entry point (research R7).</summary>
public sealed class ClientAddressTests
{
    #region Tests

    /// <summary>With no usable <c>X-Forwarded-For</c> value, the connection's remote address is the client address, whatever the hop count.</summary>
    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("   ", 2)]
    public void Without_a_forwarded_header_the_connection_address_is_used(string? header, int hops)
    {
        Assert.Equal("10.0.0.5", ClientAddress.Resolve("10.0.0.5", header, hops));
    }

    /// <summary>With neither a forwarded header nor a connection address, the fixed <see cref="ClientAddress.Unknown"/> value is used instead of <c>null</c>.</summary>
    [Fact]
    public void Without_a_header_or_a_connection_address_a_constant_is_used()
    {
        Assert.Equal(ClientAddress.Unknown, ClientAddress.Resolve(null, null, 1));
    }

    /// <summary>Behind one trusted proxy, the rightmost forwarded entry, which that proxy appended, is the client (R7).</summary>
    [Fact]
    public void One_hop_takes_the_entry_the_proxy_appended()
    {
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("172.18.0.9", "203.0.113.7", 1));
    }

    /// <summary>Behind two trusted proxies (CloudFront then the ALB), the second entry from the right is the client (R7).</summary>
    [Fact]
    public void Two_hops_take_the_second_entry_from_the_right()
    {
        // CloudFront appends the viewer, then the ALB appends the CloudFront edge.
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("10.0.1.4", "203.0.113.7, 198.51.100.20", 2));
    }

    /// <summary>When the header has fewer entries than the configured hop count, the leftmost entry is used.</summary>
    [Fact]
    public void With_fewer_entries_than_hops_the_leftmost_entry_is_used()
    {
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("10.0.1.4", "203.0.113.7", 3));
    }

    /// <summary>Whitespace around entries and empty entries are skipped when counting hops.</summary>
    [Fact]
    public void Spaces_and_empty_entries_are_ignored()
    {
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("10.0.1.4", "  203.0.113.7 ,, 198.51.100.20  ", 2));
    }

    /// <summary>IPv6 entries are returned verbatim, their colons not mistaken for separators.</summary>
    [Fact]
    public void Ipv6_entries_are_kept_as_they_are()
    {
        Assert.Equal("2001:db8::17", ClientAddress.Resolve("10.0.1.4", "2001:db8::17, 2001:db8::1", 2));
        Assert.Equal("2001:db8::1", ClientAddress.Resolve("10.0.1.4", "2001:db8::17, 2001:db8::1", 1));
    }

    /// <summary>An address the caller forged at the left of the header is ignored in favour of the one the proxy appended (R7).</summary>
    [Fact]
    public void A_forged_leftmost_entry_is_ignored()
    {
        // The caller sent "X-Forwarded-For: 1.2.3.4"; nginx appended the real address.
        Assert.Equal("203.0.113.7", ClientAddress.Resolve("172.18.0.9", "1.2.3.4, 203.0.113.7", 1));
    }

    #endregion
}
