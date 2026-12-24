using System.Net;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Infrastructure.Data;
using EcommerceBackend.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Auth;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class AccountDeletionTests(IntegrationTestFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Deleting_the_account_erases_personal_data_but_keeps_the_invoice_and_frees_the_email()
    {
        var admin = await ApiSession.LoginAsAdminAsync(_client);
        var product = await admin.CreateProductAsync();
        var user = await ApiSession.RegisterAsync(_client, "forget-me");
        var address = await user.CreateAddressAsync();
        var card = await user.CreateCardAsync();
        var order = await user.ExpectAsync<OrderDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/order", new CreateOrderDto
        {
            ShippingAddressId = address.Id,
            PaymentMethodId = card.Id,
            Items = [new CreateOrderItemDto { ProductId = product.Id, Quantity = 1 }],
        });
        var userId = (int)user.Auth.UserId;

        // Snapshot kolonlarından önce verilmiş sipariş gibi davran: alıcı ve adres yalnızca silinecek kayıtlarda.
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Orders
                .Where(o => o.Id == order.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.BuyerNameSnapshot, (string?)null)
                    .SetProperty(o => o.BuyerEmailSnapshot, (string?)null)
                    .SetProperty(o => o.ShippingAddressSnapshotJson, (string?)null)
                    .SetProperty(o => o.BillingAddressSnapshotJson, (string?)null));
        }

        await user.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Delete, "/api/user/me", new DeleteAccountDto { Password = "Passw0rd!" });

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
            Assert.False(row.IsActive);
            Assert.DoesNotContain("forget-me", row.Email);
            Assert.DoesNotContain("Ayşe", row.FirstName + row.LastName);
            Assert.All(await db.Addresses.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(), a =>
            {
                Assert.Equal("-", a.FullAddress);
                Assert.Null(a.PhoneNumber);
            });
            Assert.All(await db.PaymentMethods.AsNoTracking().Where(p => p.UserId == userId).ToListAsync(), p =>
            {
                Assert.Equal("-", p.CardNumber);
                Assert.Equal("-", p.CardHolderName);
            });
            Assert.False(await db.LoginHistories.AnyAsync(x => x.UserId == userId));
            Assert.False(await db.Notifications.AnyAsync(x => x.UserId == userId));
            Assert.False(await db.RefreshTokens.AnyAsync(x => x.UserId == userId));
            Assert.False(await db.UserSecurityTokens.AnyAsync(x => x.UserId == userId));
        }

        var invoice = await admin.ExpectAsync<OrderInvoiceDto>(HttpStatusCode.OK, HttpMethod.Get, $"/api/order/{order.Id}/invoice");
        Assert.Equal("Ayşe Yılmaz", invoice.BuyerName);
        Assert.Equal(user.Email, invoice.BuyerEmail);
        Assert.Equal("Gizli Sokak No:7", invoice.BillingAddress?.FullAddress);

        var again = await ApiSession.RegisterAsync(_client, user.Email);
        Assert.NotEqual(user.Auth.UserId, again.Auth.UserId);
    }
}
