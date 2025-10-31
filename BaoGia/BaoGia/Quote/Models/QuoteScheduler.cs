using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace BaoGia.Quote.Models
{
    public class QuoteScheduler
    {
        [BsonId, BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        // ===== Thông tin cơ bản =====
        public string Title { get; set; } = "Lịch hẹn báo giá";

        public string? QuoteCode { get; set; }    // 🔹 Mã chứng từ để tự động mở form báo giá


        // Mã khách hàng (nếu hệ thống có CustomerId)
        public string? CustomerId { get; set; }

        // Tên khách hàng (dùng cho hiển thị / SMS)
        public string? CustomerName { get; set; }

        // Liên hệ
        public string? CustomerPhone { get; set; }
        public string? CustomerEmail { get; set; }

        // Mẫu báo giá (Default, Sensitech, STT,...)
        public string? QuoteTemplate { get; set; }

        // Kênh và vị trí hẹn
        public string? MeetingChannel { get; set; }   // Phone | Zalo | Meet | Teams | Trực tiếp
        public string? LocationOrLink { get; set; }   // Địa chỉ hoặc URL
        public string? Note { get; set; }

        // ===== Thời gian =====
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime ScheduledAtUtc { get; set; }

        // Giữ tương thích dữ liệu cũ (nếu có)
        [BsonIgnoreIfDefault]
        public DateTime ScheduledDate { get; set; }

        // Nhắc trước X phút
        public int RemindBeforeMinutes { get; set; } = 30;

        // ===== Người tạo và đối tượng nhắc =====
        public string? CreatedBy { get; set; }
        public string? ForRole { get; set; }      // "Admin" | "Employee" | null = broadcast
        public string? ForUser { get; set; }      // username cụ thể nếu cần

        // ===== Trạng thái xử lý của worker =====
        public bool Executed { get; set; } = false;   // Đã gửi thông báo đến giờ
        public bool Reminded { get; set; } = false;   // Đã gửi thông báo nhắc trước

        // Liên kết đến Quote được tạo (nếu có)
        public string? CreatedQuoteId { get; set; }

        // Thời điểm tạo
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
