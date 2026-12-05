using EcommerceBackend.Application.DTOs;

namespace EcommerceBackend.Application.Services
{
    public interface IProductService
    {
        Task<BaseResponseDto<PagedResultDto<ProductDto>>> GetProductsAsync(ProductFilterDto filterDto);
        Task<BaseResponseDto<ProductDto>> GetProductByIdAsync(int id);
        Task<BaseResponseDto<List<ProductDto>>> GetProductsByCategoryAsync(int categoryId);
        Task<BaseResponseDto<List<ProductDto>>> SearchProductsAsync(string searchTerm);
        Task<BaseResponseDto<List<ProductDto>>> GetFeaturedProductsAsync();
        Task<BaseResponseDto<List<ProductDto>>> GetDiscountedProductsAsync();
        Task<BaseResponseDto<ProductDto>> CreateProductAsync(ProductDto productDto);
        Task<BaseResponseDto<ProductDto>> UpdateProductAsync(int id, ProductDto productDto);
        Task<BaseResponseDto<string>> DeleteProductAsync(int id);

        // Varyantlar
        Task<BaseResponseDto<List<ProductVariantDto>>> GetVariantsAsync(int productId);
        Task<BaseResponseDto<ProductVariantDto>> CreateVariantAsync(int productId, CreateProductVariantDto dto);
        Task<BaseResponseDto<ProductVariantDto>> UpdateVariantAsync(int productId, int variantId, UpdateProductVariantDto dto);
        Task<BaseResponseDto<string>> DeleteVariantAsync(int productId, int variantId);

        // Çoklu görseller
        Task<BaseResponseDto<List<ProductImageDto>>> GetImagesAsync(int productId);
        Task<BaseResponseDto<ProductImageDto>> AddImageAsync(int productId, CreateProductImageDto dto);
        Task<BaseResponseDto<string>> DeleteImageAsync(int productId, int imageId);
    }
}
