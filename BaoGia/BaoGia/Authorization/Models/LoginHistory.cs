using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace BaoGia.Authorization.Models
{
    #region LoginHistory
    public class LoginHistory
    {
        [BsonId] public ObjectId Id { get; set; }
        [BsonElement("accountId")] public ObjectId AccountId { get; set; }
        [BsonElement("username")] public string Username { get; set; } = default!;
        [BsonElement("loggedInAt")] public DateTime LoggedInAt { get; set; }
        [BsonElement("ip")] public string? Ip { get; set; }
        [BsonElement("success")] public bool Success { get; set; }
        [BsonElement("userAgent")] public string? UserAgent { get; set; }
        public string? Reason { get; set; }
    }
    #endregion
}
