using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using MongoDB.Driver;
using MongoDB.Bson;
using BaoGia.Quote.Models;         // Notification, QuoteScheduler
using BaoGia.Quote.Hubs;           // NotificationHub
using BaoGia.Employee.Models;      // EmployeeHomeVm

namespace BaoGia.Employee.Controllers
{
    [Authorize(Roles = "Employee,Admin")]
    public class EmployeeController : Controller
    {
        private readonly IMongoCollection<QuoteScheduler> _schedules;
        private readonly IMongoCollection<Notification> _notis;
        private readonly IHubContext<NotificationHub> _hub;
        private readonly ILogger<EmployeeController> _log;

        public EmployeeController(IMongoDatabase db,
                                  IHubContext<NotificationHub> hub,
                                  ILogger<EmployeeController> log)
        {
            _schedules = db.GetCollection<QuoteScheduler>("QuoteScheduler");
            _notis = db.GetCollection<Notification>("Notification");
            _hub = hub;
            _log = log;
        }

        // ===== Helpers =====
        private static string NormalizeUser(string? u)
           => string.IsNullOrWhiteSpace(u) ? "unknown" : u.Trim().ToLowerInvariant();

        private string GetUserName()
        {
            var raw = User?.FindFirst(ClaimTypes.Name)?.Value
                      ?? User?.Identity?.Name
                      ?? User?.FindFirst(ClaimTypes.Email)?.Value
                      ?? "unknown";
            return raw;
        }

        private string GetUserRole() =>
            User?.FindFirst(ClaimTypes.Role)?.Value ?? "Employee";

        private bool IsAdmin() =>
            string.Equals(GetUserRole(), "Admin", StringComparison.OrdinalIgnoreCase);

        private static DateTime ToUtcFromLocalOrUnspecified(DateTime dt)
        {
            if (dt == default) return dt;
            if (dt.Kind == DateTimeKind.Utc) return dt;
            if (dt.Kind == DateTimeKind.Local) return dt.ToUniversalTime();
            return DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime();
        }

        private static FilterDefinition<QuoteScheduler> MineFilter(string me)
        {
            var meNorm = NormalizeUser(me);
            var f = Builders<QuoteScheduler>.Filter;
            return f.Or(
                f.Eq(x => x.CreatedBy, me),
                f.Eq(x => x.ForUser, meNorm)
            );
        }

        // =================== VIEWS ===================
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var me = GetUserName();
            var role = GetUserRole();
            var meNorm = NormalizeUser(me);

            var mySchedules = await _schedules.Find(MineFilter(me))
                                              .SortByDescending(x => x.ScheduledAtUtc)
                                              .Limit(30).ToListAsync();

            // CHỈ lấy noti dành cho mình / nhóm mình / broadcast
            var notiFilter = Builders<Notification>.Filter.Or(
                Builders<Notification>.Filter.Eq(n => n.TargetRole, $"user:{meNorm}"),
                Builders<Notification>.Filter.Eq(n => n.TargetRole, role),
                Builders<Notification>.Filter.Eq(n => n.TargetRole, "All")
            );
            var recentNotis = await _notis.Find(notiFilter)
                                          .SortByDescending(n => n.CreatedAt)
                                          .Limit(30).ToListAsync();

            return View(new EmployeeHomeVm
            {
                UserName = me,
                Role = role,
                MySchedules = mySchedules,
                RecentNotifications = recentNotis
            });
        }

        [HttpGet]
        public async Task<IActionResult> MySchedules(int page = 1, int pageSize = 50)
        {
            page = page < 1 ? 1 : page;
            pageSize = (pageSize <= 0 || pageSize > 200) ? 50 : pageSize;

            var me = GetUserName();

            var find = _schedules.Find(MineFilter(me));
            var total = await find.CountDocumentsAsync();

            var items = await find.SortByDescending(x => x.ScheduledAtUtc)
                                  .Skip((page - 1) * pageSize)
                                  .Limit(pageSize)
                                  .ToListAsync();

            ViewBag.Total = total;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;

            return View(items);
        }

