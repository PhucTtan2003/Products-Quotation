using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using MongoDB.Bson;
using BaoGia.Authorization.Helpers;
using BaoGia.Authorization.Models;

namespace BaoGia.Authorization.Controllers
{
    #region LoginController
    public class LoginController : Controller
    {
        private readonly IMongoCollection<AccountModel> _accounts;
        private readonly IMongoCollection<LoginHistory> _loginHistory;

        public LoginController(IMongoClient client, IConfiguration configuration)
        {
            // DB & collections — giữ nguyên naming như hệ thống của anh
            var database = client.GetDatabase("BaoGiaForm");
            _accounts = database.GetCollection<AccountModel>("Account");
            _loginHistory = database.GetCollection<LoginHistory>("LoginHistory"); // auto-create nếu chưa có
        }
        #endregion

        // ================= Index =================
        #region Index
        [HttpGet]
        public IActionResult Index() => View();
        

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(string username, string password)
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
            var ua = Request.Headers.UserAgent.ToString();

            // TÌM THEO USERNAME (KHÔNG lọc isActive để báo đúng thông điệp)
            var user = await _accounts
                .Find(x => x.Username == username)
                .FirstOrDefaultAsync();

            // 1) Không tìm thấy user
            if (user == null)
            {
                await WriteLoginHistory(null, username, false, ip, ua, "USER_NOT_FOUND");
                ViewBag.Error = "Tên đăng nhập hoặc mật khẩu không đúng!";
                return View();
            }

            // 2) Tài khoản bị khóa
            if (!user.isActive)
            {
                await WriteLoginHistory(user.Id, user.Username, false, ip, ua, "ACCOUNT_INACTIVE");
                ViewBag.Error = "Tài khoản hiện bị khóa, vui lòng liên hệ admin.";
                return View();
            }

            // 3) Sai mật khẩu
            if (!PasswordHasher.Verify(password, user.PasswordHash))
            {
                await WriteLoginHistory(user.Id, user.Username, false, ip, ua, "WRONG_PASSWORD");
                ViewBag.Error = "Tên đăng nhập hoặc mật khẩu không đúng!";
                return View();
            }

            // 4) Đăng nhập thành công → tạo cookie + log success
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Role, user.RoleId == 1 ? "Admin" : "Employee"),
                new Claim("UserId", (user.UserId?.ToString()) ?? string.Empty),
                new Claim("AccountObjectId", user.Id.ToString())
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
                });

            await WriteLoginHistory(user.Id, user.Username, true, ip, ua, null);

            // Điều hướng theo role
            if (user.RoleId == 1) return RedirectToAction("Index", "Admin");
            return RedirectToAction("Index", "Employee");
        }
        #endregion

        // ================= LogOut =================
        #region Logout
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
            var ua = Request.Headers.UserAgent.ToString();

            // Ghi lại một dòng LOGOUT (tham khảo)
            var accIdStr = User?.FindFirst("AccountObjectId")?.Value;
            if (ObjectId.TryParse(accIdStr, out var accId))
            {
                var uname = User?.Identity?.Name ?? string.Empty;
                await WriteLoginHistory(accId, uname, true, ip, ua, "LOGOUT");
            }

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Login");
        }
        #endregion

        // ================= WriteLoginHistory =================
        #region WriteLoginHistory
        private async Task WriteLoginHistory(ObjectId? accountId, string username, bool success, string? ip, string? ua, string? reason)
        {
            var doc = new LoginHistory
            {
                Id = ObjectId.GenerateNewId(),
                AccountId = accountId ?? ObjectId.Empty,
                Username = username ?? string.Empty,
                LoggedInAt = DateTime.UtcNow,
                Ip = ip,
                Success = success,
                UserAgent = ua,
                Reason = reason
            };

            await _loginHistory.InsertOneAsync(doc);
        }
        #endregion  
    }
}