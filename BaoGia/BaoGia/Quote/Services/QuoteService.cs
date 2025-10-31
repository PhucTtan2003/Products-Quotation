using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BaoGia.Quote.Models;
using Microsoft.AspNetCore.Mvc.Infrastructure;          // IActionContextAccessor
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;
using Rotativa.AspNetCore;
using QuoteModel = BaoGia.Quote.Models.Quote;

namespace BaoGia.Quote.Services
{
    #region QuoteService
    public class QuoteService : IQuoteService
    {
        private readonly IMongoDatabase _db;
        private readonly IGridFSBucket _bucket;
        private readonly IMongoCollection<QuoteModel> _quotes;
        private readonly IActionContextAccessor _actionCtx;   // để BuildFile với Rotativa

        public QuoteService(IMongoDatabase db, IActionContextAccessor actionCtx)
        {
            _db = db;
            _actionCtx = actionCtx;
            _bucket = new GridFSBucket(db, new GridFSBucketOptions { BucketName = "quote_pdfs" });
            _quotes = db.GetCollection<QuoteModel>("Quotes");
        }

        // ================= Render & Store PDF =================
        public async Task<PdfFileInfo> RenderAndStorePdfAsync(QuoteModel quote, ViewAsPdf pdfView)
        {
            if (quote == null) throw new ArgumentNullException(nameof(quote));
            if (pdfView == null) throw new ArgumentNullException(nameof(pdfView));

            // ⚠️ Rotativa cần ActionContext; lấy từ IActionContextAccessor
            if (_actionCtx?.ActionContext == null)
                throw new InvalidOperationException("ActionContext is not available. Ensure IActionContextAccessor is registered and called within an HTTP request pipeline.");

            // 1️⃣ Render PDF bytes
            var bytes = await pdfView.BuildFile(_actionCtx.ActionContext);

            // 2️⃣ Upload GridFS (kèm metadata)
            var safeCode = string.IsNullOrWhiteSpace(quote.QuoteCode) ? quote.Id ?? "Quote" : quote.QuoteCode.Trim();
            var nowUtc = DateTime.UtcNow;
            var fileName = string.IsNullOrWhiteSpace(pdfView.FileName)
                ? $"Quote_{safeCode}_r{quote.Revision}_{nowUtc:yyyyMMddHHmmss}.pdf"
                : pdfView.FileName;

            using var ms = new MemoryStream(bytes);

            var uploadOptions = new GridFSUploadOptions
            {
                Metadata = new BsonDocument
                {
                    { "quoteId", quote.Id ?? string.Empty },
                    { "quoteCode", quote.QuoteCode ?? string.Empty },
                    { "revision", quote.Revision },
                    { "storedAtUtc", nowUtc },
                    { "contentType", "application/pdf" }
                }
            };

            var fileId = await _bucket.UploadFromStreamAsync(fileName, ms, uploadOptions);

            // 3️⃣ Trả metadata
            return new PdfFileInfo
            {
                FileId = fileId,
                FileName = fileName,
                Length = bytes.LongLength,
                StoredAt = nowUtc,
                Revision = quote.Revision
            };
        }

        // ================= Append History =================
        public async Task AppendHistoryAsync(string id, QuoteHistoryEntry entry, int? setRevision = null, PdfFileInfo? pdfInfo = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Quote id is required.", nameof(id));

            entry ??= new QuoteHistoryEntry();
            if (entry.At == default) entry.At = DateTime.UtcNow;
            if (string.IsNullOrWhiteSpace(entry.By)) entry.By = "system";
            if (string.IsNullOrWhiteSpace(entry.Summary)) entry.Summary = "Updated";

            var updates = new List<UpdateDefinition<QuoteModel>>
            {
                Builders<QuoteModel>.Update.Set(q => q.UpdatedAtUtc, DateTime.UtcNow),
                Builders<QuoteModel>.Update.Push(q => q.History, entry)
            };

            if (setRevision.HasValue)
                updates.Add(Builders<QuoteModel>.Update.Set(q => q.Revision, setRevision.Value));

            if (pdfInfo != null)
            {
                entry.PdfSnapshot = pdfInfo;

                if (string.IsNullOrWhiteSpace(entry.LastExportedBy))
                    entry.LastExportedBy = entry.By;
                if (!entry.LastExportedAtUtc.HasValue || entry.LastExportedAtUtc == default)
                    entry.LastExportedAtUtc = entry.At;

                updates.AddRange(new[]
                {
                    Builders<QuoteModel>.Update.Set(q => q.Pdf, pdfInfo),
                    Builders<QuoteModel>.Update.Set(q => q.LastExportedBy, entry.LastExportedBy),
                    Builders<QuoteModel>.Update.Set(q => q.LastExportedAtUtc, entry.LastExportedAtUtc)
                });
            }

            var update = Builders<QuoteModel>.Update.Combine(updates);
            var result = await _quotes.UpdateOneAsync(q => q.Id == id, update);

            if (result.MatchedCount == 0)
                throw new InvalidOperationException($"Quote not found: {id}");
        }

        // ================= Get History =================
        public async Task<IReadOnlyList<QuoteHistoryEntry>> GetHistoryAsync(string quoteId)
        {
            if (string.IsNullOrWhiteSpace(quoteId))
                return Array.Empty<QuoteHistoryEntry>();

            var q = await _quotes.Find(x => x.Id == quoteId).FirstOrDefaultAsync();
            if (q?.History == null || q.History.Count == 0)
                return Array.Empty<QuoteHistoryEntry>();

            // Mới nhất trước
            return q.History.OrderByDescending(h => h.At).ToList();
        }

        // ================= Create Draft (for Scheduler) =================
        public async Task<string> CreateDraftAsync(string customerCode, string? quoteTemplate)
        {
            if (string.IsNullOrWhiteSpace(customerCode))
                throw new ArgumentNullException(nameof(customerCode));

            var now = DateTime.UtcNow;

            // 1️⃣ Tạo bản báo giá nháp tự động
            var draft = new QuoteModel
            {
                Id = ObjectId.GenerateNewId().ToString(),
                QuoteCode = $"AUTO-{now:yyyyMMddHHmmss}",
                CustomerCode = customerCode,          // ✅ dùng đúng theo model của bạn
                CustomerName = "(Auto-scheduled)",    // hoặc set tên khách thật nếu có
                Template = quoteTemplate ?? "Default",
                Status = "Draft",
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Revision = 1,
                History = new List<QuoteHistoryEntry>
                {
                    new QuoteHistoryEntry
                    {
                        At = now,
                        By = "system",
                        Summary = "Auto-created draft quote by scheduler"
                    }
                }
            };

            // 2️⃣ Lưu vào MongoDB
            await _quotes.InsertOneAsync(draft);

            return draft.Id!;
        }
    }
    #endregion
}