        [HttpGet]
        public IActionResult CreateSchedule()
        {
            var me = GetUserName();
            var isAdmin = IsAdmin();

            return View(new QuoteScheduler
            {
                Title = "Lịch hẹn báo giá",
                ScheduledAtUtc = DateTime.UtcNow.AddHours(1),
                RemindBeforeMinutes = 0,
                MeetingChannel = "Phone",
                ForUser = isAdmin ? null : NormalizeUser(me),
                ForRole = isAdmin ? "Employee" : "Admin"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSchedule(QuoteScheduler job)
        {
            var me = GetUserName();
            var isAdmin = IsAdmin();

            if (job == null)
            {
                TempData["Err"] = "Dữ liệu rỗng.";
                return RedirectToAction(nameof(CreateSchedule));
            }

            job.ScheduledAtUtc = ToUtcFromLocalOrUnspecified(
                job.ScheduledAtUtc != default ? job.ScheduledAtUtc : job.ScheduledDate
            );
            if (job.ScheduledAtUtc == default)
            {
                ModelState.AddModelError(nameof(job.ScheduledAtUtc), "Vui lòng chọn thời gian.");
                return View(job);
            }

            // Chuẩn hoá & áp luật
            job.Id = ObjectId.GenerateNewId().ToString();
            job.CreatedAt = DateTime.UtcNow;
            job.CreatedBy = me;
            job.Executed = false;
            job.Reminded = false;

            if (!isAdmin)
            {
                // Employee tự tạo: chỉ cho chính mình, thông báo admin
                job.ForUser = NormalizeUser(me);
                job.ForRole = "Admin";
            }
            else
            {
                // Admin tạo: có thể tạo cho employee, nếu rỗng thì cho chính admin
                job.ForRole ??= "Employee";
                if (string.IsNullOrWhiteSpace(job.ForUser))
                    job.ForUser = NormalizeUser(me);
                else
                    job.ForUser = NormalizeUser(job.ForUser);
            }

            // ĐÍCH DUY NHẤT
            var target = !string.IsNullOrWhiteSpace(job.ForUser)
                ? $"user:{job.ForUser}"
                : (!string.IsNullOrWhiteSpace(job.ForRole) ? job.ForRole : "All");

            var noti = new Notification
            {
                Id = ObjectId.GenerateNewId().ToString(),
                Title = "Đã tạo lịch hẹn báo giá",
                Message =
                    $"{job.Title} – {(string.IsNullOrWhiteSpace(job.CustomerName) ? job.CustomerId : job.CustomerName)}\n" +
                    $"Thời gian: {job.ScheduledAtUtc:yyyy-MM-dd HH:mm} UTC\n" +
                    $"Kênh: {job.MeetingChannel} {job.LocationOrLink}\n" +
                    (string.IsNullOrWhiteSpace(job.ForUser) ? "" : $"Giao cho: {job.ForUser}"),
                TargetRole = target,
                RelatedQuoteId = null,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };

            await _schedules.InsertOneAsync(job);
            await _notis.InsertOneAsync(noti);

            // Gửi realtime đúng đích
            await _hub.Clients.Group(target).SendAsync("ReceiveNotification", ToDto(noti));

            TempData["Ok"] = "Đã tạo lịch hẹn thành công.";
            return RedirectToAction(nameof(Index));
        }

        // =================== JSON APIs ===================
        [HttpGet("Employee/api/schedules")]
        public async Task<IActionResult> ApiMySchedules(int take = 100)
        {
            take = (take <= 0 || take > 500) ? 100 : take;
            var me = GetUserName();

            var list = await _schedules.Find(MineFilter(me))
                                       .SortByDescending(x => x.ScheduledAtUtc)
                                       .Limit(take)
                                       .ToListAsync();
            return Ok(list);
        }

        [HttpGet("Employee/api/notifications")]
        public async Task<IActionResult> ApiNotifications(int take = 100)
        {
            take = (take <= 0 || take > 500) ? 100 : take;
            var me = GetUserName();
            var role = GetUserRole();
            var meNorm = NormalizeUser(me);

            var filter = Builders<Notification>.Filter.Or(
                Builders<Notification>.Filter.Eq(n => n.TargetRole, $"user:{meNorm}"),
                Builders<Notification>.Filter.Eq(n => n.TargetRole, role),
                Builders<Notification>.Filter.Eq(n => n.TargetRole, "All")
            );

            var list = await _notis.Find(filter)
                                   .SortByDescending(n => n.CreatedAt)
                                   .Limit(take)
                                   .ToListAsync();

            return Ok(list);
        }

        // =================== Private ===================
        private static object ToDto(Notification n) => new
        {
            id = n.Id,
            title = n.Title,
            message = n.Message,
            targetRole = n.TargetRole,
            relatedQuoteId = n.RelatedQuoteId,
            isRead = n.IsRead,
            createdAt = n.CreatedAt
        };
    }
}
