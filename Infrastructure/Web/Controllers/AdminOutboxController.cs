using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Infrastructure.Data;
using EcommerceBackend.Infrastructure.Messaging.Outbox;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Infrastructure.Web.Controllers;

[Route("api/admin/outbox")]
[Authorize(Roles = UserRoles.Admin)]
public class AdminOutboxController : ApiControllerBase
{
    private readonly ApplicationDbContext _context;

    public AdminOutboxController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet("dead-letter")]
    public async Task<ActionResult<BaseResponseDto<List<OutboxDeadLetterDto>>>> GetDeadLetters(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20)
    {
        var paging = Paging.Normalize(pageNumber, pageSize);
        var items = await _context.OutboxMessages
            .AsNoTracking()
            .Where(m => m.IsActive && m.ProcessedAtUtc == null && m.Attempts >= OutboxProcessor.MaxAttempts)
            .OrderByDescending(m => m.OccurredAtUtc)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .Select(m => new OutboxDeadLetterDto
            {
                Id = m.Id,
                Type = m.Type,
                Attempts = m.Attempts,
                LastError = m.LastError,
                OccurredAtUtc = m.OccurredAtUtc,
                UpdatedAt = m.UpdatedAt,
            })
            .ToListAsync();

        return Respond(BaseResponseDto<List<OutboxDeadLetterDto>>.SuccessResult(
            "Dead-letter outbox messages retrieved",
            items));
    }

    [HttpPost("{id}/retry")]
    public async Task<ActionResult<BaseResponseDto<string>>> RetryDeadLetter(int id)
    {
        var msg = await _context.OutboxMessages.FirstOrDefaultAsync(m => m.Id == id && m.IsActive);
        if (msg == null)
            return Respond(BaseResponseDto<string>.NotFound("Outbox message not found", ErrorCodes.OutboxMessageNotFound));

        msg.Attempts = 0;
        msg.NextAttemptAtUtc = null;
        msg.LockedUntilUtc = null;
        msg.LastError = null;
        msg.ProcessedAtUtc = null;
        msg.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return Respond(BaseResponseDto<string>.SuccessResult("Outbox message requeued", "Outbox message requeued"));
    }
}

public sealed class OutboxDeadLetterDto
{
    public int Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public DateTime UpdatedAt { get; set; }
}
