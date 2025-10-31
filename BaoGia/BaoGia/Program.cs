using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Infrastructure;          // IActionContextAccessor
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MongoDB.Bson.Serialization.Conventions;
using Rotativa.AspNetCore;                               // Rotativa
using BaoGia.Models;
using BaoGia.Quote.Services;
using BaoGia.Product.Services;
using BaoGia.Authorization.Services;
using BaoGia.Quote.Hubs;                                 // SignalR Hub

var builder = WebApplication.CreateBuilder(args);

// =================== 1) SERVICES ===================
builder.Services.AddControllersWithViews(); // .AddRazorRuntimeCompilation() nếu cần

// MongoDB settings (appsettings.json -> MongoDBSettings)
builder.Services.Configure<MongoDBSettings>(
    builder.Configuration.GetSection("MongoDBSettings"));

// IMongoClient (Singleton)
builder.Services.AddSingleton<IMongoClient>(sp =>
{
    var cfg = sp.GetRequiredService<IOptions<MongoDBSettings>>().Value;
    if (string.IsNullOrWhiteSpace(cfg.ConnectionString))
        throw new InvalidOperationException("MongoDBSettings:ConnectionString chưa cấu hình.");
    return new MongoClient(cfg.ConnectionString);
});

// Mongo conventions: camelCase + ignore extra
var pack = new ConventionPack
{
    new CamelCaseElementNameConvention(),
    new IgnoreExtraElementsConvention(true)
};
ConventionRegistry.Register("SmartTechCamelCase", pack, _ => true);

// IMongoDatabase (Singleton)
builder.Services.AddSingleton<IMongoDatabase>(sp =>
{
    var cfg = sp.GetRequiredService<IOptions<MongoDBSettings>>().Value;
    if (string.IsNullOrWhiteSpace(cfg.DatabaseName))
        throw new InvalidOperationException("MongoDBSettings:DatabaseName chưa cấu hình.");
    var client = sp.GetRequiredService<IMongoClient>();
    return client.GetDatabase(cfg.DatabaseName);
});



// ===== DI các dịch vụ =====
builder.Services.AddScoped<IProductCatalogService, ProductCatalogService>();

// Rotativa cần IActionContextAccessor (Singleton là đủ)
builder.Services.AddSingleton<IActionContextAccessor, ActionContextAccessor>();

// NOTE: Dùng Singleton để có thể được dùng bởi HostedService mà không dính lỗi scope
builder.Services.AddSingleton<IQuoteService, QuoteService>();

builder.Services.AddSingleton<IAccessStatsService, AccessStatsService>();

// ===== (NEW) SignalR + Notification + Scheduler =====
builder.Services.AddSignalR();                                                // Hub realtime
builder.Services.AddSingleton<INotificationService, NotificationService>();  // Lưu + phát noti
builder.Services.AddHostedService<QuoteSchedulerService>();
builder.Services.AddHostedService<ScheduleReminderWorker>();// Worker quét lịch
// ===== Auth =====
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(opt =>
    {
        opt.LoginPath = "/Login/Index";
        opt.LogoutPath = "/Login/Logout";
        opt.AccessDeniedPath = "/Login/AccessDenied";
    });
// =================== 2) BUILD ===================
var app = builder.Build();

// =================== 3) MIDDLEWARE ===================
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection(); // Prod mới ép HTTPS
}
else
{
    // Dev: giữ HTTP cho tiện test nếu muốn
}

app.UseStaticFiles();

// Rotativa: trỏ tới wwwroot/Rotativa (nơi chứa wkhtmltopdf)
RotativaConfiguration.Setup(app.Environment.WebRootPath, "Rotativa");

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// ===== Map SignalR hub (realtime notifications) =====


// Route mặc định → trang đăng nhập
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Login}/{action=Index}/{id?}");
app.MapHub<NotificationHub>("/hubs/notifications");
app.Run();


// =================== Helper model ===================
/*
namespace BaoGia.Models
{
    public class MongoDBSettings
    {
        public string ConnectionString { get; set; } = "";
        public string DatabaseName { get; set; } = "";
    }
}
*/
