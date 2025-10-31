// Hubs/NotificationHub.cs
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using BaoGia.Quote.Models;

namespace BaoGia.Quote.Hubs
{
    /// <summary>
    /// Hub thông báo realtime:
    /// - Khi kết nối: join "All", role (Admin/Employee/...), và user:{usernameNormalized}
    /// - Gửi tin:
    ///   + Broadcast(n)        -> lưu n.TargetRole="All" rồi gửi group "All"
    ///   + SendToRole(role,n)  -> lưu n.TargetRole=Role chuẩn hoá rồi gửi đúng group role
    ///   + SendToUser(u,n)     -> lưu n.TargetRole="user:{uNorm}" rồi gửi đúng group user:{uNorm}
    /// - MarkRead: đánh dấu đã đọc theo Id (caller).
    /// </summary>
    public class NotificationHub : Hub
    {
        private readonly ILogger<NotificationHub> _log;
        private readonly IMongoCollection<Notification> _notifications;

        public NotificationHub(ILogger<NotificationHub> log, IMongoDatabase db)
        {
            _log = log;
            _notifications = db.GetCollection<Notification>("Notification");
        }

        // ===== Helpers =====
        private static string Normalize(string? s)
            => string.IsNullOrWhiteSpace(s) ? "unknown" : s.Trim().ToLowerInvariant();

        private static string CanonicalRole(string? role)
        {
            if (string.IsNullOrWhiteSpace(role)) return "Guest";
            var r = role.Trim();
            if (r.Equals("all", System.StringComparison.OrdinalIgnoreCase)) return "All";
            if (r.Equals("admin", System.StringComparison.OrdinalIgnoreCase)) return "Admin";
            if (r.Equals("employee", System.StringComparison.OrdinalIgnoreCase)) return "Employee";
            return r; // giữ nguyên nếu role khác
        }

        private string UserNameRaw =>
            Context.User?.FindFirst(ClaimTypes.Name)?.Value
            ?? Context.User?.Identity?.Name
            ?? Context.User?.FindFirst(ClaimTypes.Email)?.Value
            ?? "unknown";

        private string UserNameNormalized => Normalize(UserNameRaw);

        private string? UserRoleRaw =>
            Context.User?.FindFirst(ClaimTypes.Role)?.Value;

        private static string UserGroup(string usernameNormalized) => $"user:{usernameNormalized}";

        // ===== Lifecycle =====
        public override async Task OnConnectedAsync()
        {
            var connId = Context.ConnectionId;
            var roleCanonical = CanonicalRole(UserRoleRaw);
            var userNorm = UserNameNormalized;

            await Groups.AddToGroupAsync(connId, "All");
            await Groups.AddToGroupAsync(connId, roleCanonical);
            await Groups.AddToGroupAsync(connId, UserGroup(userNorm));

            _log.LogInformation("NotificationHub connected: {User} ({Role}) -> {Conn}",
                UserNameRaw, roleCanonical, connId);

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? ex)
        {
            _log.LogInformation("NotificationHub disconnected: {Conn} (User={User})",
                Context.ConnectionId, UserNameRaw);
            await base.OnDisconnectedAsync(ex);
        }

        // ===== Group control (optional) =====
        public Task JoinGroup(string groupName)
            => Groups.AddToGroupAsync(Context.ConnectionId, groupName);

        public Task LeaveGroup(string groupName)
            => Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);

        // ===== Send APIs =====

        /// <summary>Gửi tới tất cả (All). Lưu DB trước khi push.</summary>
        public async Task Broadcast(Notification n)
        {
            var doc = NormalizeIncoming(n, targetRole: "All");
            await _notifications.InsertOneAsync(doc);
            await Clients.Group("All").SendAsync("ReceiveNotification", ToDto(doc));
        }

        /// <summary>Gửi tới 1 role (Admin/Employee/...). Lưu DB.</summary>
        public async Task SendToRole(string role, Notification n)
        {
            var canonical = CanonicalRole(role);
            var doc = NormalizeIncoming(n, targetRole: canonical);
            await _notifications.InsertOneAsync(doc);
            await Clients.Group(canonical).SendAsync("ReceiveNotification", ToDto(doc));
        }

        /// <summary>Gửi trực tiếp 1 user (username bất kể hoa/thường). Lưu DB.</summary>
        public async Task SendToUser(string username, Notification n)
        {
            var userNorm = Normalize(username);
            var group = UserGroup(userNorm);

            // LƯU TargetRole = "user:{userNorm}" để phía MVC chỉ query đúng người nhận
            var doc = NormalizeIncoming(n, targetRole: group);
            await _notifications.InsertOneAsync(doc);
            await Clients.Group(group).SendAsync("ReceiveNotification", ToDto(doc));
        }

        /// <summary>Đánh dấu đã đọc theo Id (caller).</summary>
        public async Task MarkRead(string notificationId)
        {
            if (!ObjectId.TryParse(notificationId, out _)) return;

            var upd = Builders<Notification>.Update.Set(x => x.IsRead, true);
            var res = await _notifications.UpdateOneAsync(x => x.Id == notificationId, upd);

            if (res.ModifiedCount > 0)
                await Clients.Caller.SendAsync("NotificationMarkedRead", notificationId);
        }

        // ===== Private utils =====

        /// <summary>
        /// Chuẩn hóa trước khi lưu/phát:
        /// - Gán Id mới, trim Title/Message
        /// - CreatedAt = UtcNow, IsRead=false
        /// - TargetRole lấy từ tham số 'targetRole' (ưu tiên) hoặc giữ nguyên incoming.TargetRole
        /// - Giữ PrefillUrl nếu có (deep-link mở form Create/CreateSensitech)
        /// </summary>
        private Notification NormalizeIncoming(Notification incoming, string? targetRole)
        {
            var nowUtc = DateTime.UtcNow;
            return new Notification
            {
                Id = ObjectId.GenerateNewId().ToString(),
                Title = string.IsNullOrWhiteSpace(incoming.Title) ? "Notification" : incoming.Title.Trim(),
                Message = string.IsNullOrWhiteSpace(incoming.Message) ? "" : incoming.Message.Trim(),
                TargetRole = string.IsNullOrWhiteSpace(targetRole) ? incoming.TargetRole : targetRole,
                RelatedQuoteId = string.IsNullOrWhiteSpace(incoming.RelatedQuoteId) ? null : incoming.RelatedQuoteId,
                IsRead = false,
                CreatedAt = nowUtc,
                PrefillUrl = string.IsNullOrWhiteSpace(incoming.PrefillUrl) ? null : incoming.PrefillUrl.Trim()
            };
        }

        /// <summary>DTO nhẹ gửi về client.</summary>
        private object ToDto(Notification n) => new
        {
            id = n.Id,
            title = n.Title,
            message = n.Message,
            targetRole = n.TargetRole,
            relatedQuoteId = n.RelatedQuoteId,
            isRead = n.IsRead,
            createdAt = n.CreatedAt,
            prefillUrl = n.PrefillUrl
        };
    }
}
