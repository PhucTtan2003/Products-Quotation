using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using MongoDB.Bson;
using MongoDB.Driver;
using BaoGia.Quote.Models;
using BaoGia.Quote.Hubs;

namespace BaoGia.Quote.Controllers
{
    [Route("QuoteScheduler")]
    public class QuoteSchedulerController : Controller
    {
        private readonly IMongoDatabase _db;
        private readonly IMongoCollection<QuoteScheduler> _schedules;
        private readonly IMongoCollection<Notification> _notis;
        private readonly IHubContext<NotificationHub> _hub;
        private readonly ILogger<QuoteSchedulerController> _log;

        public QuoteSchedulerController(IMongoDatabase db,
                                        IHubContext<NotificationHub> hub,
                                        ILogger<QuoteSchedulerController> log)
        {
            _db = db;
            _schedules = db.GetCollection<QuoteScheduler>("QuoteScheduler");
            _notis = db.GetCollection<Notification>("Notification");
            _hub = hub;
            _log = log;
        }

        // ===== Helpers =====
        private string GetUserName() =>
            User?.FindFirst(ClaimTypes.Name)?.Value
            ?? User?.Identity?.Name
            ?? User?.FindFirst(ClaimTypes.Email)?.Value
            ?? "unknown";

        private string GetRole() =>
            User?.FindFirst(ClaimTypes.Role)?.Value ?? "Employee";

        private static DateTime ToUtc(DateTime dt)
        {
            if (dt == default) return dt;
            if (dt.Kind == DateTimeKind.Utc) return dt;
            if (dt.Kind == DateTimeKind.Local) return dt.ToUniversalTime();
            return DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime();
        }

        private IMongoCollection<BsonDocument> GetAccountCollection()
        {
            var names = _db.ListCollectionNames().ToList();
            var name = names.Contains("Account") ? "Account"
                      : names.Contains("Accounts") ? "Accounts"
                      : "Account";
            return _db.GetCollection<BsonDocument>(name);
        }

