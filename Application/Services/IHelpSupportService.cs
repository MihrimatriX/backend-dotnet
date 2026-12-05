using EcommerceBackend.Application.DTOs;

namespace EcommerceBackend.Application.Services
{
    public interface IHelpSupportService
    {
        // Yardım makaleleri
        Task<BaseResponseDto<List<HelpArticleDto>>> GetHelpArticlesAsync(string? category = null, int pageNumber = 1, int pageSize = 10);
        Task<BaseResponseDto<HelpArticleDto>> GetHelpArticleByIdAsync(int articleId);
        Task<BaseResponseDto<HelpArticleDto>> CreateHelpArticleAsync(CreateHelpArticleDto createHelpArticleDto);
        Task<BaseResponseDto<HelpArticleDto>> UpdateHelpArticleAsync(int articleId, UpdateHelpArticleDto dto);
        Task<BaseResponseDto<string>> DeleteHelpArticleAsync(int articleId);

        // Destek talepleri
        Task<BaseResponseDto<List<SupportTicketDto>>> GetAllSupportTicketsAdminAsync(int pageNumber = 1, int pageSize = 20);
        Task<BaseResponseDto<List<SupportTicketDto>>> GetUserSupportTicketsAsync(int userId, int pageNumber = 1, int pageSize = 10);
        Task<BaseResponseDto<SupportTicketDto>> GetSupportTicketByIdAsync(int ticketId, int userId, bool isAdmin);
        Task<BaseResponseDto<SupportTicketDto>> CreateSupportTicketAsync(int userId, CreateSupportTicketDto createSupportTicketDto);
        Task<BaseResponseDto<SupportMessageDto>> AddSupportMessageAsync(int ticketId, int userId, bool isAdmin, AddSupportMessageDto dto);
        Task<BaseResponseDto<SupportTicketDto>> UpdateSupportTicketAsync(int ticketId, UpdateSupportTicketDto dto);

        // SSS
        Task<BaseResponseDto<List<FaqDto>>> GetFaqsAsync(string? category = null, int pageNumber = 1, int pageSize = 10);
        Task<BaseResponseDto<FaqDto>> GetFaqByIdAsync(int faqId);
        Task<BaseResponseDto<FaqDto>> CreateFaqAsync(CreateFaqDto dto);
        Task<BaseResponseDto<FaqDto>> UpdateFaqAsync(int faqId, UpdateFaqDto dto);
        Task<BaseResponseDto<string>> DeleteFaqAsync(int faqId);

        // İletişim formu
        Task<BaseResponseDto<string>> SubmitContactFormAsync(ContactFormDto contactFormDto);
        Task<BaseResponseDto<List<ContactMessageDto>>> GetContactMessagesAdminAsync(int pageNumber = 1, int pageSize = 20);
    }
}
