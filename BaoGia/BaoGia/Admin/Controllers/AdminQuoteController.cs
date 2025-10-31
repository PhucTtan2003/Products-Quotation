// Controllers/AdminQuoteController.cs
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using BaoGia.Quote.Models;
using QuoteModel = BaoGia.Quote.Models.Quote;

namespace BaoGia.Admin.Controllers
{
    // ===== AdminQuoteController =====
    #region AdminQuoteController
    [Authorize(Roles = "Admin")]
    public class AdminQuoteController : Controller
    {
        private readonly IMongoCollection<QuoteModel> _quotes;

        public AdminQuoteController(IMongoDatabase db)
        {
            _quotes = db.GetCollection<QuoteModel>("Quotes");
        }
        #endregion

        // ===== Index =====
        // ===== LIST (with search + paging) =====
        // GET: /AdminQuote/Index?q=&page=1&pageSize=20
        #region Index
        [HttpGet]
        public async Task<IActionResult> Index(string? q, int page = 1, int pageSize = 20)
        {
            if (page <= 0) page = 1;
            if (pageSize <= 0 || pageSize > 200) pageSize = 20;

            var filter = Builders<QuoteModel>.Filter.Empty;

            if (!string.IsNullOrWhiteSpace(q))
            {
                q = q.Trim();

                // Search theo QuoteCode, ReceiverName, SenderName (case-insensitive)
                var f = Builders<QuoteModel>.Filter;
                var regex = new MongoDB.Bson.BsonRegularExpression(q, "i");
                filter = f.Or(
                    f.Regex(x => x.QuoteCode, regex),
                    f.Regex(x => x.ReceiverName, regex),
                    f.Regex(x => x.SenderName, regex)
                );
            }

            // Sort: UpdatedAtUtc desc, fallback CreatedAtUtc desc (tránh dùng IIF/?:)
            var sort = Builders<QuoteModel>.Sort
                .Descending(x => x.UpdatedAtUtc)
                .Descending(x => x.CreatedAtUtc);

            var total = await _quotes.CountDocumentsAsync(filter);
            var items = await _quotes.Find(filter)
                .Sort(sort)
                .Skip((page - 1) * pageSize)
                .Limit(pageSize)
                .ToListAsync();

            ViewBag.Query = q ?? "";
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = total;

            return View(items);
        }
        #endregion

        // ===== HISTORY=====
        // GET: /AdminQuote/History/{id}
        #region History
        [HttpGet]
        public async Task<IActionResult> History(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var q = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (q == null) return NotFound();

            var hist = (q.History ?? new List<QuoteHistoryEntry>())
                       .OrderByDescending(h => h.At)
                       .ToList();

            ViewBag.Quote = q;
            return View(hist);
        }
        #endregion

        // ===== Optional: tải PDF mới nhất của quote =====
        // GET: /AdminQuote/DownloadLatestPdf/{id}
        #region DownloadLatestPdf
        [HttpGet]
        public async Task<IActionResult> DownloadLatestPdf(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var q = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (q?.Pdf == null) return NotFound("Chưa có PDF gần nhất.");

            return RedirectToAction("Download", "QuoteFiles", new { fileId = q.Pdf.FileId.ToString() });
        }
        #endregion
    }
}
