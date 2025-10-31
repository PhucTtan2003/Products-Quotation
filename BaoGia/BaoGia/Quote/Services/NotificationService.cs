using BaoGia.Quote.Hubs;
using BaoGia.Quote.Models;
using Microsoft.AspNetCore.SignalR;
using MongoDB.Driver;

namespace BaoGia.Quote.Services
{
    public interface INotificationService
    {
        Task InsertAndBroadcastAsync(Notification n, CancellationToken ct = default);
        Task<List<Notification>> GetTodayAsync(string? role, CancellationToken ct = default);
        Task<List<Notification>> GetByDateAsync(DateTime dateUtc, CancellationToken ct = default); // <- thêm vào interface
    }

    public class NotificationService : INotificationService
    {
        private readonly IMongoCollection<Notification> _col;
        private readonly IHubContext<NotificationHub> _hub;

        public NotificationService(IMongoDatabase db, IHubContext<NotificationHub> hub)
        {
            _col = db.GetCollection<Notification>("Notification");
            _hub = hub;
        }

        public async Task InsertAndBroadcastAsync(Notification n, CancellationToken ct = default)
        {
            await _col.InsertOneAsync(n, cancellationToken: ct);

            // Broadcast realtime qua SignalR
            await _hub.Clients.All.SendAsync("ReceiveNotification", new
            {
                n.Id,
                n.Title,
                n.Message,
                n.RelatedQuoteId,
                CreatedAt = n.CreatedAt
            }, ct);
        }

        public async Task<List<Notification>> GetTodayAsync(string? role, CancellationToken ct = default)
        {
            var start = DateTime.UtcNow.Date;

            var filter = Builders<Notification>.Filter.Gte(x => x.CreatedAt, start);

            if (!string.IsNullOrEmpty(role))
            {
                filter &= Builders<Notification>.Filter.Or(
                    Builders<Notification>.Filter.Eq(x => x.TargetRole, role),
                    Builders<Notification>.Filter.Eq(x => x.TargetRole, null)
                );
            }

            return await _col
                .Find(filter)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync(ct);
        }

        public async Task<List<Notification>> GetByDateAsync(DateTime dateUtc, CancellationToken ct = default)
        {
            var start = dateUtc.Date;
            var end = start.AddDays(1);

            return await _col
                .Find(x => x.CreatedAt >= start && x.CreatedAt < end)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync(ct);
        }
    }
}
