using System.Collections.Generic;
using System.Threading.Tasks;
using BaoGia.Quote.Models;
using Rotativa.AspNetCore;
using QuoteModel = BaoGia.Quote.Models.Quote;

namespace BaoGia.Quote.Services
{
    #region IQuoteService
    public interface IQuoteService
    {
        /// <summary>
        /// Render ViewAsPdf -> lưu vào GridFS -> trả lại thông tin file PDF đã lưu.
        /// Đồng thời KHÔNG tự động ghi lịch sử, để controller chủ động AppendHistoryAsync().
        /// </summary>
        Task<PdfFileInfo> RenderAndStorePdfAsync(QuoteModel quote, ViewAsPdf pdfView);

        /// <summary>
        /// Ghi một entry lịch sử cho Quote; có thể đính kèm PdfSnapshot (nếu vừa export).
        /// Nếu setRevision != null, update Revision của Quote = setRevision.
        /// Nếu pdfInfo != null, update Quote.Pdf, LastExportedBy/LastExportedAtUtc.
        /// </summary>
        Task AppendHistoryAsync(string id, QuoteHistoryEntry entry, int? setRevision = null, PdfFileInfo? pdfInfo = null);

        /// <summary>
        /// Lấy lịch sử (đã sắp xếp mới nhất trước) của một Quote theo Id.
        /// </summary>
        Task<IReadOnlyList<QuoteHistoryEntry>> GetHistoryAsync(string quoteId);

        /// <summary>
        /// Tạo báo giá draft rỗng (bản nháp) cho khách hàng, gắn template nếu có.
        /// Trả về Id của Quote mới tạo.
        /// </summary>
        Task<string> CreateDraftAsync(string customerId, string? quoteTemplate);

    }
    #endregion
}
