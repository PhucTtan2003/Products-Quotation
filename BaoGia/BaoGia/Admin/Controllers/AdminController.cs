// Controllers/AdminController.cs
using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using BCryptNet = BCrypt.Net.BCrypt;
using BaoGia.Authorization.DTOs;
using BaoGia.Authorization.Models;

namespace BaoGia.Admin.Controllers
{
    [Authorize(Roles = "Admin")]
    #region AdminController
    public class AdminController : Controller
    {
        private readonly IMongoCollection<AccountModel> _accounts;
        private readonly IMongoCollection<RoleModel> _roles;
        private readonly IMongoCollection<LoginHistory> _loginHistory;

        private const int EMPLOYEE_ROLE_ID = 2;
        
        public AdminController(IMongoDatabase db)
        {
            // 👉 Khớp tên collection thực tế
            _accounts = db.GetCollection<AccountModel>("Account");
            _roles = db.GetCollection<RoleModel>("roles");
            _loginHistory = db.GetCollection<LoginHistory>("LoginHistory");
        }
        #endregion
        // ===== Helpers =====
        #region TimeZoneInfo
        private static TimeZoneInfo VietnamTz()
        {
            // Windows: "SE Asia Standard Time", Linux: "Asia/Ho_Chi_Minh"
            try { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
            catch { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        }
        #endregion

        #region Timezone
        private static (IReadOnlyList<string> labels, IReadOnlyList<int> counts)
            BuildDailyAccessSeries(IReadOnlyCollection<DateTime> utcTimes, int days, TimeZoneInfo tz)
        {
            var todayLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Date;
            var startLocal = todayLocal.AddDays(-(days - 1));

            // Khởi tạo 0 cho đủ ngày
            var map = new Dictionary<string, int>(days);
            for (int i = 0; i < days; i++)
            {
                var d = startLocal.AddDays(i).ToString("yyyy-MM-dd");
                map[d] = 0;
            }

            // Quy đổi UTC -> local VN rồi đếm
            foreach (var t in utcTimes)
            {
                var localDay = TimeZoneInfo.ConvertTimeFromUtc(t, tz).Date.ToString("yyyy-MM-dd");
                if (map.ContainsKey(localDay)) map[localDay]++;
            }

            var labels = map.Keys.OrderBy(k => k).ToList();
            var counts = labels.Select(k => map[k]).ToList();
            return (labels, counts);
        }
        #endregion

        // ===== Index =====
        #region Index
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            // KPI: tổng tài khoản
            var total = await _accounts.CountDocumentsAsync(FilterDefinition<AccountModel>.Empty);
            ViewBag.AccountCount = total;

            // ===== Chart: thống kê lượt truy cập 7 ngày gần nhất từ LoginHistory =====
            var tz = VietnamTz();
            const int days = 7;

            var todayLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Date;
            var startLocal = todayLocal.AddDays(-(days - 1));
            var startUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal, tz);
            var endUtc = TimeZoneInfo.ConvertTimeToUtc(todayLocal.AddDays(1), tz);

            // Lọc theo khoảng UTC, chỉ lấy field thời gian để giảm payload
            var filter = Builders<LoginHistory>.Filter.Gte(h => h.LoggedInAt, startUtc) &
                         Builders<LoginHistory>.Filter.Lt(h => h.LoggedInAt, endUtc);

            var times = await _loginHistory
                .Find(filter)
                .Project(h => h.LoggedInAt)   // chỉ lấy thời điểm
                .ToListAsync();

            var (labels, counts) = BuildDailyAccessSeries(times, days, tz);

            ViewBag.AccessLabelsJson = JsonSerializer.Serialize(labels);
            ViewBag.AccessCountsJson = JsonSerializer.Serialize(counts);

            return View();
        }
        #endregion

        // ===== Accounts =====
        #region Accounts
        [HttpGet]
        public async Task<IActionResult> Accounts()
        {
            var list = await _accounts.Find(FilterDefinition<AccountModel>.Empty)
                                      .SortBy(a => a.Username)
                                      .ToListAsync();
            return View(list);
        }
        #endregion

