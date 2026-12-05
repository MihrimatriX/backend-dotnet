using EcommerceBackend.Application.Orders;
using Xunit;

namespace EcommerceBackend.UnitTests.Orders;

public sealed class OrderStatusesTests
{
    [Theory]
    [InlineData(OrderStatuses.Pending, OrderStatuses.Processing, true)]
    [InlineData(OrderStatuses.Pending, OrderStatuses.Cancelled, true)]
    [InlineData(OrderStatuses.Processing, OrderStatuses.Shipped, true)]
    [InlineData(OrderStatuses.Shipped, OrderStatuses.Delivered, true)]
    [InlineData(OrderStatuses.Delivered, OrderStatuses.ReturnRequested, true)]
    [InlineData(OrderStatuses.ReturnRequested, OrderStatuses.Returned, true)]
    [InlineData(OrderStatuses.ReturnRequested, OrderStatuses.Delivered, true)]
    [InlineData(OrderStatuses.Cancelled, OrderStatuses.Pending, false)]
    [InlineData(OrderStatuses.Cancelled, OrderStatuses.Processing, false)]
    [InlineData(OrderStatuses.Returned, OrderStatuses.Delivered, false)]
    [InlineData(OrderStatuses.Returned, OrderStatuses.Pending, false)]
    [InlineData(OrderStatuses.Delivered, OrderStatuses.Cancelled, false)]
    [InlineData(OrderStatuses.Shipped, OrderStatuses.Pending, false)]
    public void CanTransition_enforces_state_machine_and_blocks_terminal_reopening(
        string from,
        string to,
        bool expected)
    {
        Assert.Equal(expected, OrderStatuses.CanTransition(from, to));
    }

    [Fact]
    public void RestoresStock_never_restores_from_cancelled_or_returned()
    {
        Assert.True(OrderStatuses.RestoresStock(OrderStatuses.Pending, OrderStatuses.Cancelled));
        Assert.True(OrderStatuses.RestoresStock(OrderStatuses.Processing, OrderStatuses.Cancelled));
        Assert.True(OrderStatuses.RestoresStock(OrderStatuses.ReturnRequested, OrderStatuses.Returned));
        Assert.False(OrderStatuses.RestoresStock(OrderStatuses.Cancelled, OrderStatuses.Returned));
        Assert.False(OrderStatuses.RestoresStock(OrderStatuses.Returned, OrderStatuses.Returned));
        Assert.False(OrderStatuses.RestoresStock(OrderStatuses.Delivered, OrderStatuses.Cancelled));
    }
}
