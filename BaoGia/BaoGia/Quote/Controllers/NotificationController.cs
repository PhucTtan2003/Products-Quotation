using BaoGia.Quote.Models;
using BaoGia.Quote.Services;
using Microsoft.AspNetCore.Mvc;

namespace BaoGia.Quote.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class NotificationController : ControllerBase
    {
        private readonly INotificationService _noti;

        public NotificationController(INotificationService noti)
        {
            _noti = noti;
        }

        // GET /api/notification/today?role=Admin
        // Trả về thông báo trong ngày (UTC). Nếu có role => lọc theo role hoặc broadcast (null).
        [HttpGet("today")]
        public async Task<IActionResult> GetToday([FromQuery] string? role, CancellationToken ct)
        {
            var items = await _noti.GetTodayAsync(role, ct);
            return Ok(items);
        }

        // GET /api/notification/by-date?date=2025-10-23
        // Lấy theo ngày bất kỳ (phục vụ debug / tra cứu)
        [HttpGet("by-date")]
        public async Task<IActionResult> GetByDate([FromQuery] DateTime? date, CancellationToken ct)
        {
            var day = (date ?? DateTime.UtcNow).Date;
            var items = await _noti.GetByDateAsync(day);
            return Ok(items);
        }

        // POST /api/notification/test
        // Body JSON tối thiểu: { "title":"...", "message":"..." }
        // Tiện để bắn thử + broadcast ngay qua SignalR
        [HttpPost("test")]
        public async Task<IActionResult> PostTest([FromBody] Notification dto, CancellationToken ct)
        {
            if (dto == null) return BadRequest("Body rỗng.");
            if (string.IsNullOrWhiteSpace(dto.Title)) dto.Title = "Thông báo";
            if (string.IsNullOrWhiteSpace(dto.Message)) dto.Message = "Test notification";

            // điền mặc định nếu thiếu
            dto.CreatedAt = dto.CreatedAt == default ? DateTime.UtcNow : dto.CreatedAt;
            await _noti.InsertAndBroadcastAsync(dto, ct);
            return Ok(new { ok = true });
        }
    }
}
