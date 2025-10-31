using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace BaoGia.Quote.Models
{
    // ===== Representative =====
    #region Representative
    /// <summary>
    /// Đại diện công ty (dùng cho dropdown trong Báo giá - Bên A)
    /// </summary>
    [BsonIgnoreExtraElements]
    public class Representative
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        /// <summary>
        /// Họ tên người đại diện
        /// </summary>
        [BsonElement("fullName")]
        public string FullName { get; set; } = string.Empty;

        /// <summary>
        /// Chức vụ hoặc vai trò (tùy chọn)
        /// </summary>
        [BsonElement("title")]
        [BsonIgnoreIfNull]
        public string? Title { get; set; }

        /// <summary>
        /// Số điện thoại (tùy chọn)
        /// </summary>
        [BsonElement("phone")]
        [BsonIgnoreIfNull]
        public string? Phone { get; set; }

        /// <summary>
        /// Email (tùy chọn)
        /// </summary>
        [BsonElement("email")]
        [BsonIgnoreIfNull]
        public string? Email { get; set; }

        /// <summary>
        /// Thứ tự hiển thị trong dropdown
        /// </summary>
        [BsonElement("order")]
        public int Order { get; set; } = 0;

        /// <summary>
        /// Trạng thái hoạt động (để sau này có thể ẩn người đại diện cũ)
        /// </summary>
        [BsonElement("active")]
        public bool Active { get; set; } = true;
    }
    #endregion
}
