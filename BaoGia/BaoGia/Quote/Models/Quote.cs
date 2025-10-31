using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace BaoGia.Quote.Models
{
    // ===== Quote =====
    #region Quote
    [BsonIgnoreExtraElements]
    public class Quote
    {
        // ===== Thời điểm chứng từ (local) =====
        // (THÊM từ đoạn 1)
        [BsonDateTimeOptions(Kind = DateTimeKind.Local)]
        public DateTime QuoteDate { get; set; } = DateTime.Now;

        // ===== Mongo identity =====
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        [Display(Name = "Tên viết tắt công ty")]
        [MaxLength(20)]
        public string? CompanyShortName { get; set; }
        // ===== Thông tin chứng từ =====
        [Required(ErrorMessage = "Vui lòng nhập Mã chứng từ / ID.")]
        [Display(Name = "Mã chứng từ / ID")]
        [MaxLength(30, ErrorMessage = "Mã chứng từ tối đa 30 ký tự.")]
        public string QuoteCode { get; set; } = string.Empty;   // Nhập thủ công

        // ===== Bên giao hàng (Bên A) =====
        [Display(Name = "Tên đơn vị (A)")]
        [MaxLength(200)]
        public string SenderName { get; set; } = string.Empty;

        [Display(Name = "Địa chỉ (A)")]
        [MaxLength(300)]
        public string SenderAddress { get; set; } = string.Empty;

        [Display(Name = "Đại diện (A)")]
        [MaxLength(120)]
        public string SenderRepresentative { get; set; } = string.Empty;

        [Display(Name = "Điện thoại (A)")]
        [MaxLength(50)]
        public string SenderPhone { get; set; } = string.Empty;

        [Display(Name = "CSKH (A)")]
        [MaxLength(100)]
        public string SenderCare { get; set; } = string.Empty;      // CSKH

        [Display(Name = "Hỗ trợ KT/Zalo (A)")]
        [MaxLength(100)]
        public string SenderSupport { get; set; } = string.Empty;   // KT/Zalo

        // ===== Bên nhận hàng (Bên B) =====
        [Display(Name = "Tên đơn vị (B)")]
        [MaxLength(200)]
        public string ReceiverName { get; set; } = string.Empty;

        [Display(Name = "Địa chỉ (B)")]
        [MaxLength(300)]
        public string ReceiverAddress { get; set; } = string.Empty;

        [Display(Name = "Liên hệ (B)")]
        [MaxLength(100)]
        public string ReceiverPhone { get; set; } = string.Empty;

        public string? ReceiverContactPhone { get; set; }
        [DataType(DataType.Text)]
        public string? ReceiverEmail { get; set; }

        // ====== Thông tin bổ sung cho mẫu Sensitech ======
        [MaxLength(50)]
        public string? CustomerCode { get; set; }        // Mã khách hàng hiển thị góc phải "Customer: SAxxxx"

        public string CustomerName { get; set; } = "";

        [MaxLength(50)]
        public string? Currency { get; set; } = "USD";   // Tiền tệ (USD/HKD/VND...)

        [MaxLength(100)]
        public string? PaymentTerms { get; set; } = "T/T Before Shipment";  // Điều khoản thanh toán

        [MaxLength(100)]
        public string? ShipmentTerms { get; set; } = "FCA Hong Kong";       // Điều khoản giao hàng

        [MaxLength(200)]
        public string? DeliveryTerms { get; set; } = "5-7 working days after order is confirmed and payment is received"; // Giao hàng

        // ===== Ghi chú chứng từ =====
        [Display(Name = "Ghi chú")]
        [MaxLength(1000)]
        public string Note { get; set; } = string.Empty;
        [Display(Name = "Kính gửi")]
        [MaxLength(120)]
        public string? ReceiverAttention { get; set; }


        // ===== Danh sách hàng =====
        [Display(Name = "Danh sách sản phẩm")]
        public List<QuoteItem> Items { get; set; } = new();

        // ===== Audit =====
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime CreatedAtUtc { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime UpdatedAtUtc { get; set; }

        // ===== Bảo hành & Hiệu lực =====
        public int WarrantyMonths { get; set; } = 12;          // mặc định 12
        public int ValidityValue { get; set; } = 15;           // mặc định 15
        public string ValidityUnit { get; set; } = "ngày";     // "ngày" | "tuần" | "tháng" | "năm"

        [BsonIgnoreIfNull]
        public int? BonusWarrantyMonths { get; set; }          // GIỮ nguyên từ đoạn 2

        // ===== Kiểm soát phiên bản + PDF + Lịch sử (THÊM từ đoạn 1) =====
        public int Revision { get; set; } = 1;                         // Tăng khi sửa
        public PdfFileInfo? Pdf { get; set; }                          // PDF lưu GridFS (snapshot mới nhất)
        public List<QuoteHistoryEntry> History { get; set; } = new();  // Lịch sử thay đổi

        public string Status { get; set; } = "Draft";    // Trạng thái
        public DateTime? ApprovedAtUtc { get; set; }     // Ngày duyệt (nếu có)
        public string? ApprovedBy { get; set; }          // Người duyệt
        public bool IsLocked { get; set; } = false;      // Khóa sửa khi duyệt
        public string Template { get; set; } = "Default";   // Sensitech / STT / Default...


        public string? LastExportedBy { get; set; }                    // người xuất gần nhất
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime? LastExportedAtUtc { get; set; }               // thời điểm xuất gần nhất (UTC)

        /// <summary>Đảm bảo luôn có tối thiểu 1 dòng hàng để form hiển thị.</summary>
        public void EnsureOneRow()
        {
            Items ??= new List<QuoteItem>();
            if (Items.Count == 0)
                Items.Add(new QuoteItem { Quantity = 1 });
        }

        /// <summary>Tính lại tổng tiền của tất cả dòng.</summary>
        public void RecalcAllTotals()
        {
            if (Items == null) return;
            foreach (var it in Items)
                it.RecalcTotal();
        }

        /// <summary>Chuẩn hoá dữ liệu trước khi lưu (tạo Id nếu thiếu, set audit, tính tiền).</summary>
        public void PrepareForSave()
        {
            EnsureOneRow();

            if (string.IsNullOrWhiteSpace(Id))
                Id = ObjectId.GenerateNewId().ToString();

            // Tính lại server-side để tránh sửa số client-side
            RecalcAllTotals();

            var now = DateTime.UtcNow;
            if (CreatedAtUtc == default) CreatedAtUtc = now;
            UpdatedAtUtc = now;
        }
    }
    #endregion

    // ===== QuoteItem =====
    #region QuoteItem
    [BsonIgnoreExtraElements]
    public class QuoteItem
    {
        [Display(Name = "Mô tả")]
        [MaxLength(300)]
        public string Description { get; set; } = string.Empty;  // Mô tả

        [Display(Name = "Model/Mã hàng")]
        [MaxLength(120)]
        public string Model { get; set; } = string.Empty;        // Mã hàng / Model

        [Display(Name = "IMEI/Serial")]
        [MaxLength(120)]
        public string IMEI { get; set; } = string.Empty;         // IMEI/Serial

        [Display(Name = "Số lượng")]
        [Range(1, int.MaxValue, ErrorMessage = "Số lượng phải >= 1")]
        public int Quantity { get; set; } = 1;                   // Số lượng

        // ====== GIÁ/TRỊ GIÁ ======
        [Display(Name = "Đơn giá")]
        [Range(0, 999999999999.0, ErrorMessage = "Đơn giá không hợp lệ")]
        [BsonRepresentation(BsonType.Decimal128)]               // lưu chính xác tiền tệ
        public decimal UnitPrice { get; set; } = 0m;

        [Display(Name = "Thuế (%)")]
        [Range(0, 100, ErrorMessage = "Thuế phải từ 0 đến 100")]
        public int TaxRate { get; set; } = 0;                    // 0 | 5 | 8 | 10 ...

        // 👉 NEW: Giảm giá theo %
        [Display(Name = "Discount (%)")]
        [Range(typeof(decimal), "0", "100", ErrorMessage = "Discount phải từ 0 đến 100")]
        public decimal DiscountPercent { get; set; } = 0m;

        // (tuỳ chọn) giá trị giảm bằng VND để hiển thị
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal DiscountAmount { get; set; } = 0m;

        [Display(Name = "Thành tiền (đã có thuế)")]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal TotalWithTax { get; set; } = 0m;

        [Display(Name = "Ghi chú sản phẩm")]
        [MaxLength(500)]
        public string? ItemNote { get; set; }
        public string? CatalogDesc { get; set; }// GIỮ nguyên từ đoạn 2

        /// <summary>Tính lại TotalWithTax từ Quantity, UnitPrice, DiscountPercent và TaxRate.</summary>
        public void RecalcTotal()
        {
            var subtotal = UnitPrice * Quantity;

            // giảm giá trước – rồi mới tính thuế
            var discount = decimal.Round(subtotal * (DiscountPercent / 100m), 2, MidpointRounding.AwayFromZero);
            var afterDiscount = subtotal - discount;

            var tax = decimal.Round(afterDiscount * (TaxRate / 100m), 2, MidpointRounding.AwayFromZero);

            DiscountAmount = discount;
            TotalWithTax = afterDiscount + tax;
        }
    }
    #endregion

    // ===== PdfFileInfo =====
    #region PdfFileInfo
    // ====== THÊM từ đoạn 1: thông tin file PDF trong GridFS ======
    public class PdfFileInfo
    {
        public ObjectId FileId { get; set; }             // GridFS FileId
        public string FileName { get; set; } = "";
        public long Length { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime StoredAt { get; set; }

        public int Revision { get; set; }                // Báo giá revision tương ứng
    }
    #endregion

    // ===== QuoteHistoryEntry =====
    // ====== THÊM từ đoạn 1: entry lịch sử ======
    #region QuoteHistoryEntry
    public class QuoteHistoryEntry
    {
        public int Revision { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime At { get; set; }

        public string By { get; set; } = "system";       // Nếu có identity thì ghi user
        public string Summary { get; set; } = "Updated";

        public PdfFileInfo? PdfSnapshot { get; set; }    // snapshot PDF ở thời điểm đó (nếu có)

        // bổ sung thông tin lần export gần nhất tại thời điểm entry
        public string? LastExportedBy { get; set; }
        public DateTime? LastExportedAtUtc { get; set; }
    }
    #endregion
}
