using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.IntegrationTests.Support;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Domain;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class UserSupportReviewVariantTests
{
    private readonly HttpClient _client;

    public UserSupportReviewVariantTests(IntegrationTestFixture fixture)
    {
        _client = fixture.Factory.CreateClient();
    }

    [Fact]
    public async Task User_profile_and_admin_management_enforce_immediate_ban_and_role_sync()
    {
        var admin = await LoginAsync("admin@example.com", "admin123");
        var user = await RegisterAsync($"profile-{Guid.NewGuid():N}@example.com", "Profile123!");

        // Profil güncelleme
        var updateRes = await SendJsonAsync(HttpMethod.Put, "/api/user/me", user.Token, new UpdateUserDto
        {
            FirstName = "GüncelAd",
            City = "İzmir"
        });
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        var updated = (await updateRes.Content.ReadFromJsonAsync<BaseResponseDto<UserDto>>(TestJson.Options))!.Data!;
        Assert.Equal("GüncelAd", updated.FirstName);
        Assert.Equal("İzmir", updated.City);

        // Normal kullanıcı admin listesine erişememeli
        var forbidden = await SendJsonAsync(HttpMethod.Get, "/api/user/admin", user.Token);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // Admin kullanıcıyı Admin rolüne yükseltir → eski User token artık rol uyuşmazlığından 401 döner
        var promoteRes = await SendJsonAsync(HttpMethod.Put, $"/api/user/admin/{user.UserId}/role", admin.Token, new AdminUpdateUserRoleDto
        {
            Role = "Admin"
        });
        Assert.Equal(HttpStatusCode.OK, promoteRes.StatusCode);
        var staleTokenRes = await SendJsonAsync(HttpMethod.Get, "/api/user/me", user.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, staleTokenRes.StatusCode);

        // Yeni giriş Admin rolüyle gelmeli
        var promotedLogin = await LoginAsync(user.Email, "Profile123!");
        Assert.Equal("Admin", promotedLogin.Role);

        // Admin kullanıcıyı pasife alır → yeni token hemen 401 dönmeli
        var banRes = await SendJsonAsync(HttpMethod.Put, $"/api/user/admin/{user.UserId}/status", admin.Token, new AdminUpdateUserStatusDto
        {
            IsActive = false
        });
        Assert.Equal(HttpStatusCode.OK, banRes.StatusCode);
        var bannedCheck = await SendJsonAsync(HttpMethod.Get, "/api/user/me", promotedLogin.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, bannedCheck.StatusCode);
    }

    [Fact]
    public async Task Support_tickets_contact_messages_and_faq_crud_work_end_to_end()
    {
        var admin = await LoginAsync("admin@example.com", "admin123");
        var user = await RegisterAsync($"support-{Guid.NewGuid():N}@example.com", "Support123!");

        // İletişim formu kalıcı kaydedilmeli ve admin listede görünmeli
        var uniqueSubject = $"İletişim Konusu {Guid.NewGuid():N}";
        var contactRes = await _client.PostAsJsonAsync("/api/helpsupport/contact", new ContactFormDto
        {
            Name = "Müşteri",
            Email = user.Email,
            Subject = uniqueSubject,
            Message = "Siparişim hakkında sorum var.",
            Category = "Order"
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, contactRes.StatusCode);

        var contactList = (await (await SendJsonAsync(HttpMethod.Get, "/api/helpsupport/contact/admin?pageSize=50", admin.Token))
            .Content.ReadFromJsonAsync<BaseResponseDto<List<ContactMessageDto>>>(TestJson.Options))!.Data!;
        Assert.Contains(contactList, m => m.Subject == uniqueSubject);

        // Destek talebi aç + kullanıcı ve admin yanıt eklesin + durum güncellensin
        var ticketRes = await SendJsonAsync(HttpMethod.Post, "/api/helpsupport/tickets", user.Token, new CreateSupportTicketDto
        {
            Subject = "Kargo gecikti",
            Description = "3 gündür kargo hareketi yok.",
            Category = "Shipping",
            Priority = "High"
        });
        Assert.Equal(HttpStatusCode.Created, ticketRes.StatusCode);
        var ticket = (await ticketRes.Content.ReadFromJsonAsync<BaseResponseDto<SupportTicketDto>>(TestJson.Options))!.Data!;

        var adminReplyRes = await SendJsonAsync(HttpMethod.Post, $"/api/helpsupport/tickets/{ticket.Id}/messages", admin.Token, new AddSupportMessageDto
        {
            Message = "Kargo firmasıyla görüştük, yarın teslim edilecek."
        });
        Assert.Equal(HttpStatusCode.Created, adminReplyRes.StatusCode);
        var adminReply = (await adminReplyRes.Content.ReadFromJsonAsync<BaseResponseDto<SupportMessageDto>>(TestJson.Options))!.Data!;
        Assert.True(adminReply.IsFromSupport);

        var resolveRes = await SendJsonAsync(HttpMethod.Put, $"/api/helpsupport/tickets/{ticket.Id}/status", admin.Token, new UpdateSupportTicketDto
        {
            Status = "Resolved",
            AssignedTo = "destek-1"
        });
        Assert.Equal(HttpStatusCode.OK, resolveRes.StatusCode);
        var resolved = (await resolveRes.Content.ReadFromJsonAsync<BaseResponseDto<SupportTicketDto>>(TestJson.Options))!.Data!;
        Assert.Equal("Resolved", resolved.Status);
        Assert.Equal("destek-1", resolved.AssignedTo);
        Assert.Single(resolved.Messages);

        // FAQ CRUD + ViewCount artışı
        var faqRes = await SendJsonAsync(HttpMethod.Post, "/api/helpsupport/faqs", admin.Token, new CreateFaqDto
        {
            Question = "İade süresi kaç gün?",
            Answer = "14 gün içinde ücretsiz iade edebilirsiniz.",
            Category = "Returns",
            IsPublished = true
        });
        Assert.Equal(HttpStatusCode.Created, faqRes.StatusCode);
        var faq = (await faqRes.Content.ReadFromJsonAsync<BaseResponseDto<FaqDto>>(TestJson.Options))!.Data!;

        var faqRead = (await _client.GetFromJsonAsync<BaseResponseDto<FaqDto>>($"/api/helpsupport/faqs/{faq.Id}", TestJson.Options))!.Data!;
        Assert.Equal(1, faqRead.ViewCount);

        var faqDel = await SendJsonAsync(HttpMethod.Delete, $"/api/helpsupport/faqs/{faq.Id}", admin.Token);
        Assert.Equal(HttpStatusCode.OK, faqDel.StatusCode);
    }

    [Fact]
    public async Task Product_variants_images_favorite_price_alert_and_review_helpful_toggle_work()
    {
        var admin = await LoginAsync("admin@example.com", "admin123");
        var user = await RegisterAsync($"catalog-adv-{Guid.NewGuid():N}@example.com", "Catalog123!");

        var categories = (await _client.GetFromJsonAsync<BaseResponseDto<List<CategoryDto>>>("/api/category", TestJson.Options))!.Data!;
        var prodRes = await SendJsonAsync(HttpMethod.Post, "/api/product", admin.Token, new ProductDto
        {
            ProductName = $"Varyantlı Ürün {Guid.NewGuid():N}",
            UnitPrice = 500m,
            UnitInStock = 10,
            QuantityPerUnit = "1 adet",
            CategoryId = categories[0].Id,
            IsActive = true
        });
        Assert.Equal(HttpStatusCode.Created, prodRes.StatusCode);
        var product = (await prodRes.Content.ReadFromJsonAsync<BaseResponseDto<ProductDto>>(TestJson.Options))!.Data!;

        // Varyant & görsel ekleme
        var sku = $"SKU-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var variantRes = await SendJsonAsync(HttpMethod.Post, $"/api/product/{product.Id}/variants", admin.Token, new CreateProductVariantDto
        {
            Sku = sku,
            VariantName = "Siyah / L",
            Color = "Siyah",
            Size = "L",
            PriceOverride = 520m,
            StockQuantity = 7
        });
        Assert.Equal(HttpStatusCode.Created, variantRes.StatusCode);

        var imgRes = await SendJsonAsync(HttpMethod.Post, $"/api/product/{product.Id}/images", admin.Token, new CreateProductImageDto
        {
            Url = "https://cdn.example.com/product-primary.jpg",
            AltText = "Ana görsel",
            SortOrder = 1,
            IsPrimary = true
        });
        Assert.Equal(HttpStatusCode.Created, imgRes.StatusCode);

        var variants = (await _client.GetFromJsonAsync<BaseResponseDto<List<ProductVariantDto>>>(
            $"/api/product/{product.Id}/variants", TestJson.Options))!.Data!;
        Assert.Single(variants);
        Assert.Equal(sku, variants[0].Sku);

        var images = (await _client.GetFromJsonAsync<BaseResponseDto<List<ProductImageDto>>>(
            $"/api/product/{product.Id}/images", TestJson.Options))!.Data!;
        Assert.Single(images);
        Assert.True(images[0].IsPrimary);

        // Kullanıcı ürünü favoriye ekler → admin fiyatı düşürür → kullanıcıya fiyat düşüş bildirimi düşer
        var favRes = await SendJsonAsync(HttpMethod.Post, "/api/favorite/add", user.Token, new AddToFavoritesDto { ProductId = product.Id });
        Assert.Equal(HttpStatusCode.OK, favRes.StatusCode);

        product.UnitPrice = 400m;
        var priceDropRes = await SendJsonAsync(HttpMethod.Put, $"/api/product/{product.Id}", admin.Token, product);
        Assert.Equal(HttpStatusCode.OK, priceDropRes.StatusCode);

        var notifSummary = (await (await SendJsonAsync(HttpMethod.Get, "/api/notification/summary", user.Token))
            .Content.ReadFromJsonAsync<BaseResponseDto<NotificationSummaryDto>>(TestJson.Options))!.Data!;
        Assert.Contains(notifSummary.RecentNotifications, n => n.Type == "PriceAlert");

        // Yorum ekle ve faydalı oyunu aç/kapat
        var revRes = await SendJsonAsync(HttpMethod.Post, "/api/review", user.Token, new CreateReviewDto
        {
            ProductId = product.Id,
            Rating = 5,
            Title = "Çok iyi",
            Comment = "Tavsiye ederim"
        });
        Assert.Equal(HttpStatusCode.Created, revRes.StatusCode);
        var review = (await revRes.Content.ReadFromJsonAsync<BaseResponseDto<ReviewDto>>(TestJson.Options))!.Data!;
        Assert.Equal(0, review.HelpfulCount);

        var voteOn = (await (await SendJsonAsync(HttpMethod.Post, $"/api/review/{review.Id}/helpful", admin.Token))
            .Content.ReadFromJsonAsync<BaseResponseDto<ReviewDto>>(TestJson.Options))!.Data!;
        Assert.True(voteOn.IsHelpful);
        Assert.Equal(1, voteOn.HelpfulCount);

        var voteOff = (await (await SendJsonAsync(HttpMethod.Post, $"/api/review/{review.Id}/helpful", admin.Token))
            .Content.ReadFromJsonAsync<BaseResponseDto<ReviewDto>>(TestJson.Options))!.Data!;
        Assert.False(voteOff.IsHelpful);
        Assert.Equal(0, voteOff.HelpfulCount);
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string path,
        string token,
        object? body = null)
    {
        using var req = new HttpRequestMessage(method, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null)
            req.Content = JsonContent.Create(body, options: TestJson.Options);
        return await _client.SendAsync(req);
    }

    private async Task<AuthResponseDto> LoginAsync(string email, string password)
    {
        var res = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = password }, TestJson.Options);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<BaseResponseDto<AuthResponseDto>>(TestJson.Options))!.Data!;
    }

    private async Task<AuthResponseDto> RegisterAsync(string email, string password)
    {
        var res = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequestDto
        {
            Email = email,
            Password = password,
            FirstName = "Domain",
            LastName = "Tester"
        }, TestJson.Options);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<BaseResponseDto<AuthResponseDto>>(TestJson.Options))!.Data!;
    }
}
