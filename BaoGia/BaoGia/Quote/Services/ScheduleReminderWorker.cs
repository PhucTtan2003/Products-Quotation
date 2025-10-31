using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using BaoGia.Quote.Hubs;
using BaoGia.Quote.Models;

public class ScheduleReminderWorker : BackgroundService
{
    private readonly ILogger<ScheduleReminderWorker> _log;
    private readonly IMongoCollection<QuoteScheduler> _schedules;
    private readonly IMongoCollection<Notification> _notis;
    private readonly IHubContext<NotificationHub> _hub;

    public ScheduleReminderWorker(
        ILogger<ScheduleReminderWorker> log,
        IMongoDatabase db,
        IHubContext<NotificationHub> hub)
    {
        _log = log;
        _schedules = db.GetCollection<QuoteScheduler>("QuoteScheduler");
        _notis = db.GetCollection<Notification>("Notification");
        _hub = hub;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = DateTime.UtcNow;

                // Lấy job tới giờ (±1 phút)
                var filter = Builders<QuoteScheduler>.Filter.And(
                    Builders<QuoteScheduler>.Filter.Ne(x => x.ScheduledAtUtc, default),
                    Builders<QuoteScheduler>.Filter.Eq(x => x.Reminded, false),
                    Builders<QuoteScheduler>.Filter.Lte(x => x.ScheduledAtUtc, now.AddMinutes(0.5)),
                    Builders<QuoteScheduler>.Filter.Gte(x => x.ScheduledAtUtc, now.AddMinutes(-1))
                );

                var job = await _schedules.FindOneAndUpdateAsync(
                    filter,
                    Builders<QuoteScheduler>.Update.Set(x => x.Reminded, true),
                    new FindOneAndUpdateOptions<QuoteScheduler> { ReturnDocument = ReturnDocument.Before },
                    stoppingToken
                );

                if (job != null)
                {
                    var target = !string.IsNullOrWhiteSpace(job.ForUser)
                        ? $"user:{NormalizeUser(job.ForUser)}"
                        : (!string.IsNullOrWhiteSpace(job.ForRole) ? job.ForRole : "Admin");

                    var n = new Notification
                    {
                        Id = ObjectId.GenerateNewId().ToString(),
                        Title = job.Executed ? "📄 Báo giá tự động đã được tạo" : "⏰ Đến giờ tạo báo giá",
                        Message = $"{job.Title}\nKhách: {(string.IsNullOrWhiteSpace(job.CustomerName) ? job.CustomerId : job.CustomerName)}\nGiờ hẹn: {job.ScheduledAtUtc:HH:mm dd/MM/yyyy}",
                        TargetRole = target,
                        RelatedQuoteId = null,
                        IsRead = false,
                        CreatedAt = now,
                        PrefillUrl = BuildPrefillUrl(job)
                    };

                    await _notis.InsertOneAsync(n, cancellationToken: stoppingToken);
                    await _hub.Clients.Group(target).SendAsync("ReceiveNotification", ToDto(n), stoppingToken);
                    _log.LogInformation($"✅ Reminder sent to {target}");
                }
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "ScheduleReminderWorker error");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private static string NormalizeUser(string? u)
        => string.IsNullOrWhiteSpace(u) ? "unknown" : u.Trim().ToLowerInvariant();

    private static object ToDto(Notification n) => new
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

    private static string BuildPrefillUrl(QuoteScheduler j)
    {
        var isSensitech = string.Equals(j.QuoteTemplate, "Sensitech", StringComparison.OrdinalIgnoreCase);
        var basePath = isSensitech ? "/Quote/CreateSensitech" : "/Quote/Create";
        var qs = System.Web.HttpUtility.ParseQueryString(string.Empty);

        void Add(string k, string? v) { if (!string.IsNullOrWhiteSpace(v)) qs[k] = v; }
        Add("code", j.QuoteCode);
        Add("to", j.CustomerName);
        Add("phone", j.CustomerPhone);
        Add("email", j.CustomerEmail);
        Add("note", j.Note);

        return qs.Count == 0 ? basePath : $"{basePath}?{qs}";
    }
}
