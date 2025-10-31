using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace BaoGia.Product.Models
{
    #region SpecItem
    public class SpecItem
    {
        [Required, StringLength(80)]
        public string Key { get; set; } = default!;     // ví dụ: "ipRating", "channels", "logInterval"

        [StringLength(256)]
        public string? Value { get; set; }              // "IP67", "30s", "±0.3°C"

        // Nếu cần lọc theo khoảng/so sánh số (ví dụ -90…+40)
        public double? NumericValue { get; set; }       // ví dụ: 2 (channels), 30 (seconds)
        public string? Unit { get; set; }               // "°C", "s", "%", "mAh"
    }
    #endregion

    #region ProductCatalog
    public class ProductCatalog
    {
        [BsonId, BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        [Required, StringLength(150)]
        public string Name { get; set; } = default!;

        [Required, StringLength(60)]
        public string Model { get; set; } = default!;

        [Required, StringLength(60)]
        public string? Brand { get; set; } = "LogTag";

        [StringLength(100)]
        public string? Category { get; set; } = "Temperature Logger";

        public string? Description { get; set; }

        // 🔹 Phần specs dạng danh sách attribute–value
        [BsonElement("specifications")]
        public List<SpecItem>? Specifications { get; set; } = new();

        public decimal? Price { get; set; }
        public string? Currency { get; set; } = "VND";
        public int? WarrantyMonths { get; set; } = 12;
        public int? LeadTimeDays { get; set; } = 7;
        public string? Origin { get; set; } = "New Zealand";
        public string? Status { get; set; } = "Available";

        [BsonElement("images")]
        public string?[] Images { get; set; } = Array.Empty<string>();

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        [BsonIgnore] public string? ImageUrls { get; set; } // nếu bạn dùng input chuỗi ảnh
    }
    #endregion
}
