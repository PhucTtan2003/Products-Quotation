using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace BaoGia.Quote.Models
{
    public class Notification
    {
        [BsonId, BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string Title { get; set; } = default!;
        public string Message { get; set; } = default!;
        public string? TargetRole { get; set; }      // "Admin" / "Employee" / null = broadcast
        public string? RelatedQuoteId { get; set; }  // link tới draft
        public bool IsRead { get; set; } = false;

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? PrefillUrl { get; set; }
    }
}
