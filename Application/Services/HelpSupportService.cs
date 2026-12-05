using EcommerceBackend.Application.Abstractions.Email;
using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Application.Services
{
    public class HelpSupportService : IHelpSupportService
    {
        private const string ContactThanks = "Thank you for your message. We will get back to you soon.";
        private static readonly string[] AllowedTicketStatuses = ["Open", "InProgress", "Resolved", "Closed"];
        private static readonly string[] AllowedPriorities = ["Low", "Medium", "High", "Urgent"];

        private readonly ApplicationDbContext _context;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<HelpSupportService> _logger;

        public HelpSupportService(
            ApplicationDbContext context,
            IEmailSender emailSender,
            ILogger<HelpSupportService> logger)
        {
            _context = context;
            _emailSender = emailSender;
            _logger = logger;
        }

        /// <summary>Yayımlanmış makaleler, en yeni önce.</summary>
        public async Task<BaseResponseDto<List<HelpArticleDto>>> GetHelpArticlesAsync(string? category = null, int pageNumber = 1, int pageSize = 10)
        {
            var paging = Paging.Normalize(pageNumber, pageSize);
            var query = _context.HelpArticles.AsNoTracking().Where(ha => ha.IsPublished && ha.IsActive);
            if (!string.IsNullOrEmpty(category))
                query = query.Where(ha => ha.Category == category);

            var articles = await query
                .OrderByDescending(ha => ha.CreatedAt)
                .ThenByDescending(ha => ha.Id)
                .Skip(paging.Skip)
                .Take(paging.PageSize)
                .ToListAsync();

            return BaseResponseDto<List<HelpArticleDto>>.SuccessResult(
                "Help articles retrieved successfully",
                articles.Select(ToDto).ToList());
        }

        /// <summary>Her okumada <c>viewCount</c> artar.</summary>
        public async Task<BaseResponseDto<HelpArticleDto>> GetHelpArticleByIdAsync(int articleId)
        {
            var article = await _context.HelpArticles
                .FirstOrDefaultAsync(ha => ha.Id == articleId && ha.IsPublished && ha.IsActive);
            if (article == null)
                return BaseResponseDto<HelpArticleDto>.NotFound("Help article not found", ErrorCodes.ArticleNotFound);

            article.ViewCount++;
            article.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return BaseResponseDto<HelpArticleDto>.SuccessResult("Help article retrieved successfully", ToDto(article));
        }

        public async Task<BaseResponseDto<HelpArticleDto>> CreateHelpArticleAsync(CreateHelpArticleDto createHelpArticleDto)
        {
            var article = new HelpArticle
            {
                Title = createHelpArticleDto.Title,
                Content = createHelpArticleDto.Content,
                Category = createHelpArticleDto.Category,
                Tags = FormatTags(createHelpArticleDto.Tags),
                ViewCount = 0,
                IsPublished = createHelpArticleDto.IsPublished,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.HelpArticles.Add(article);
            await _context.SaveChangesAsync();

            return BaseResponseDto<HelpArticleDto>.SuccessResult("Help article created successfully", ToDto(article));
        }

        public async Task<BaseResponseDto<HelpArticleDto>> UpdateHelpArticleAsync(int articleId, UpdateHelpArticleDto dto)
        {
            var article = await _context.HelpArticles.FirstOrDefaultAsync(ha => ha.Id == articleId && ha.IsActive);
            if (article == null)
                return BaseResponseDto<HelpArticleDto>.NotFound("Help article not found", ErrorCodes.ArticleNotFound);

            article.Title = dto.Title.Trim();
            article.Content = dto.Content;
            article.Category = dto.Category.Trim();
            if (dto.Tags != null)
                article.Tags = FormatTags(dto.Tags);
            if (dto.IsPublished is { } pub)
                article.IsPublished = pub;
            article.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return BaseResponseDto<HelpArticleDto>.SuccessResult("Help article updated successfully", ToDto(article));
        }

        public async Task<BaseResponseDto<string>> DeleteHelpArticleAsync(int articleId)
        {
            var article = await _context.HelpArticles.FirstOrDefaultAsync(ha => ha.Id == articleId && ha.IsActive);
            if (article == null)
                return BaseResponseDto<string>.NotFound("Help article not found", ErrorCodes.ArticleNotFound);

            article.IsActive = false;
            article.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return BaseResponseDto<string>.SuccessResult("Help article deleted successfully", "Help article deleted successfully");
        }

        public async Task<BaseResponseDto<SupportTicketDto>> CreateSupportTicketAsync(int userId, CreateSupportTicketDto createSupportTicketDto)
        {
            var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
            if (user == null)
                return BaseResponseDto<SupportTicketDto>.NotFound("User not found", ErrorCodes.UserNotFound);

            var ticket = new SupportTicket
            {
                UserId = userId,
                Subject = createSupportTicketDto.Subject,
                Description = createSupportTicketDto.Description,
                Category = createSupportTicketDto.Category,
                Priority = string.IsNullOrWhiteSpace(createSupportTicketDto.Priority) ? "Medium" : createSupportTicketDto.Priority,
                Status = "Open",
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.SupportTickets.Add(ticket);
            await _context.SaveChangesAsync();

            var ticketDto = new SupportTicketDto
            {
                Id = ticket.Id,
                UserId = ticket.UserId,
                UserName = user.FirstName + " " + user.LastName,
                Subject = ticket.Subject,
                Description = ticket.Description,
                Category = ticket.Category,
                Priority = ticket.Priority,
                Status = ticket.Status,
                AssignedTo = ticket.AssignedTo,
                CreatedAt = ticket.CreatedAt,
                UpdatedAt = ticket.UpdatedAt,
                Messages = new List<SupportMessageDto>()
            };

            return BaseResponseDto<SupportTicketDto>.SuccessResult("Support ticket created successfully", ticketDto);
        }

        public async Task<BaseResponseDto<List<SupportTicketDto>>> GetAllSupportTicketsAdminAsync(int pageNumber = 1, int pageSize = 20) =>
            BaseResponseDto<List<SupportTicketDto>>.SuccessResult(
                "Support tickets retrieved successfully",
                await QueryTicketsAsync(_context.SupportTickets.Where(st => st.IsActive), Paging.Normalize(pageNumber, pageSize)));

        public async Task<BaseResponseDto<List<SupportTicketDto>>> GetUserSupportTicketsAsync(int userId, int pageNumber = 1, int pageSize = 10) =>
            BaseResponseDto<List<SupportTicketDto>>.SuccessResult(
                "Support tickets retrieved successfully",
                await QueryTicketsAsync(_context.SupportTickets.Where(st => st.UserId == userId && st.IsActive), Paging.Normalize(pageNumber, pageSize)));

        public async Task<BaseResponseDto<SupportTicketDto>> GetSupportTicketByIdAsync(int ticketId, int userId, bool isAdmin)
        {
            var tickets = await QueryTicketsAsync(
                _context.SupportTickets.Where(st => st.Id == ticketId && st.IsActive),
                new Paging(1, 1));
            var ticket = tickets.FirstOrDefault();
            if (ticket == null)
                return BaseResponseDto<SupportTicketDto>.NotFound("Support ticket not found", ErrorCodes.TicketNotFound);

            if (!isAdmin && ticket.UserId != userId)
                return BaseResponseDto<SupportTicketDto>.Forbidden("You can only view your own support tickets");

            return BaseResponseDto<SupportTicketDto>.SuccessResult("Support ticket retrieved successfully", ticket);
        }

        public async Task<BaseResponseDto<SupportMessageDto>> AddSupportMessageAsync(
            int ticketId,
            int userId,
            bool isAdmin,
            AddSupportMessageDto dto)
        {
            var ticket = await _context.SupportTickets.FirstOrDefaultAsync(st => st.Id == ticketId && st.IsActive);
            if (ticket == null)
                return BaseResponseDto<SupportMessageDto>.NotFound("Support ticket not found", ErrorCodes.TicketNotFound);

            if (!isAdmin && ticket.UserId != userId)
                return BaseResponseDto<SupportMessageDto>.Forbidden("You can only reply to your own support tickets");

            var sender = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
            if (sender == null)
                return BaseResponseDto<SupportMessageDto>.NotFound("User not found", ErrorCodes.UserNotFound);

            var now = DateTime.UtcNow;
            var message = new SupportMessage
            {
                TicketId = ticketId,
                UserId = userId,
                Message = dto.Message.Trim(),
                IsFromSupport = isAdmin,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            };

            _context.SupportMessages.Add(message);
            ticket.UpdatedAt = now;
            if (isAdmin && ticket.Status == "Open")
                ticket.Status = "InProgress";

            if (isAdmin && ticket.UserId != userId)
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = ticket.UserId,
                    Title = "Destek talebinize yanıt geldi",
                    Message = $"#{ticket.Id} ({ticket.Subject}) destek talebinize yeni bir yanıt eklendi.",
                    Type = "Support",
                    ActionUrl = $"/support/tickets/{ticket.Id}",
                    IsRead = false,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }

            await _context.SaveChangesAsync();

            return BaseResponseDto<SupportMessageDto>.SuccessResult(
                "Support message added successfully",
                new SupportMessageDto
                {
                    Id = message.Id,
                    TicketId = message.TicketId,
                    UserId = message.UserId,
                    UserName = $"{sender.FirstName} {sender.LastName}".Trim(),
                    Message = message.Message,
                    IsFromSupport = message.IsFromSupport,
                    CreatedAt = message.CreatedAt,
                });
        }

        public async Task<BaseResponseDto<SupportTicketDto>> UpdateSupportTicketAsync(int ticketId, UpdateSupportTicketDto dto)
        {
            var ticket = await _context.SupportTickets.FirstOrDefaultAsync(st => st.Id == ticketId && st.IsActive);
            if (ticket == null)
                return BaseResponseDto<SupportTicketDto>.NotFound("Support ticket not found", ErrorCodes.TicketNotFound);

            var now = DateTime.UtcNow;
            var statusChanged = false;
            if (!string.IsNullOrWhiteSpace(dto.Status))
            {
                var canonicalStatus = AllowedTicketStatuses.FirstOrDefault(s =>
                    string.Equals(s, dto.Status.Trim(), StringComparison.OrdinalIgnoreCase));
                if (canonicalStatus == null)
                {
                    return BaseResponseDto<SupportTicketDto>.Fail(
                        $"Invalid ticket status. Allowed: {string.Join(", ", AllowedTicketStatuses)}.",
                        ErrorCodes.InvalidStatus);
                }

                statusChanged = !string.Equals(ticket.Status, canonicalStatus, StringComparison.Ordinal);
                ticket.Status = canonicalStatus;
            }

            if (!string.IsNullOrWhiteSpace(dto.Priority))
            {
                var canonicalPriority = AllowedPriorities.FirstOrDefault(p =>
                    string.Equals(p, dto.Priority.Trim(), StringComparison.OrdinalIgnoreCase));
                if (canonicalPriority == null)
                {
                    return BaseResponseDto<SupportTicketDto>.Fail(
                        $"Invalid priority. Allowed: {string.Join(", ", AllowedPriorities)}.",
                        ErrorCodes.ValidationError);
                }
                ticket.Priority = canonicalPriority;
            }

            if (dto.AssignedTo != null)
                ticket.AssignedTo = string.IsNullOrWhiteSpace(dto.AssignedTo) ? null : dto.AssignedTo.Trim();

            ticket.UpdatedAt = now;

            if (statusChanged)
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = ticket.UserId,
                    Title = "Destek talebi durumu güncellendi",
                    Message = $"#{ticket.Id} ({ticket.Subject}) destek talebinizin durumu '{ticket.Status}' olarak güncellendi.",
                    Type = "Support",
                    ActionUrl = $"/support/tickets/{ticket.Id}",
                    IsRead = false,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }

            await _context.SaveChangesAsync();

            var updated = (await QueryTicketsAsync(
                _context.SupportTickets.Where(st => st.Id == ticketId),
                new Paging(1, 1))).First();

            return BaseResponseDto<SupportTicketDto>.SuccessResult("Support ticket updated successfully", updated);
        }

        public async Task<BaseResponseDto<List<FaqDto>>> GetFaqsAsync(string? category = null, int pageNumber = 1, int pageSize = 10)
        {
            var paging = Paging.Normalize(pageNumber, pageSize);
            var query = _context.Faqs.AsNoTracking().Where(f => f.IsPublished && f.IsActive);
            if (!string.IsNullOrEmpty(category))
                query = query.Where(f => f.Category == category);

            var faqs = await query
                .OrderByDescending(f => f.CreatedAt)
                .ThenByDescending(f => f.Id)
                .Skip(paging.Skip)
                .Take(paging.PageSize)
                .Select(f => ToFaqDto(f))
                .ToListAsync();

            return BaseResponseDto<List<FaqDto>>.SuccessResult("FAQs retrieved successfully", faqs);
        }

        public async Task<BaseResponseDto<FaqDto>> GetFaqByIdAsync(int faqId)
        {
            var faq = await _context.Faqs.FirstOrDefaultAsync(f => f.Id == faqId && f.IsPublished && f.IsActive);
            if (faq == null)
                return BaseResponseDto<FaqDto>.NotFound("FAQ not found", ErrorCodes.FaqNotFound);

            faq.ViewCount++;
            faq.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return BaseResponseDto<FaqDto>.SuccessResult("FAQ retrieved successfully", ToFaqDto(faq));
        }

        public async Task<BaseResponseDto<FaqDto>> CreateFaqAsync(CreateFaqDto dto)
        {
            var now = DateTime.UtcNow;
            var faq = new Faq
            {
                Question = dto.Question.Trim(),
                Answer = dto.Answer.Trim(),
                Category = dto.Category.Trim(),
                ViewCount = 0,
                IsPublished = dto.IsPublished,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            };

            _context.Faqs.Add(faq);
            await _context.SaveChangesAsync();

            return BaseResponseDto<FaqDto>.SuccessResult("FAQ created successfully", ToFaqDto(faq));
        }

        public async Task<BaseResponseDto<FaqDto>> UpdateFaqAsync(int faqId, UpdateFaqDto dto)
        {
            var faq = await _context.Faqs.FirstOrDefaultAsync(f => f.Id == faqId && f.IsActive);
            if (faq == null)
                return BaseResponseDto<FaqDto>.NotFound("FAQ not found", ErrorCodes.FaqNotFound);

            faq.Question = dto.Question.Trim();
            faq.Answer = dto.Answer.Trim();
            faq.Category = dto.Category.Trim();
            if (dto.IsPublished is { } pub)
                faq.IsPublished = pub;
            faq.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return BaseResponseDto<FaqDto>.SuccessResult("FAQ updated successfully", ToFaqDto(faq));
        }

        public async Task<BaseResponseDto<string>> DeleteFaqAsync(int faqId)
        {
            var faq = await _context.Faqs.FirstOrDefaultAsync(f => f.Id == faqId && f.IsActive);
            if (faq == null)
                return BaseResponseDto<string>.NotFound("FAQ not found", ErrorCodes.FaqNotFound);

            faq.IsActive = false;
            faq.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return BaseResponseDto<string>.SuccessResult("FAQ deleted successfully", "FAQ deleted successfully");
        }

        /// <summary>İletişim formu veritabanına kaydedilir ve e-posta bildirim akışına iletilir.</summary>
        public async Task<BaseResponseDto<string>> SubmitContactFormAsync(ContactFormDto contactFormDto)
        {
            var now = DateTime.UtcNow;
            var entity = new ContactMessage
            {
                Name = contactFormDto.Name.Trim(),
                Email = AuthService.NormalizeEmail(contactFormDto.Email),
                Phone = string.IsNullOrWhiteSpace(contactFormDto.Phone) ? null : contactFormDto.Phone.Trim(),
                Subject = contactFormDto.Subject.Trim(),
                Message = contactFormDto.Message.Trim(),
                Category = string.IsNullOrWhiteSpace(contactFormDto.Category) ? "General" : contactFormDto.Category.Trim(),
                IsReviewed = false,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            };

            _context.ContactMessages.Add(entity);
            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Contact form persisted: id={Id}, category={Category}, subject={Subject}, email={Email}",
                entity.Id, entity.Category, entity.Subject, entity.Email);

            await _emailSender.SendAsync(
                entity.Email,
                $"Mesajınız alındı: {entity.Subject}",
                $"Merhaba {entity.Name}, iletişim mesajınız (#{entity.Id}) destek ekibimize iletildi.");

            return BaseResponseDto<string>.SuccessResult("Contact form submitted successfully", ContactThanks);
        }

        public async Task<BaseResponseDto<List<ContactMessageDto>>> GetContactMessagesAdminAsync(int pageNumber = 1, int pageSize = 20)
        {
            var paging = Paging.Normalize(pageNumber, pageSize);
            var messages = await _context.ContactMessages
                .AsNoTracking()
                .Where(m => m.IsActive)
                .OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id)
                .Skip(paging.Skip)
                .Take(paging.PageSize)
                .Select(m => new ContactMessageDto
                {
                    Id = m.Id,
                    Name = m.Name,
                    Email = m.Email,
                    Phone = m.Phone,
                    Subject = m.Subject,
                    Message = m.Message,
                    Category = m.Category,
                    IsReviewed = m.IsReviewed,
                    CreatedAt = m.CreatedAt,
                })
                .ToListAsync();

            return BaseResponseDto<List<ContactMessageDto>>.SuccessResult("Contact messages retrieved successfully", messages);
        }

        private static string FormatTags(IEnumerable<string>? tags) =>
            string.Join(",", (tags ?? [])
                .Select(t => t.Trim())
                .Where(t => t.Length > 0));

        private static FaqDto ToFaqDto(Faq f) => new()
        {
            Id = f.Id,
            Question = f.Question,
            Answer = f.Answer,
            Category = f.Category,
            ViewCount = f.ViewCount,
            IsPublished = f.IsPublished,
            CreatedAt = f.CreatedAt,
            UpdatedAt = f.UpdatedAt
        };

        private static Task<List<SupportTicketDto>> QueryTicketsAsync(IQueryable<SupportTicket> query, Paging paging) =>
            query
                .AsNoTracking()
                .OrderByDescending(st => st.CreatedAt)
                .ThenByDescending(st => st.Id)
                .Skip(paging.Skip)
                .Take(paging.PageSize)
                .Select(st => new SupportTicketDto
                {
                    Id = st.Id,
                    UserId = st.UserId,
                    UserName = st.User.FirstName + " " + st.User.LastName,
                    Subject = st.Subject,
                    Description = st.Description,
                    Category = st.Category,
                    Priority = st.Priority,
                    Status = st.Status,
                    AssignedTo = st.AssignedTo,
                    CreatedAt = st.CreatedAt,
                    UpdatedAt = st.UpdatedAt,
                    Messages = st.Messages
                        .Where(m => m.IsActive)
                        .OrderBy(m => m.CreatedAt)
                        .Select(m => new SupportMessageDto
                        {
                            Id = m.Id,
                            TicketId = m.TicketId,
                            UserId = m.UserId,
                            UserName = m.User.FirstName + " " + m.User.LastName,
                            Message = m.Message,
                            IsFromSupport = m.IsFromSupport,
                            CreatedAt = m.CreatedAt
                        })
                        .ToList()
                })
                .ToListAsync();

        /// <summary><c>Tags</c> virgülle ayrılmış saklanır.</summary>
        private static HelpArticleDto ToDto(HelpArticle a) => new()
        {
            Id = a.Id,
            Title = a.Title,
            Content = a.Content,
            Category = a.Category,
            Tags = (a.Tags ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList(),
            ViewCount = a.ViewCount,
            IsPublished = a.IsPublished,
            CreatedAt = a.CreatedAt,
            UpdatedAt = a.UpdatedAt
        };
    }
}