        private async Task<List<string>> LoadEmployeeUsernamesAsync()
        {
            var acc = GetAccountCollection();
            var f = Builders<BsonDocument>.Filter;

            var filter = f.Eq("roleId", 2);
            var hasIsActive = await acc.CountDocumentsAsync(f.Exists("isActive")) > 0;
            if (hasIsActive) filter = f.And(filter, f.Eq("isActive", true));

            var proj = Builders<BsonDocument>.Projection
                .Include("username").Include("UserName").Include("Username").Include("Email")
                .Exclude("_id");

            var docs = await acc.Find(filter).Project(proj).ToListAsync();

            return docs.Select(d =>
                    (d.Contains("username") ? d["username"].AsString : null) ??
                    (d.Contains("UserName") ? d["UserName"].AsString : null) ??
                    (d.Contains("Username") ? d["Username"].AsString : null) ??
                    (d.Contains("Email") ? d["Email"].AsString : null) ?? ""
                )
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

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

        // =========================================================
        // ===============  LIST VIEWS  ============================
        // =========================================================

        // Admin: xem tất cả
        [HttpGet("Index")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Index(int page = 1, int pageSize = 100)
        {
            page = page < 1 ? 1 : page;
            pageSize = (pageSize <= 0 || pageSize > 500) ? 100 : pageSize;

            var find = _schedules.Find(FilterDefinition<QuoteScheduler>.Empty);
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

        // Employee: xem của chính mình (nếu muốn có trang riêng)
        [HttpGet("My")]
        [Authorize(Roles = "Employee,Admin")]
        public async Task<IActionResult> My(int take = 100)
        {
            take = (take <= 0 || take > 500) ? 100 : take;
            var me = GetUserName();
            var items = await _schedules.Find(x => x.CreatedBy == me)
                                        .SortByDescending(x => x.ScheduledAtUtc)
                                        .Limit(take)
                                        .ToListAsync();
            return View(items);
        }

        // =========================================================
        // ===============  EMPLOYEE CREATE  =======================
        // =========================================================

        // GET: /QuoteScheduler/Create  (nhân viên tự tạo cho mình)
        [HttpGet("Create")]
        [Authorize(Roles = "Employee,Admin")]
        public IActionResult Create()
        {
            return View(new QuoteScheduler
            {
                Title = "Lịch hẹn báo giá",
                ScheduledAtUtc = DateTime.UtcNow.AddHours(1),
                RemindBeforeMinutes = 30,
                MeetingChannel = "Phone",
                ForRole = null,          // broadcast all (hoặc để null)
                ForUser = null           // tự tạo cho mình -> không cần ForUser
            });
        }

        // POST: /QuoteScheduler/Create
        [HttpPost("Create")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Employee,Admin")]
        public async Task<IActionResult> CreatePost(QuoteScheduler job)
        {
            job.ScheduledAtUtc = ToUtc(job.ScheduledAtUtc != default ? job.ScheduledAtUtc : job.ScheduledDate);
            if (job.ScheduledAtUtc == default)
                ModelState.AddModelError(nameof(job.ScheduledAtUtc), "Vui lòng chọn thời gian.");
            if (!ModelState.IsValid) return View("Create", job);

            job.Id = ObjectId.GenerateNewId().ToString();
            job.CreatedAt = DateTime.UtcNow;
            job.CreatedBy = GetUserName();
            job.Executed = false;
            job.Reminded = false;

            await _schedules.InsertOneAsync(job);

            // thông báo: nếu ForRole trống -> broadcast (All), ngược lại push group role
            var noti = new Notification
            {
                Id = ObjectId.GenerateNewId().ToString(),
                Title = "Đã tạo lịch hẹn báo giá",
                Message =
                    $"{job.Title} – {(string.IsNullOrWhiteSpace(job.CustomerName) ? job.CustomerId : job.CustomerName)}\n" +
                    $"Thời gian: {job.ScheduledAtUtc:yyyy-MM-dd HH:mm} UTC\n" +
                    $"Kênh: {job.MeetingChannel} {job.LocationOrLink}",
                TargetRole = string.IsNullOrWhiteSpace(job.ForRole) ? null : job.ForRole,
                RelatedQuoteId = null,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };
            await _notis.InsertOneAsync(noti);

            if (noti.TargetRole == null)
                await _hub.Clients.Group("All").SendAsync("ReceiveNotification", ToDto(noti));
            else
                await _hub.Clients.Group(noti.TargetRole).SendAsync("ReceiveNotification", ToDto(noti));

            TempData["Ok"] = "Đã tạo lịch hẹn thành công.";
            return RedirectToAction("My");
        }

        // =========================================================
        // ===============  ADMIN CREATE for EMPLOYEE  =============
        // =========================================================

        // GET: /QuoteScheduler/AdminCreate  (Admin giao lịch cho nhân viên)
        [HttpGet("AdminCreate")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AdminCreate()
        {
            ViewBag.EmployeeUsernames = await LoadEmployeeUsernamesAsync();
            if ((ViewBag.EmployeeUsernames as List<string>)?.Count == 0)
                TempData["Err"] = "Không tìm thấy tài khoản roleId=2 (Employee) trong Account/Accounts.";
            return View(new QuoteScheduler
            {
                Title = "Lịch hẹn báo giá",
                ScheduledAtUtc = DateTime.UtcNow.AddHours(1),
                RemindBeforeMinutes = 30,
                MeetingChannel = "Phone",
                ForRole = "Employee"
            });
        }

        // POST: /QuoteScheduler/AdminCreate
        [HttpPost("AdminCreate")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AdminCreatePost(QuoteScheduler job)
        {
            job.ScheduledAtUtc = ToUtc(job.ScheduledAtUtc != default ? job.ScheduledAtUtc : job.ScheduledDate);
            if (job.ScheduledAtUtc == default)
                ModelState.AddModelError(nameof(job.ScheduledAtUtc), "Vui lòng chọn thời gian.");
            if (string.IsNullOrWhiteSpace(job.ForUser))
                ModelState.AddModelError(nameof(job.ForUser), "Chọn nhân viên được giao.");

            if (!ModelState.IsValid)
            {
                ViewBag.EmployeeUsernames = await LoadEmployeeUsernamesAsync();
                return View("AdminCreate", job);
            }

            job.Id = ObjectId.GenerateNewId().ToString();
            job.CreatedAt = DateTime.UtcNow;
            job.CreatedBy = GetUserName();     // admin
            job.Executed = false;
            job.Reminded = false;
            job.ForRole = string.IsNullOrWhiteSpace(job.ForRole) ? "Employee" : job.ForRole;

            await _schedules.InsertOneAsync(job);

            var noti = new Notification
            {
                Id = ObjectId.GenerateNewId().ToString(),
                Title = "Lịch hẹn báo giá mới",
                Message =
                    $"{job.Title} – {(string.IsNullOrWhiteSpace(job.CustomerName) ? job.CustomerId : job.CustomerName)}\n" +
                    $"Thời gian: {job.ScheduledAtUtc:yyyy-MM-dd HH:mm} UTC\n" +
                    $"Kênh: {job.MeetingChannel} {job.LocationOrLink}\n" +
                    $"Giao cho: {job.ForUser}",
                TargetRole = job.ForRole, // "Employee"
                RelatedQuoteId = null,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };
            await _notis.InsertOneAsync(noti);

            // ping trực tiếp nhân viên + group role
            await _hub.Clients.Group($"user:{job.ForUser}").SendAsync("ReceiveNotification", ToDto(noti));
            await _hub.Clients.Group(job.ForRole).SendAsync("ReceiveNotification", ToDto(noti));

            TempData["Ok"] = "Đã tạo lịch hẹn cho nhân viên.";
            return RedirectToAction("Index");
        }

        // ====== Delete/Details (tuỳ chọn, giữ nguyên route) ======
        [HttpGet("Details")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var item = await _schedules.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (item == null) return NotFound();
            return View(item);
        }

        [HttpGet("Delete")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var item = await _schedules.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (item == null) return NotFound();
            return View(item);
        }

        [HttpPost("Delete"), ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            await _schedules.DeleteOneAsync(x => x.Id == id);
            TempData["Ok"] = "Đã xóa lịch hẹn.";
            return RedirectToAction("Index");
        }
    }
}
