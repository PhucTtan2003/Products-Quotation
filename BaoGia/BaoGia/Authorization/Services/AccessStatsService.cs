using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BaoGia.Authorization.Services
{
    #region AccessStatsService
    public sealed class AccessStatsService : IAccessStatsService
    {
        private readonly IMongoCollection<BsonDocument> _loginHistory;

        public AccessStatsService(IMongoClient client, IConfiguration cfg)
        {
            var db = client.GetDatabase(cfg["MongoDb:DatabaseName"] ?? "BaoGiaDb");
            _loginHistory = db.GetCollection<BsonDocument>("LoginHistory");
        }
        #endregion

        #region GetDailyCountAsync
        public async Task<IReadOnlyList<DailyCount>> GetDailyCountsAsync(int days)
        {
            if (days <= 0 || days > 60) days = 7;

            // Tạo field "at" = coalesce thời điểm đăng nhập
            var addFields = new BsonDocument("$addFields", new BsonDocument
            {
                { "at", new BsonDocument("$ifNull", new BsonArray {
                    "$loggedAt",
                    new BsonDocument("$ifNull", new BsonArray { "$loggedInAt", "$loggededAt" })
                })}
            });

            // Lọc trong khoảng N ngày gần nhất (tính theo giờ VN) bằng cách so sánh theo UTC,
            // nhưng nhóm theo ngày với timezone Asia/Ho_Chi_Minh
            // Để đơn giản, chỉ lọc các bản ghi có "at" khác null và trong ~60 ngày.
            var daysBack = days + 1;
            var match = new BsonDocument("$match", new BsonDocument
            {
                { "at", new BsonDocument("$gte", DateTime.UtcNow.AddDays(-daysBack)) }
            });

            var group = new BsonDocument("$group", new BsonDocument
            {
                { "_id", new BsonDocument("$dateToString", new BsonDocument
                    {
                        { "format", "%Y-%m-%d" },
                        { "date", "$at" },
                        { "timezone", "Asia/Ho_Chi_Minh" }
                    })
                },
                { "count", new BsonDocument("$sum", 1) }
            });

            var sort = new BsonDocument("$sort", new BsonDocument("_id", 1));

            var pipeline = new[] { addFields, match, group, sort };
            var docs = await _loginHistory.Aggregate<BsonDocument>(pipeline).ToListAsync();

            // Đảm bảo đủ ngày liên tục (nếu ngày nào không có log thì điền 0)
            var tz = TimeZoneInfo.FindSystemTimeZoneById(
#if WINDOWS
                "SE Asia Standard Time"
#else
                "Asia/Ho_Chi_Minh"
#endif
            );
            var todayLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Date;
            var firstDay = todayLocal.AddDays(-(days - 1));

            var map = docs.ToDictionary(
                d => d["_id"].AsString,
                d => d["count"].ToInt32()
            );

            var list = new List<DailyCount>(days);
            for (int i = 0; i < days; i++)
            {
                var day = firstDay.AddDays(i).ToString("yyyy-MM-dd");
                list.Add(new DailyCount(day, map.TryGetValue(day, out var c) ? c : 0));
            }
            return list;
        }
        #endregion
    }
}
