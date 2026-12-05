using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Services;

namespace EcommerceBackend.Infrastructure.Web.Controllers
{
    [Route("api/[controller]")]
    public class HelpSupportController : ApiControllerBase
    {
        private readonly IHelpSupportService _helpSupportService;

        public HelpSupportController(IHelpSupportService helpSupportService)
        {
            _helpSupportService = helpSupportService;
        }

        [HttpGet("articles")]
        public async Task<ActionResult<BaseResponseDto<List<HelpArticleDto>>>> GetHelpArticles(
            [FromQuery] string? category = null,
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10) =>
            Respond(await _helpSupportService.GetHelpArticlesAsync(category, pageNumber, pageSize));

        [HttpGet("articles/{articleId}")]
        public async Task<ActionResult<BaseResponseDto<HelpArticleDto>>> GetHelpArticle(int articleId) =>
            Respond(await _helpSupportService.GetHelpArticleByIdAsync(articleId));

        [HttpPost("articles")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<HelpArticleDto>>> CreateHelpArticle([FromBody] CreateHelpArticleDto createHelpArticleDto) =>
            RespondCreated(await _helpSupportService.CreateHelpArticleAsync(createHelpArticleDto));

        [HttpPut("articles/{articleId}")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<HelpArticleDto>>> UpdateHelpArticle(
            int articleId,
            [FromBody] UpdateHelpArticleDto dto) =>
            Respond(await _helpSupportService.UpdateHelpArticleAsync(articleId, dto));

        [HttpDelete("articles/{articleId}")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<string>>> DeleteHelpArticle(int articleId) =>
            Respond(await _helpSupportService.DeleteHelpArticleAsync(articleId));

        [HttpGet("faqs")]
        public async Task<ActionResult<BaseResponseDto<List<FaqDto>>>> GetFaqs(
            [FromQuery] string? category = null,
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10) =>
            Respond(await _helpSupportService.GetFaqsAsync(category, pageNumber, pageSize));

        [HttpGet("faqs/{faqId}")]
        public async Task<ActionResult<BaseResponseDto<FaqDto>>> GetFaqById(int faqId) =>
            Respond(await _helpSupportService.GetFaqByIdAsync(faqId));

        [HttpPost("faqs")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<FaqDto>>> CreateFaq([FromBody] CreateFaqDto dto) =>
            RespondCreated(await _helpSupportService.CreateFaqAsync(dto));

        [HttpPut("faqs/{faqId}")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<FaqDto>>> UpdateFaq(int faqId, [FromBody] UpdateFaqDto dto) =>
            Respond(await _helpSupportService.UpdateFaqAsync(faqId, dto));

        [HttpDelete("faqs/{faqId}")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<string>>> DeleteFaq(int faqId) =>
            Respond(await _helpSupportService.DeleteFaqAsync(faqId));

        [HttpPost("contact")]
        public async Task<ActionResult<BaseResponseDto<string>>> SubmitContactForm([FromBody] ContactFormDto contactFormDto) =>
            Respond(await _helpSupportService.SubmitContactFormAsync(contactFormDto));

        [HttpGet("contact/admin")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<List<ContactMessageDto>>>> GetContactMessagesAdmin(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20) =>
            Respond(await _helpSupportService.GetContactMessagesAdminAsync(pageNumber, pageSize));

        [HttpGet("tickets/admin")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<List<SupportTicketDto>>>> GetAllSupportTicketsForAdmin(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20) =>
            Respond(await _helpSupportService.GetAllSupportTicketsAdminAsync(pageNumber, pageSize));

        [HttpGet("tickets")]
        [Authorize]
        public async Task<ActionResult<BaseResponseDto<List<SupportTicketDto>>>> GetUserSupportTickets(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10) =>
            Respond(await _helpSupportService.GetUserSupportTicketsAsync(CurrentUserId, pageNumber, pageSize));

        [HttpGet("tickets/{ticketId}")]
        [Authorize]
        public async Task<ActionResult<BaseResponseDto<SupportTicketDto>>> GetSupportTicket(int ticketId) =>
            Respond(await _helpSupportService.GetSupportTicketByIdAsync(ticketId, CurrentUserId, IsAdmin));

        [HttpPost("tickets")]
        [Authorize]
        public async Task<ActionResult<BaseResponseDto<SupportTicketDto>>> CreateSupportTicket([FromBody] CreateSupportTicketDto createSupportTicketDto) =>
            RespondCreated(await _helpSupportService.CreateSupportTicketAsync(CurrentUserId, createSupportTicketDto));

        [HttpPost("tickets/{ticketId}/messages")]
        [Authorize]
        public async Task<ActionResult<BaseResponseDto<SupportMessageDto>>> AddSupportMessage(
            int ticketId,
            [FromBody] AddSupportMessageDto dto) =>
            RespondCreated(await _helpSupportService.AddSupportMessageAsync(ticketId, CurrentUserId, IsAdmin, dto));

        [HttpPut("tickets/{ticketId}/status")]
        [Authorize(Roles = UserRoles.Admin)]
        public async Task<ActionResult<BaseResponseDto<SupportTicketDto>>> UpdateSupportTicket(
            int ticketId,
            [FromBody] UpdateSupportTicketDto dto) =>
            Respond(await _helpSupportService.UpdateSupportTicketAsync(ticketId, dto));
    }
}