        // ===== Create Account =====
        #region Create Account
        [HttpGet]
        public IActionResult CreateAccount() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAccount(CreateAccountDto dto)
        {
            if (!ModelState.IsValid) return View(dto);

            var exists = await _accounts.Find(a => a.Username == dto.Username).AnyAsync();
            if (exists)
            {
                ModelState.AddModelError(nameof(dto.Username), "Username đã tồn tại.");
                return View(dto);
            }

            var account = new AccountModel
            {
                Id = ObjectId.GenerateNewId(),
                Username = dto.Username.Trim(),
                PasswordHash = BCryptNet.HashPassword(dto.Password),
                RoleId = EMPLOYEE_ROLE_ID,
                isActive = dto.IsActive,
                UserId = dto.UserId
            };

            await _accounts.InsertOneAsync(account);
            TempData["Ok"] = "Tạo tài khoản thành công.";
            return RedirectToAction(nameof(Accounts));
        }
        #endregion

        // ===== EditAccount =====
        #region EditAccount
        [HttpGet]
        public async Task<IActionResult> EditAccount(string id)
        {
            if (!ObjectId.TryParse(id, out var oid)) return NotFound();
            var acc = await _accounts.Find(a => a.Id == oid).FirstOrDefaultAsync();
            if (acc == null) return NotFound();

            var vm = new UpdateAccountDto
            {
                Id = acc.Id.ToString(),
                IsActive = acc.isActive,
                UserId = acc.UserId
            };
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAccount(UpdateAccountDto dto)
        {
            if (!ObjectId.TryParse(dto.Id, out var oid)) return BadRequest("Id không hợp lệ.");

            var updates = new List<UpdateDefinition<AccountModel>>
            {
                Builders<AccountModel>.Update
                    .Set(a => a.isActive, dto.IsActive)
                    .Set(a => a.UserId, dto.UserId)
            };

            if (!string.IsNullOrWhiteSpace(dto.NewPassword))
            {
                updates.Add(Builders<AccountModel>.Update
                    .Set(a => a.PasswordHash, BCryptNet.HashPassword(dto.NewPassword)));
            }

            var result = await _accounts.UpdateOneAsync(a => a.Id == oid, Builders<AccountModel>.Update.Combine(updates));
            if (result.MatchedCount == 0) return NotFound();

            TempData["Ok"] = "Cập nhật tài khoản thành công.";
            return RedirectToAction(nameof(Accounts));
        }
        #endregion

        // ===== ToggleAcctive =====
        #region ToggleActive
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(string id)
        {
            if (!ObjectId.TryParse(id, out var oid)) return BadRequest("Id không hợp lệ.");
            var acc = await _accounts.Find(a => a.Id == oid).FirstOrDefaultAsync();
            if (acc == null) return NotFound();

            await _accounts.UpdateOneAsync(a => a.Id == oid,
                Builders<AccountModel>.Update.Set(a => a.isActive, !acc.isActive));

            return RedirectToAction(nameof(Accounts));
        }
        #endregion

        // ===== Delete =====
        #region Delete
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            if (!ObjectId.TryParse(id, out var oid)) return BadRequest("Id không hợp lệ.");
            var result = await _accounts.DeleteOneAsync(a => a.Id == oid);
            if (result.DeletedCount == 0) return NotFound();

            TempData["Ok"] = "Đã xóa tài khoản.";
            return RedirectToAction(nameof(Accounts));
        }
        #endregion

        // =============== LOGIN HISTORY (Admin-only) ===============
        #region LoginHistory
        [HttpGet]
        public async Task<IActionResult> LoginHistory(string? accountId)
        {
            if (string.IsNullOrWhiteSpace(accountId))
            {
                var all = await _loginHistory.Find(FilterDefinition<LoginHistory>.Empty)
                                             .SortByDescending(h => h.LoggedInAt)
                                             .Limit(500)
                                             .ToListAsync();
                return View(all);
            }

            if (!ObjectId.TryParse(accountId, out var oid))
                return BadRequest("accountId không hợp lệ.");

            var acc = await _accounts.Find(a => a.Id == oid).FirstOrDefaultAsync();

            var f1 = Builders<LoginHistory>.Filter.Eq(x => x.AccountId, oid);
            var filter = acc == null
                ? f1
                : Builders<LoginHistory>.Filter.Or(
                      f1,
                      Builders<LoginHistory>.Filter.And(
                          Builders<LoginHistory>.Filter.Eq(x => x.AccountId, ObjectId.Empty),
                          Builders<LoginHistory>.Filter.Eq(x => x.Username, acc.Username)
                      )
                  );

            var list = await _loginHistory.Find(filter)
                                          .SortByDescending(h => h.LoggedInAt)
                                          .Limit(200)
                                          .ToListAsync();

            return View(list);
        }
        #endregion
    }
}
