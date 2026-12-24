using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EcommerceBackend.Application.DTOs;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Support;

/// <summary>Bir kullanıcının oturumu: kimlikli istekler ve sık kullanılan kurulum adımları.</summary>
public sealed class ApiSession(HttpClient client, string email, string password)
{
    public string Email { get; private set; } = email;
    public AuthResponseDto Auth { get; private set; } = null!;

    public static async Task<ApiSession> RegisterAsync(HttpClient client, string prefix, string password = "Passw0rd!")
    {
        var email = prefix.Contains('@') ? prefix : $"{prefix}-{Guid.NewGuid():N}@example.com";
        var session = new ApiSession(client, email, password);
        session.Auth = await session.ExpectAsync<AuthResponseDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/auth/register",
            new RegisterRequestDto { Email = email, Password = password, FirstName = "Ayşe", LastName = "Yılmaz" });
        return session;
    }

    public static async Task<ApiSession> LoginAsync(HttpClient client, string email, string password)
    {
        var session = new ApiSession(client, email, password);
        await session.ReLoginAsync();
        return session;
    }

    public static Task<ApiSession> LoginAsAdminAsync(HttpClient client) => LoginAsync(client, "admin@example.com", "admin123");

    public async Task ReLoginAsync(string? newEmail = null)
    {
        Email = newEmail ?? Email;
        Auth = await ExpectAsync<AuthResponseDto>(HttpStatusCode.OK, HttpMethod.Post, "/api/auth/login",
            new LoginRequestDto { Email = Email, Password = password });
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (Auth != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Auth.Token);
        if (body != null)
            request.Content = JsonContent.Create(body, options: TestJson.Options);
        return await client.SendAsync(request);
    }

    public async Task<T> ExpectAsync<T>(HttpStatusCode status, HttpMethod method, string path, object? body = null)
    {
        var response = await SendAsync(method, path, body);
        Assert.True(status == response.StatusCode, $"{method} {path}: {response.StatusCode} — {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<BaseResponseDto<T>>(TestJson.Options))!.Data!;
    }

    public async Task ExpectErrorAsync(HttpStatusCode status, string errorCode, HttpMethod method, string path, object? body = null)
    {
        var response = await SendAsync(method, path, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"{method} {path}: {response.StatusCode} — {text}");
        Assert.Contains($"\"errorCode\":\"{errorCode}\"", text);
    }

    public Task<AddressDto> CreateAddressAsync() =>
        ExpectAsync<AddressDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/address", new CreateAddressDto
        {
            Title = "Ev",
            FullAddress = "Gizli Sokak No:7",
            City = "İstanbul",
            District = "Kadıköy",
            PostalCode = "34710",
            PhoneNumber = "05551112233",
        });

    public Task<PaymentMethodDto> CreateCardAsync() =>
        ExpectAsync<PaymentMethodDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/paymentmethod", new CreatePaymentMethodDto
        {
            Type = "Card",
            CardHolderName = "Ayşe Yılmaz",
            CardNumber = "4111111111111111",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 3,
        });

    /// <summary>Yönetici oturumunda yeni ürün oluşturur.</summary>
    public async Task<ProductDto> CreateProductAsync(decimal price = 100m, int stock = 10, int discount = 0)
    {
        var categories = await ExpectAsync<List<CategoryDto>>(HttpStatusCode.OK, HttpMethod.Get, "/api/category");
        return await ExpectAsync<ProductDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/product", new ProductDto
        {
            ProductName = $"Test Ürün {Guid.NewGuid():N}",
            UnitPrice = price,
            UnitInStock = stock,
            Discount = discount,
            QuantityPerUnit = "1 adet",
            CategoryId = categories[0].Id,
            IsActive = true,
        });
    }

    /// <summary>Yönetici oturumunda sipariş durumunu değiştirir.</summary>
    public Task<OrderDto> SetOrderStatusAsync(int orderId, string status) =>
        ExpectAsync<OrderDto>(HttpStatusCode.OK, HttpMethod.Put, $"/api/order/{orderId}/status", new UpdateOrderStatusDto { Status = status });
}
