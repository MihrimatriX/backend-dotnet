using EcommerceBackend.Application.Abstractions.Caching;
using EcommerceBackend.Application.Catalog;
using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using EcommerceBackend.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EcommerceBackend.Application.Services
{
    public class ProductService : IProductService
    {
        /// <summary>Vitrin listeleri (öne çıkan / indirimli) en fazla bu kadar ürün döner (§4.2).</summary>
        private const int ShowcaseLimit = 20;

        private readonly IProductRepository _productRepository;
        private readonly ApplicationDbContext _context;
        private readonly ICatalogReadCache _catalogCache;
        private readonly IOptionsMonitor<CatalogCacheOptions> _catalogCacheOptions;

        public ProductService(
            IProductRepository productRepository,
            ApplicationDbContext context,
            ICatalogReadCache catalogCache,
            IOptionsMonitor<CatalogCacheOptions> catalogCacheOptions)
        {
            _productRepository = productRepository;
            _context = context;
            _catalogCache = catalogCache;
            _catalogCacheOptions = catalogCacheOptions;
        }

        public async Task<BaseResponseDto<PagedResultDto<ProductDto>>> GetProductsAsync(ProductFilterDto filterDto)
        {
            var paging = Paging.Normalize(filterDto.PageNumber, filterDto.PageSize);
            var (products, totalCount) = await _productRepository.GetPageAsync(new ProductQuery(
                filterDto.CategoryId,
                filterDto.SubCategoryId,
                filterDto.MinPrice,
                filterDto.MaxPrice,
                filterDto.SearchTerm,
                filterDto.SortBy,
                Descending: string.Equals(filterDto.SortOrder?.Trim(), "desc", StringComparison.OrdinalIgnoreCase),
                paging.Skip,
                paging.PageSize));

            var pagedResult = new PagedResultDto<ProductDto>
            {
                Items = await ToDtosAsync(products),
                TotalCount = totalCount,
                PageNumber = paging.PageNumber,
                PageSize = paging.PageSize,
            };

            return BaseResponseDto<PagedResultDto<ProductDto>>.SuccessResult("Products retrieved successfully", pagedResult);
        }

        public async Task<BaseResponseDto<ProductDto>> GetProductByIdAsync(int id)
        {
            var product = await _productRepository.GetActiveByIdAsync(id);
            if (product == null)
                return ProductNotFound<ProductDto>();

            return BaseResponseDto<ProductDto>.SuccessResult("Product retrieved successfully", await ToDtoAsync(product));
        }

        public async Task<BaseResponseDto<List<ProductDto>>> GetProductsByCategoryAsync(int categoryId)
        {
            var products = await _productRepository.GetByCategoryAsync(categoryId);
            return BaseResponseDto<List<ProductDto>>.SuccessResult("Products retrieved successfully", await ToDtosAsync(products));
        }

        public async Task<BaseResponseDto<List<ProductDto>>> SearchProductsAsync(string searchTerm)
        {
            var products = await _productRepository.SearchAsync(searchTerm);
            return BaseResponseDto<List<ProductDto>>.SuccessResult("Products retrieved successfully", await ToDtosAsync(products));
        }

        /// <summary>İndirim &gt; %20 veya son 7 günde eklenmiş; en yeni önce, en fazla 20.</summary>
        public Task<BaseResponseDto<List<ProductDto>>> GetFeaturedProductsAsync() =>
            GetCachedShowcaseAsync(
                CatalogCacheKeys.FeaturedProducts,
                _catalogCacheOptions.CurrentValue.FeaturedTtlMinutes,
                () => _productRepository.GetFeaturedAsync(DateTime.UtcNow.AddDays(-7), ShowcaseLimit),
                "Featured products retrieved successfully");

        /// <summary>İndirim &gt; 0; indirim oranı yüksek olan önce, en fazla 20.</summary>
        public Task<BaseResponseDto<List<ProductDto>>> GetDiscountedProductsAsync() =>
            GetCachedShowcaseAsync(
                CatalogCacheKeys.DiscountedProducts,
                _catalogCacheOptions.CurrentValue.DiscountedTtlMinutes,
                () => _productRepository.GetDiscountedAsync(ShowcaseLimit),
                "Discounted products retrieved successfully");

        public async Task<BaseResponseDto<ProductDto>> CreateProductAsync(ProductDto productDto)
        {
            var referenceError = await ValidateReferencesAsync(productDto);
            if (referenceError != null)
                return referenceError;

            var product = new Product
            {
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            };
            Apply(productDto, product);
            await _productRepository.CreateAsync(product);
            await _catalogCache.InvalidateCatalogListsAsync();

            var created = await _productRepository.GetByIdAsync(product.Id);
            return BaseResponseDto<ProductDto>.SuccessResult("Product created successfully", await ToDtoAsync(created!));
        }

        public async Task<BaseResponseDto<ProductDto>> UpdateProductAsync(int id, ProductDto productDto)
        {
            var product = await _productRepository.GetByIdAsync(id);
            if (product == null)
                return ProductNotFound<ProductDto>();

            var referenceError = await ValidateReferencesAsync(productDto);
            if (referenceError != null)
                return referenceError;

            var previousEffectivePrice = ProductPricing.EffectiveUnitPrice(product.UnitPrice, product.Discount);
            var previousStock = product.UnitInStock;

            Apply(productDto, product);
            product.UpdatedAt = DateTime.UtcNow;

            var newEffectivePrice = ProductPricing.EffectiveUnitPrice(product.UnitPrice, product.Discount);
            await DispatchFavoriteAlertsAsync(product, previousEffectivePrice, newEffectivePrice, previousStock);

            await _productRepository.SaveChangesAsync();
            await _catalogCache.InvalidateCatalogListsAsync();

            var updated = await _productRepository.GetByIdAsync(id);
            return BaseResponseDto<ProductDto>.SuccessResult("Product updated successfully", await ToDtoAsync(updated!));
        }

        public async Task<BaseResponseDto<string>> DeleteProductAsync(int id)
        {
            var product = await _productRepository.GetActiveByIdAsync(id);
            if (product == null)
                return ProductNotFound<string>();

            product.IsActive = false;
            product.UpdatedAt = DateTime.UtcNow;
            await _productRepository.SaveChangesAsync();
            await _catalogCache.InvalidateCatalogListsAsync();

            return BaseResponseDto<string>.SuccessResult("Product deleted successfully", "Product deleted successfully");
        }

        public async Task<BaseResponseDto<List<ProductVariantDto>>> GetVariantsAsync(int productId)
        {
            if (!await _context.Products.AnyAsync(p => p.Id == productId && p.IsActive))
                return ProductNotFound<List<ProductVariantDto>>();

            var variants = await _context.ProductVariants
                .AsNoTracking()
                .Where(v => v.ProductId == productId && v.IsActive)
                .OrderBy(v => v.Id)
                .ToListAsync();

            return BaseResponseDto<List<ProductVariantDto>>.SuccessResult(
                "Product variants retrieved successfully",
                variants.Select(ToVariantDto).ToList());
        }

        public async Task<BaseResponseDto<ProductVariantDto>> CreateVariantAsync(int productId, CreateProductVariantDto dto)
        {
            if (!await _context.Products.AnyAsync(p => p.Id == productId && p.IsActive))
                return ProductNotFound<ProductVariantDto>();

            var sku = dto.Sku.Trim().ToUpperInvariant();
            if (await _context.ProductVariants.AnyAsync(v => v.Sku == sku))
                return BaseResponseDto<ProductVariantDto>.Fail("SKU already exists.", ErrorCodes.DuplicateSku, 409);

            var now = DateTime.UtcNow;
            var variant = new ProductVariant
            {
                ProductId = productId,
                Sku = sku,
                VariantName = dto.VariantName.Trim(),
                Color = dto.Color?.Trim(),
                Size = dto.Size?.Trim(),
                PriceOverride = dto.PriceOverride,
                StockQuantity = dto.StockQuantity,
                ImageUrl = dto.ImageUrl?.Trim(),
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            };

            _context.ProductVariants.Add(variant);
            await _context.SaveChangesAsync();

            return BaseResponseDto<ProductVariantDto>.SuccessResult("Product variant created successfully", ToVariantDto(variant));
        }

        public async Task<BaseResponseDto<ProductVariantDto>> UpdateVariantAsync(int productId, int variantId, UpdateProductVariantDto dto)
        {
            var variant = await _context.ProductVariants
                .FirstOrDefaultAsync(v => v.Id == variantId && v.ProductId == productId);
            if (variant == null)
                return BaseResponseDto<ProductVariantDto>.NotFound("Product variant not found", ErrorCodes.VariantNotFound);

            var sku = dto.Sku.Trim().ToUpperInvariant();
            if (await _context.ProductVariants.AnyAsync(v => v.Id != variantId && v.Sku == sku))
                return BaseResponseDto<ProductVariantDto>.Fail("SKU already exists.", ErrorCodes.DuplicateSku, 409);

            variant.Sku = sku;
            variant.VariantName = dto.VariantName.Trim();
            variant.Color = dto.Color?.Trim();
            variant.Size = dto.Size?.Trim();
            variant.PriceOverride = dto.PriceOverride;
            variant.StockQuantity = dto.StockQuantity;
            variant.ImageUrl = dto.ImageUrl?.Trim();
            if (dto.IsActive is { } active)
                variant.IsActive = active;
            variant.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return BaseResponseDto<ProductVariantDto>.SuccessResult("Product variant updated successfully", ToVariantDto(variant));
        }

        public async Task<BaseResponseDto<string>> DeleteVariantAsync(int productId, int variantId)
        {
            var variant = await _context.ProductVariants
                .FirstOrDefaultAsync(v => v.Id == variantId && v.ProductId == productId && v.IsActive);
            if (variant == null)
                return BaseResponseDto<string>.NotFound("Product variant not found", ErrorCodes.VariantNotFound);

            variant.IsActive = false;
            variant.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return BaseResponseDto<string>.SuccessResult("Product variant deleted successfully", "Product variant deleted successfully");
        }

        public async Task<BaseResponseDto<List<ProductImageDto>>> GetImagesAsync(int productId)
        {
            if (!await _context.Products.AnyAsync(p => p.Id == productId && p.IsActive))
                return ProductNotFound<List<ProductImageDto>>();

            var images = await _context.ProductImages
                .AsNoTracking()
                .Where(i => i.ProductId == productId && i.IsActive)
                .OrderByDescending(i => i.IsPrimary)
                .ThenBy(i => i.SortOrder)
                .ThenBy(i => i.Id)
                .ToListAsync();

            return BaseResponseDto<List<ProductImageDto>>.SuccessResult(
                "Product images retrieved successfully",
                images.Select(ToImageDto).ToList());
        }

        public async Task<BaseResponseDto<ProductImageDto>> AddImageAsync(int productId, CreateProductImageDto dto)
        {
            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == productId && p.IsActive);
            if (product == null)
                return ProductNotFound<ProductImageDto>();

            var now = DateTime.UtcNow;
            if (dto.IsPrimary)
            {
                var existingPrimary = await _context.ProductImages
                    .Where(i => i.ProductId == productId && i.IsPrimary && i.IsActive)
                    .ToListAsync();
                foreach (var img in existingPrimary)
                {
                    img.IsPrimary = false;
                    img.UpdatedAt = now;
                }
                product.ImageUrl = dto.Url.Trim();
                product.UpdatedAt = now;
            }

            var image = new ProductImage
            {
                ProductId = productId,
                Url = dto.Url.Trim(),
                AltText = dto.AltText?.Trim(),
                SortOrder = dto.SortOrder,
                IsPrimary = dto.IsPrimary,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            };

            _context.ProductImages.Add(image);
            await _context.SaveChangesAsync();
            if (dto.IsPrimary)
                await _catalogCache.InvalidateCatalogListsAsync();

            return BaseResponseDto<ProductImageDto>.SuccessResult("Product image added successfully", ToImageDto(image));
        }

        public async Task<BaseResponseDto<string>> DeleteImageAsync(int productId, int imageId)
        {
            var image = await _context.ProductImages
                .FirstOrDefaultAsync(i => i.Id == imageId && i.ProductId == productId && i.IsActive);
            if (image == null)
                return BaseResponseDto<string>.NotFound("Product image not found", ErrorCodes.ImageNotFound);

            image.IsActive = false;
            image.IsPrimary = false;
            image.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return BaseResponseDto<string>.SuccessResult("Product image deleted successfully", "Product image deleted successfully");
        }

        /// <summary>
        /// Favoriye eklemiş ve ilgili bildirim tercihini açmış kullanıcılara fiyat düşüşü / stok yenilenme bildirimi ekler.
        /// </summary>
        private async Task DispatchFavoriteAlertsAsync(
            Product product,
            decimal previousEffectivePrice,
            decimal newEffectivePrice,
            int previousStock)
        {
            if (!product.IsActive)
                return;

            var priceDropped = newEffectivePrice < previousEffectivePrice;
            var backInStock = previousStock <= 0 && product.UnitInStock > 0;
            if (!priceDropped && !backInStock)
                return;

            var followerIds = await _context.Favorites
                .AsNoTracking()
                .Where(f => f.ProductId == product.Id && f.IsActive)
                .Select(f => f.UserId)
                .Distinct()
                .ToListAsync();
            if (followerIds.Count == 0)
                return;

            var settingsByUser = await _context.UserSettings
                .AsNoTracking()
                .Where(s => followerIds.Contains(s.UserId) && s.IsActive)
                .ToDictionaryAsync(s => s.UserId);

            var now = DateTime.UtcNow;
            foreach (var uid in followerIds)
            {
                settingsByUser.TryGetValue(uid, out var pref);
                if (priceDropped && (pref?.PriceAlerts ?? true))
                {
                    _context.Notifications.Add(new Notification
                    {
                        UserId = uid,
                        Title = "Favori ürününüzde fiyat düştü",
                        Message = $"{product.ProductName} ürününün fiyatı {previousEffectivePrice:F2} TRY → {newEffectivePrice:F2} TRY oldu.",
                        Type = "PriceAlert",
                        ActionUrl = $"/products/{product.Id}",
                        IsRead = false,
                        IsActive = true,
                        CreatedAt = now,
                        UpdatedAt = now,
                    });
                }

                if (backInStock && (pref?.StockNotifications ?? true))
                {
                    _context.Notifications.Add(new Notification
                    {
                        UserId = uid,
                        Title = "Favori ürününüz tekrar stokta",
                        Message = $"{product.ProductName} tekrar stoklara girdi ({product.UnitInStock} adet).",
                        Type = "StockAlert",
                        ActionUrl = $"/products/{product.Id}",
                        IsRead = false,
                        IsActive = true,
                        CreatedAt = now,
                        UpdatedAt = now,
                    });
                }
            }
        }

        private static BaseResponseDto<T> ProductNotFound<T>() =>
            BaseResponseDto<T>.NotFound("Product not found", ErrorCodes.ProductNotFound);

        /// <summary>Kategori aktif olmalı; alt kategori verildiyse aynı kategoriye ait ve aktif olmalı.</summary>
        private async Task<BaseResponseDto<ProductDto>?> ValidateReferencesAsync(ProductDto dto)
        {
            if (!await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId && c.IsActive))
                return BaseResponseDto<ProductDto>.Fail("Category not found", ErrorCodes.CategoryNotFound);

            if (dto.SubCategoryId is { } subCategoryId
                && !await _context.SubCategories.AnyAsync(s => s.Id == subCategoryId && s.IsActive && s.CategoryId == dto.CategoryId))
            {
                return BaseResponseDto<ProductDto>.Fail("SubCategory not found", ErrorCodes.SubCategoryNotFound);
            }

            return null;
        }

        private static void Apply(ProductDto dto, Product product)
        {
            product.ProductName = dto.ProductName.Trim();
            product.UnitPrice = dto.UnitPrice;
            product.UnitInStock = dto.UnitInStock;
            product.QuantityPerUnit = dto.QuantityPerUnit;
            product.CategoryId = dto.CategoryId;
            product.SubCategoryId = dto.SubCategoryId;
            product.Description = dto.Description;
            product.ImageUrl = dto.ImageUrl;
            product.Discount = dto.Discount;
            product.IsActive = dto.IsActive;
        }

        private async Task<BaseResponseDto<List<ProductDto>>> GetCachedShowcaseAsync(
            string cacheKey,
            int ttlMinutes,
            Func<Task<IReadOnlyList<Product>>> load,
            string message)
        {
            var cached = await _catalogCache.GetAsync<List<ProductDto>>(cacheKey);
            if (cached is not null)
                return BaseResponseDto<List<ProductDto>>.SuccessResult(message, cached);

            var productDtos = await ToDtosAsync(await load());
            await _catalogCache.SetAsync(cacheKey, productDtos, TimeSpan.FromMinutes(Math.Max(1, ttlMinutes)));
            return BaseResponseDto<List<ProductDto>>.SuccessResult(message, productDtos);
        }

        private async Task<ProductDto> ToDtoAsync(Product product) => (await ToDtosAsync([product]))[0];

        private async Task<List<ProductDto>> ToDtosAsync(IReadOnlyList<Product> products)
        {
            var ratings = await _productRepository.GetRatingSummariesAsync(products.Select(p => p.Id).ToList());
            return products
                .Select(p => ToDto(p, ratings.TryGetValue(p.Id, out var rating) ? rating : null))
                .ToList();
        }

        private static ProductDto ToDto(Product product, ProductRatingSummary? rating) => new()
        {
            Id = product.Id,
            ProductName = product.ProductName,
            UnitPrice = product.UnitPrice,
            UnitInStock = product.UnitInStock,
            QuantityPerUnit = product.QuantityPerUnit,
            CategoryId = product.CategoryId,
            CategoryName = product.Category?.CategoryName,
            SubCategoryId = product.SubCategoryId,
            SubCategoryName = product.SubCategory?.SubCategoryName,
            Description = product.Description,
            ImageUrl = product.ImageUrl,
            Discount = product.Discount,
            IsActive = product.IsActive,
            AverageRating = rating is null ? 0 : Math.Round(rating.AverageRating, 1, MidpointRounding.AwayFromZero),
            TotalReviews = rating?.TotalReviews ?? 0,
            CreatedAt = product.CreatedAt,
            UpdatedAt = product.UpdatedAt,
        };

        private static ProductVariantDto ToVariantDto(ProductVariant v) => new()
        {
            Id = v.Id,
            ProductId = v.ProductId,
            Sku = v.Sku,
            VariantName = v.VariantName,
            Color = v.Color,
            Size = v.Size,
            PriceOverride = v.PriceOverride,
            StockQuantity = v.StockQuantity,
            ImageUrl = v.ImageUrl,
            IsActive = v.IsActive,
            CreatedAt = v.CreatedAt,
            UpdatedAt = v.UpdatedAt,
        };

        private static ProductImageDto ToImageDto(ProductImage i) => new()
        {
            Id = i.Id,
            ProductId = i.ProductId,
            Url = i.Url,
            AltText = i.AltText,
            SortOrder = i.SortOrder,
            IsPrimary = i.IsPrimary,
            CreatedAt = i.CreatedAt,
        };
    }
}
