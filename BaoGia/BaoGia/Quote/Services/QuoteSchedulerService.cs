using BaoGia.Quote.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace BaoGia.Quote.Services
{
    /// <summary>
    /// Service nền quét lịch hẹn (QuoteScheduler) và tự tạo draft Quote khi đến hạn.
    /// Yêu cầu IQuoteService:
    ///   CreateDraftAsync(string customerCode, string? quoteTemplate) -> trả về quoteId
    /// </summary>
    public class QuoteSchedulerService : BackgroundService
    {
        private readonly IMongoCollection<QuoteScheduler> _jobs;
        private readonly IQuoteService _quote;
        private readonly INotificationService _noti;
        private readonly ILogger<QuoteSchedulerService> _log;

        public QuoteSchedulerService(
            IMongoDatabase db,
            IQuoteService quote,
            INotificationService noti,
            ILogger<QuoteSchedulerService> log)
        {
            _jobs = db.GetCollection<QuoteScheduler>("QuoteScheduler");
            _quote = quote;
            _noti = noti;
            _log = log;

            // Tạo index để find nhanh các job đến hạn: executed asc, scheduledAtUtc asc
            try
            {
                var keys = Builders<QuoteScheduler>.IndexKeys
                    .Ascending(x => x.Executed)
                    .Ascending(x => x.ScheduledAtUtc);

                _jobs.Indexes.CreateOne(new CreateIndexModel<QuoteScheduler>(keys));
            }
            catch
            {
                // Bỏ qua nếu index đã tồn tại
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Chu kỳ quét. Khi test có thể giảm 10–30 giây; production 1–5 phút.
            var interval = TimeSpan.FromMinutes(1);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var nowUtc = DateTime.UtcNow;

                    // 1) Chuẩn hoá data cũ: nếu chỉ có ScheduledDate (local) thì convert sang ScheduledAtUtc (UTC)
                    var legacy = await _jobs
                        .Find(x => !x.Executed &&
                                   x.ScheduledAtUtc == default &&
                                   x.ScheduledDate != default)
                        .Limit(50) // tránh xử lý quá nhiều trong 1 vòng
                        .ToListAsync(stoppingToken);

                    foreach (var job in legacy)
                    {
                        try
                        {
                            var local = DateTime.SpecifyKind(job.ScheduledDate, DateTimeKind.Local);
                            var utc = local.ToUniversalTime();

                            var upd = Builders<QuoteScheduler>.Update
                                .Set(x => x.ScheduledAtUtc, utc);

                            await _jobs.UpdateOneAsync(x => x.Id == job.Id, upd, cancellationToken: stoppingToken);
                        }
                        catch (Exception exLegacy)
                        {
                            _log.LogWarning(exLegacy,
                                "Không thể chuẩn hoá ScheduledDate -> ScheduledAtUtc cho job {JobId}", job.Id);
                        }
                    }

                    // 2) Lấy các job chưa chạy và đã đến hạn theo thời điểm (<= nowUtc)
                    var due = await _jobs
                        .Find(x => !x.Executed &&
                                   x.ScheduledAtUtc != default &&
                                   x.ScheduledAtUtc <= nowUtc)
                        .ToListAsync(stoppingToken);

                    foreach (var job in due)
                    {
                        try
                        {
                            // Tạo draft: dùng CustomerId làm customerCode
                            var quoteId = await _quote.CreateDraftAsync(job.CustomerId, job.QuoteTemplate);

                            // Gửi thông báo realtime
                            await _noti.InsertAndBroadcastAsync(new Notification
                            {
                                Title = "Báo giá tự động đã được tạo",
                                Message = $"Đã tạo báo giá cho khách {job.CustomerId} lúc {nowUtc:HH:mm} UTC, ngày {nowUtc:dd/MM/yyyy}.",
                                RelatedQuoteId = quoteId,
                                TargetRole = null // broadcast Admin + Employee
                            }, stoppingToken);

                            // Đánh dấu đã chạy & lưu lại quoteId
                            var upd = Builders<QuoteScheduler>.Update
                                .Set(x => x.Executed, true)
                                .Set(x => x.CreatedQuoteId, quoteId);

                            await _jobs.UpdateOneAsync(x => x.Id == job.Id, upd, cancellationToken: stoppingToken);
                        }
                        catch (Exception exJob)
                        {
                            _log.LogError(exJob, "Lỗi chạy job QuoteScheduler {JobId}", job.Id);
                        }
                    }
                }
                catch (Exception exLoop)
                {
                    _log.LogError(exLoop, "QuoteSchedulerService vòng lặp lỗi");
                }

                try
                {
                    await Task.Delay(interval, stoppingToken);
                }
                catch (TaskCanceledException) { /* ignore khi stop */ }
            }
        }
    }
}
