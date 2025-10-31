using Microsoft.AspNetCore.Mvc;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;
using MongoDB.Driver;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Claims;

// ✅ DI services & models
using BaoGia.Quote.Models;
using BaoGia.Quote.Services;
using BaoGia.Product.Services;

// 👉 Alias rõ ràng để không đụng namespace BaoGia.Quote
using QuoteModel = BaoGia.Quote.Models.Quote;

namespace BaoGia.Quote.Controllers
{
    #region QuoteController
    public class QuoteController : Controller
    {
        private readonly IMongoCollection<QuoteModel> _quotes;
        private readonly IMongoCollection<Representative> _representatives;
        private readonly IProductCatalogService _productService;
        private readonly IQuoteService _quoteSvc;

        public QuoteController(
            IMongoDatabase database,
            IProductCatalogService productService,
            IQuoteService quoteSvc)
        {
            _quotes = database.GetCollection<QuoteModel>("Quotes");
            _representatives = database.GetCollection<Representative>("Representatives");
            _productService = productService;
            _quoteSvc = quoteSvc;
        }
        #endregion
        // ========================= FORM BÁO GIÁ =========================
        #region Form Báo Giá
        private string GetCurrentUserName()
        {
            if (User?.Identity?.IsAuthenticated != true) return "anonymous";
            return User.FindFirst(ClaimTypes.Name)?.Value
                ?? User.Identity?.Name
                ?? User.FindFirst("name")?.Value
                ?? User.FindFirst(ClaimTypes.Email)?.Value
                ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? "unknown";
        }

        // ====== GET /Quote/Create  (template optional: ?template=Sensitech) ======
        [HttpGet]
        public async Task<IActionResult> Create(string? template = null)
        {
            // Lấy đại diện đang active
            var filterReps = Builders<Representative>.Filter.Or(
                Builders<Representative>.Filter.Eq(r => r.Active, true),
                Builders<Representative>.Filter.Exists("active", false)
            );

            var reps = await _representatives.Find(filterReps)
                .SortBy(r => r.Order).ThenBy(r => r.FullName)
                .ToListAsync();

            ViewBag.Representatives = reps.Select(r => r.FullName).ToList();

            // Nạp danh sách sản phẩm
            var (items, _) = await _productService.ListAsync(page: 1, pageSize: 500);
            ViewBag.ProductOptions = items.Select(p => new
            {
                id = p.Id,
                name = p.Name,
                model = p.Model,
                brand = p.Brand,
                price = p.Price,
                description = p.Description
            }).ToList();

            var model = new QuoteModel
            {
                SenderName = "CÔNG TY TNHH CÔNG NGHỆ THÔNG MINH",
                SenderAddress = "200/1 Phan Đăng Lưu, Phường 1, Quận Phú Nhuận, TP.HCM",
                SenderPhone = "028 6681 3433",
                SenderCare = "0906 388 488",
                SenderSupport = "0903 099 399",
                ValidityValue = 15,
                ValidityUnit = "ngày",
                WarrantyMonths = 12,
                SenderRepresentative = reps.FirstOrDefault()?.FullName ?? string.Empty,
                QuoteDate = DateTime.Now,
                Items = new List<QuoteItem>
        {
            new QuoteItem {
                Description = "Thiết bị ghi nhiệt độ LogTag",
                Model = "UTREL30-WIFI Dual",
                IMEI = "AA06001264TT",
                Quantity = 1,
                UnitPrice = 0m,
                TaxRate = 0
            }
        }
                // CompanyShortName để trống, người dùng có thể nhập ở form
            };

            ViewBag.Template = (template ?? "").ToLowerInvariant(); // "sensitech" => bật nút In Sensitech
            return View(model);
        }

        // ====== API JSON: /Quote/ProductInfo/{id} ======
        [HttpGet("Quote/ProductInfo/{id}")]
        public async Task<IActionResult> ProductInfo(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var item = await _productService.GetByIdAsync(id);
            if (item == null) return NotFound();

            return Json(new
            {
                id = item.Id,
                name = item.Name,
                brand = item.Brand,
                model = item.Model,
                price = item.Price,
                warrantyMonths = item.WarrantyMonths,
                description = item.Description ?? ""
            });
        }

        // ====== POST /Quote/PrintPreview (không lưu) ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult PrintPreview(QuoteModel model)
        {
            model ??= new QuoteModel();
            model.Items ??= new List<QuoteItem>();
            if (model.Items.Count == 0) model.Items.Add(new QuoteItem());

            if (model.QuoteDate == default) model.QuoteDate = DateTime.Now;
            model.RecalcAllTotals();

            if (string.IsNullOrWhiteSpace(model.QuoteCode))
                model.QuoteCode = "(chưa nhập mã chứng từ)";

            return View("PrintQuote", model);
        }

        // ===== Helpers dùng chung =====
        static string RemoveDiacritics(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            var norm = input.Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(norm.Length);
            foreach (var ch in norm)
            {
                var uc = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
                if (uc != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(ch);
            }
            return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
        }

        // Rút gọn tên đại diện: bỏ họ, chỉ lấy phần tên chính + đệm => “Võ Nhật Trân” -> “NT”
        static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;

            var parts = RemoveDiacritics(name)
                .Trim()
                .ToUpperInvariant()
                .Split(new[] { ' ', '\t', '-', '_', '.', ',' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 0) return string.Empty;

            return parts.Length > 1
                ? string.Concat(parts.Skip(1).Select(p => p[0]))
                : parts[0][0].ToString();
        }

        static string SafeSlug(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            s = RemoveDiacritics(s).Trim();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", "-");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"[^A-Za-z0-9\-\._]", "");
            return s.Length > 120 ? s.Substring(0, 120) : s;
        }

        // Viết tắt tên công ty: bỏ “CÔNG/CTY/TNHH/CP/…” rồi lấy chữ cái đầu => “Công ty TNHH Một Mình Tui” -> “MMT”
        static string CompanyAcronym(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            name = RemoveDiacritics(name).Trim().ToUpperInvariant();

            string[] junk = { "CONG", "TY", "CTY", "TNHH", "CP", "CO", "LTD", "JSC", "JOINT", "STOCK",
                      "COMPANY", "TRADING", "SERVICE", "SERVICES", "LIMITED", "CORP", "TM", "DV", "SX" };

            var words = name
                .Split(new[] { ' ', '\t', '-', '_', '/', '.', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !junk.Contains(w))
                .ToList();

            if (words.Count == 0) return string.Empty;
            return string.Concat(words.Select(w => w[0]));
        }

        // Lấy phần “chính” trong tên KH (bỏ loại hình, giữ chữ cái đầu in hoa)
        static string ExtractMainCustomerName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            name = RemoveDiacritics(name).Trim();

            string[] junk = { "CONG", "TY", "CTY", "TNHH", "CP", "CO", "LTD", "JSC", "JOINT", "STOCK",
                      "COMPANY", "TRADING", "SERVICE", "SERVICES", "LIMITED", "CORP", "TM", "DV", "SX" };

            var parts = name.ToUpperInvariant()
                .Split(new[] { ' ', '\t', '-', '_', '/', '.', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(p => !junk.Contains(p))
                .ToList();

            if (parts.Count == 0) return string.Empty;
            return string.Concat(parts.Select(p => p[0] + p.Substring(1).ToLowerInvariant()));
        }

        // ====== POST /Quote/Print (tạo mới + xuất PDF) ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Print(QuoteModel model)
        {
            // ===== Chuẩn bị dữ liệu cơ bản =====
            model ??= new QuoteModel();
            model.Items ??= new List<QuoteItem>();
            if (model.Items.Count == 0)
                model.Items.Add(new QuoteItem());

            model.QuoteCode = (model.QuoteCode ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(model.QuoteCode))
            {
                TempData["Err"] = "Vui lòng nhập Mã chứng từ / ID trước khi in.";
                return RedirectToAction("Create");
            }

            if (model.QuoteDate == default)
                model.QuoteDate = DateTime.Now;

            model.PrepareForSave(); // EnsureOneRow + RecalcAllTotals + audit (có Id)

            // ===== Lưu MongoDB (nếu trùng thì cảnh báo) =====
            try
            {
                var existed = await _quotes.Find(q => q.QuoteCode == model.QuoteCode).AnyAsync();
                if (existed)
                {
                    TempData["Err"] = $"Mã chứng từ \"{model.QuoteCode}\" đã tồn tại. Vui lòng nhập mã khác.";
                    return RedirectToAction("Create");
                }

                await _quotes.InsertOneAsync(model);
            }
            catch (Exception ex)
            {
                TempData["MongoWarning"] = "Không lưu được dữ liệu vào MongoDB: " + ex.Message;
            }

            // ===== Helpers nhỏ để sanitize nhưng GIỮ dấu cách =====
            static string CleanKeepSpace(string s)
            {
                if (string.IsNullOrWhiteSpace(s)) return string.Empty;
                s = RemoveDiacritics(s).Trim();
                // Chỉ cho phép chữ/số/space/()-_+. và gạch nối
                return System.Text.RegularExpressions.Regex.Replace(s, @"[^A-Za-z0-9 \(\)\-\._\+]", "");
            }

            // ===== Gom dữ liệu để đặt tên file =====
            var quoteCode = SafeSlug(model.QuoteCode);

            // Người báo giá
            var representative = !string.IsNullOrWhiteSpace(model.SenderRepresentative)
                ? model.SenderRepresentative
                : GetCurrentUserName();
            var repShort = Initials(representative);
            if (string.IsNullOrWhiteSpace(repShort))
                repShort = "NA";

            const string smartTech = "SMARTTECH";

            // Khách hàng
            var rawCustomerName = !string.IsNullOrWhiteSpace(model.ReceiverName)
                ? model.ReceiverName
                : model.CustomerName;

            var customerShort = SafeSlug(ExtractMainCustomerName(rawCustomerName));
            if (string.IsNullOrWhiteSpace(customerShort))
                customerShort = SafeSlug(Initials(rawCustomerName));

            // Viết tắt công ty: ưu tiên ô nhập tay (CompanyShortName), nếu trống thì tự sinh
            var companyShortManual = (model.CompanyShortName ?? "").Trim();
            var customerAcr = !string.IsNullOrWhiteSpace(companyShortManual)
                ? SafeSlug(companyShortManual.ToUpperInvariant())
                : SafeSlug(CompanyAcronym(rawCustomerName));
            if (string.IsNullOrWhiteSpace(customerAcr))
                customerAcr = "NA";

            // Tổng số lượng
            var totalQty = model.Items.Sum(i => i.Quantity);

            // Danh sách model distinct
            var models = model.Items
                .Select(i => i.Model)
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(SafeSlug)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Tóm tắt model (tối đa 3)
            var mainModel = models.Count switch
            {
                0 => "NOMODEL",
                1 => models[0],
                2 => string.Join("_", models),
                _ => string.Join("_", models.Take(3)) + "_…"
            };

            // TẤT CẢ mã hàng: nối bằng '+'
            var allItemCodes = models.Count == 0 ? "NOCODE" : string.Join("+", models);

            // Ngày báo giá
            var datePart = (model.QuoteDate == default ? DateTime.Now : model.QuoteDate).ToString("yyyy-MM-dd");

            // ===== Ráp format tên file (có khoảng trắng giữa Qty và Model) =====
            // Block 4: "TenKH (MMT) 2 UTREL30-WIFI-Dual" -> gộp 1 khối để giữ dấu cách
            var segCustomer = $"{customerShort} ({customerAcr})";
            var segQtyModel = $"{totalQty} {mainModel}";
            var block4 = CleanKeepSpace($"{segCustomer} {segQtyModel}");

            const string SEP = "-";
            var parts = new List<string?>
    {
        quoteCode,              // Mã chứng từ
        repShort,               // Người báo giá (viết tắt)
        smartTech,              // SMARTTECH
        block4,                 // "TênKH (MMT) 2 UTREL30-..."
        allItemCodes,           // Tất cả mã hàng
        datePart                // Ngày báo giá
    };

            // Sanitize từng phần (giữ khoảng trắng trong block4), rồi join bằng '-'
            var safeParts = parts
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select((p, i) => i == 3 ? CleanKeepSpace(p!) : SafeSlug(p!)); // chỉ block4 giữ space

            var rawName = string.Join(SEP, safeParts);
            var finalName = (string.IsNullOrWhiteSpace(rawName) ? "BaoGia" : rawName) + ".pdf";

            // ===== Tạo PDF =====
            var pdfView = new ViewAsPdf("PrintQuote", model)
            {
                FileName = finalName,
                PageSize = Size.A4,
                PageMargins = new Margins(10, 10, 12, 10),
                ContentDisposition = ContentDisposition.Attachment,
                CustomSwitches = "--print-media-type --disable-smart-shrinking --dpi 96 --zoom 1.0 --encoding utf-8 --enable-local-file-access"
            };

            // ===== Lưu PDF + ghi lịch sử =====
            var pdfInfo = await _quoteSvc.RenderAndStorePdfAsync(model, pdfView);

            await _quoteSvc.AppendHistoryAsync(
                model.Id!,
                new QuoteHistoryEntry
                {
                    Revision = model.Revision,
                    At = DateTime.UtcNow,
                    By = GetCurrentUserName(),
                    Summary = "Created and exported PDF"
                },
                setRevision: model.Revision,
                pdfInfo: pdfInfo
            );

            return pdfView;
        }

        // ========================= EDIT =========================

        // ====== GET /Quote/Edit/{id} ======
        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var q = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (q == null) return NotFound();

            // dropdown reps
            var filterReps = Builders<Representative>.Filter.Or(
                Builders<Representative>.Filter.Eq(r => r.Active, true),
                Builders<Representative>.Filter.Exists("active", false)
            );
            var reps = await _representatives.Find(filterReps)
                .SortBy(r => r.Order).ThenBy(r => r.FullName)
                .ToListAsync();
            ViewBag.Representatives = reps.Select(r => r.FullName).ToList();

            var (items, _) = await _productService.ListAsync(page: 1, pageSize: 500);
            ViewBag.ProductOptions = items.Select(p => new
            {
                id = p.Id,
                name = p.Name,
                model = p.Model,
                brand = p.Brand,
                price = p.Price
            }).ToList();

            q.EnsureOneRow();
            return View(q);
        }

        // ====== POST /Quote/Edit/{id}  (Lưu KHÔNG xuất PDF) ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, QuoteModel form)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var current = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (current == null) return NotFound();

            current.QuoteDate = form.QuoteDate == default ? DateTime.Now : form.QuoteDate;

            current.QuoteCode = (form.QuoteCode ?? string.Empty).Trim();
            current.SenderName = form.SenderName?.Trim() ?? "";
            current.SenderAddress = form.SenderAddress?.Trim() ?? "";
            current.SenderRepresentative = form.SenderRepresentative?.Trim() ?? "";
            current.SenderPhone = form.SenderPhone?.Trim() ?? "";
            current.SenderCare = form.SenderCare?.Trim() ?? "";
            current.SenderSupport = form.SenderSupport?.Trim() ?? "";

            current.ReceiverAttention = form.ReceiverAttention?.Trim() ?? "";
            current.ReceiverName = form.ReceiverName?.Trim() ?? "";
            current.ReceiverAddress = form.ReceiverAddress?.Trim() ?? "";
            current.ReceiverPhone = form.ReceiverPhone?.Trim() ?? "";
            current.ReceiverContactPhone = form.ReceiverContactPhone?.Trim();
            current.ReceiverEmail = form.ReceiverEmail?.Trim();

            current.Note = form.Note?.Trim() ?? "";

            // NEW: lưu viết tắt công ty nếu form có
            current.CompanyShortName = form.CompanyShortName?.Trim();

            current.ValidityValue = form.ValidityValue;
            current.ValidityUnit = string.IsNullOrWhiteSpace(form.ValidityUnit) ? "ngày" : form.ValidityUnit.Trim();
            current.WarrantyMonths = form.WarrantyMonths;

            current.Items = (form.Items ?? new List<QuoteItem>())
                .Where(i => i != null && (!string.IsNullOrWhiteSpace(i.Description) || !string.IsNullOrWhiteSpace(i.Model)))
                .ToList();

            current.Revision += 1;
            current.PrepareForSave();

            await _quotes.ReplaceOneAsync(q => q.Id == current.Id, current);

            await _quoteSvc.AppendHistoryAsync(
                current.Id!,
                new QuoteHistoryEntry
                {
                    Revision = current.Revision,
                    At = DateTime.UtcNow,
                    By = GetCurrentUserName(),
                    Summary = "Edited quote (no PDF export)"
                },
                setRevision: current.Revision,
                pdfInfo: null
            );

            TempData["Ok"] = "Đã lưu thay đổi.";
            return RedirectToAction(nameof(Edit), new { id = current.Id });
        }

        // ====== POST /Quote/SaveAndExport/{id} (Lưu + Xuất PDF + lưu GridFS) ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAndExport(string id, QuoteModel form)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var current = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (current == null) return NotFound();

            // cập nhật như Edit()
            current.QuoteDate = form.QuoteDate == default ? DateTime.Now : form.QuoteDate;

            current.QuoteCode = (form.QuoteCode ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(current.QuoteCode))
            {
                TempData["Err"] = "Vui lòng nhập Mã chứng từ / ID trước khi xuất PDF.";
                return RedirectToAction(nameof(Edit), new { id });
            }

            current.SenderName = form.SenderName?.Trim() ?? "";
            current.SenderAddress = form.SenderAddress?.Trim() ?? "";
            current.SenderRepresentative = form.SenderRepresentative?.Trim() ?? "";
            current.SenderPhone = form.SenderPhone?.Trim() ?? "";
            current.SenderCare = form.SenderCare?.Trim() ?? "";
            current.SenderSupport = form.SenderSupport?.Trim() ?? "";

            current.ReceiverAttention = form.ReceiverAttention?.Trim();
            current.ReceiverName = form.ReceiverName?.Trim() ?? "";
            current.ReceiverAddress = form.ReceiverAddress?.Trim() ?? "";
            current.ReceiverPhone = form.ReceiverPhone?.Trim() ?? "";
            current.ReceiverContactPhone = form.ReceiverContactPhone?.Trim();
            current.ReceiverEmail = form.ReceiverEmail?.Trim();

            current.Note = form.Note?.Trim() ?? "";

            // NEW: lưu viết tắt công ty nếu form có
            current.CompanyShortName = form.CompanyShortName?.Trim();

            current.ValidityValue = form.ValidityValue;
            current.ValidityUnit = string.IsNullOrWhiteSpace(form.ValidityUnit) ? "ngày" : form.ValidityUnit.Trim();
            current.WarrantyMonths = form.WarrantyMonths;

            current.Items = (form.Items ?? new List<QuoteItem>())
                .Where(i => i != null && (!string.IsNullOrWhiteSpace(i.Description) || !string.IsNullOrWhiteSpace(i.Model)))
                .ToList();

            current.Revision += 1;
            current.PrepareForSave();
            await _quotes.ReplaceOneAsync(q => q.Id == current.Id, current);

            // ===== Đặt tên file PDF theo format mới =====
            var quoteCode = SafeSlug(current.QuoteCode);

            var representative = !string.IsNullOrWhiteSpace(current.SenderRepresentative)
                ? current.SenderRepresentative
                : GetCurrentUserName();
            var repShort = Initials(representative);
            if (string.IsNullOrWhiteSpace(repShort)) repShort = "NA";

            const string smartTech = "SMARTTECH";

            var rawCustomerName = !string.IsNullOrWhiteSpace(current.ReceiverName)
                ? current.ReceiverName
                : current.CustomerName;

            var customerShort = SafeSlug(ExtractMainCustomerName(rawCustomerName));
            if (string.IsNullOrWhiteSpace(customerShort))
                customerShort = SafeSlug(Initials(rawCustomerName));

            var companyShortManual = (current.CompanyShortName ?? "").Trim();
            var customerAcr = !string.IsNullOrWhiteSpace(companyShortManual)
                ? SafeSlug(companyShortManual.ToUpperInvariant())
                : SafeSlug(CompanyAcronym(rawCustomerName));
            if (string.IsNullOrWhiteSpace(customerAcr)) customerAcr = "NA";

            var totalQty = current.Items.Sum(i => i.Quantity);

            var models = current.Items
                .Select(i => i.Model)
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(SafeSlug)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var mainModel = models.Count switch
            {
                0 => "NOMODEL",
                1 => models[0],
                2 => string.Join("_", models),
                _ => string.Join("_", models.Take(3)) + "_…"
            };

            var allItemCodes = models.Count == 0 ? "NOCODE" : string.Join("+", models);

            var datePart = (current.QuoteDate == default ? DateTime.Now : current.QuoteDate).ToString("yyyy-MM-dd");

            const string SEP = "-";
            var fileParts = new List<string?>
    {
        quoteCode,
        repShort,
        smartTech,
        $"{customerShort}_{customerAcr}",
        totalQty.ToString(),
        mainModel,
        allItemCodes,
        datePart
    };

            var rawName = string.Join(SEP, fileParts.Where(p => !string.IsNullOrWhiteSpace(p)));
            var finalName = SafeSlug(rawName) + ".pdf";

            var pdfView = new ViewAsPdf("PrintQuote", current)
            {
                PageSize = Size.A4,
                PageMargins = new Margins(10, 10, 12, 10),
                ContentDisposition = ContentDisposition.Attachment,
                FileName = finalName,
                CustomSwitches = "--print-media-type --disable-smart-shrinking --dpi 96 --zoom 1.0 --encoding utf-8 --enable-local-file-access"
            };

            var pdfInfo = await _quoteSvc.RenderAndStorePdfAsync(current, pdfView);

            await _quoteSvc.AppendHistoryAsync(
                current.Id!,
                new QuoteHistoryEntry
                {
                    Revision = current.Revision,
                    At = DateTime.UtcNow,
                    By = GetCurrentUserName(),
                    Summary = "Edited and exported PDF"
                },
                setRevision: current.Revision,
                pdfInfo: pdfInfo
            );

            return pdfView;
        }

        // ========================= VIEW HISTORY =========================

        [HttpGet]
        public async Task<IActionResult> History(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var q = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (q == null) return NotFound();

            var history = await _quoteSvc.GetHistoryAsync(id);

            ViewBag.Quote = q;
            return View("History", history);
        }

        [HttpGet]
        public async Task<IActionResult> HistoryJson(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var history = await _quoteSvc.GetHistoryAsync(id);
            return Json(history ?? new List<QuoteHistoryEntry>());
        }
        #endregion

        // ========================= FORM BÁO GIÁ SENSITECH =========================
        #region FORM BÁO GIÁ SENSITECH

        [HttpGet]
        public async Task<IActionResult> CreateSensitech()
        {
            // reps
            var filterReps = Builders<Representative>.Filter.Or(
                Builders<Representative>.Filter.Eq(r => r.Active, true),
                Builders<Representative>.Filter.Exists("active", false)
            );

            var reps = await _representatives.Find(filterReps)
                .SortBy(r => r.Order).ThenBy(r => r.FullName)
                .ToListAsync();

            ViewBag.Representatives = reps.Select(r => r.FullName).ToList();

            // products
            var (items, _) = await _productService.ListAsync(page: 1, pageSize: 500);
            ViewBag.ProductOptions = items.Select(p => new
            {
                id = p.Id,
                name = p.Name,
                model = p.Model,
                brand = p.Brand,
                price = p.Price,
                description = p.Description
            }).ToList();

            // 🔧 dùng đúng QuoteModel (tránh new Quote gây đụng độ)
            var model = new QuoteModel
            {
                SenderName = "Carrier Transicold Hong Kong Ltd",
                SenderAddress = "7/F Chung Shun Knitting Centre, Kwai Chung, N.T., Hong Kong",
                SenderPhone = "(852) 2880 0780",
                SenderCare = "(852) 2880 0133",
                SenderSupport = "sensitech@carrier.com",
                ValidityValue = 30,
                ValidityUnit = "days",
                WarrantyMonths = 12,
                SenderRepresentative = reps.FirstOrDefault()?.FullName ?? string.Empty,
                QuoteDate = DateTime.Now,
                Items = new List<QuoteItem>
                {
                    new QuoteItem {
                        Description = "TT Ultra 16K 1.5M FLX PRB SU – Low Temp: –30 °C, High Temp: 70 °C",
                        Model = "TUP01-01",
                        Quantity = 20,
                        UnitPrice = 0m,
                        TaxRate = 0
                    }
                }
            };

            ViewBag.Template = "sensitech";
            return View("CreateSensitech", model);
        }

        [HttpGet]
        public IActionResult PrintSensitech()
            => RedirectToAction(nameof(CreateSensitech));

        // ====== POST /Quote/PrintSensitech (TẠO MỚI + XUẤT PDF Sensitech) ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PrintSensitech(QuoteModel model)
        {
            model ??= new QuoteModel();
            model.Items ??= new List<QuoteItem>();
            if (model.Items.Count == 0) model.Items.Add(new QuoteItem());

            model.QuoteCode = (model.QuoteCode ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(model.QuoteCode))
            {
                TempData["Err"] = "Vui lòng nhập Mã chứng từ / ID trước khi in.";
                return RedirectToAction(nameof(CreateSensitech));
            }

            if (model.QuoteDate == default) model.QuoteDate = DateTime.Now;
            model.PrepareForSave();

            try
            {
                var existed = await _quotes.Find(q => q.QuoteCode == model.QuoteCode).AnyAsync();
                if (existed)
                {
                    TempData["Err"] = $"Mã chứng từ \"{model.QuoteCode}\" đã tồn tại. Vui lòng nhập mã khác.";
                    return RedirectToAction(nameof(CreateSensitech));
                }

                await _quotes.InsertOneAsync(model);
            }
            catch (Exception ex)
            {
                TempData["MongoWarning"] = "Không lưu được dữ liệu vào MongoDB: " + ex.Message;
            }

            var pdfView = new ViewAsPdf("PrintQuote_Sensitech", model)
            {
                FileName = $"Sensitech_{model.QuoteCode}_r{model.Revision}.pdf",
                PageSize = Size.A4,
                PageMargins = new Margins(10, 10, 12, 10),
                ContentDisposition = ContentDisposition.Attachment,
                CustomSwitches = "--print-media-type --disable-smart-shrinking --dpi 96 --zoom 1.0 --encoding utf-8 --enable-local-file-access"
            };

            var pdfInfo = await _quoteSvc.RenderAndStorePdfAsync(model, pdfView);
            await _quoteSvc.AppendHistoryAsync(
                model.Id!,
                new QuoteHistoryEntry
                {
                    Revision = model.Revision,
                    At = DateTime.UtcNow,
                    By = GetCurrentUserName(),
                    Summary = "Created and exported Sensitech PDF"
                },
                setRevision: model.Revision,
                pdfInfo: pdfInfo
            );

            return pdfView;
        }

        // ====== POST /Quote/SaveAndExportSensitech/{id} ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAndExportSensitech(string id, QuoteModel form)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var current = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (current == null) return NotFound();

            current.QuoteDate = form.QuoteDate == default ? DateTime.Now : form.QuoteDate;
            current.QuoteCode = (form.QuoteCode ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(current.QuoteCode))
            {
                TempData["Err"] = "Vui lòng nhập Mã chứng từ / ID trước khi xuất PDF.";
                return RedirectToAction(nameof(EditSensitech), new { id });
            }

            current.SenderName = form.SenderName?.Trim() ?? "";
            current.SenderAddress = form.SenderAddress?.Trim() ?? "";
            current.SenderRepresentative = form.SenderRepresentative?.Trim() ?? "";
            current.SenderPhone = form.SenderPhone?.Trim() ?? "";
            current.SenderCare = form.SenderCare?.Trim() ?? "";
            current.SenderSupport = form.SenderSupport?.Trim() ?? "";

            current.ReceiverAttention = form.ReceiverAttention?.Trim();
            current.ReceiverName = form.ReceiverName?.Trim() ?? "";
            current.ReceiverAddress = form.ReceiverAddress?.Trim() ?? "";
            current.ReceiverPhone = form.ReceiverPhone?.Trim() ?? "";
            current.ReceiverContactPhone = form.ReceiverContactPhone?.Trim();
            current.ReceiverEmail = form.ReceiverEmail?.Trim();
            current.Note = form.Note?.Trim() ?? "";

            current.ValidityValue = form.ValidityValue;
            current.ValidityUnit = string.IsNullOrWhiteSpace(form.ValidityUnit) ? "days" : form.ValidityUnit.Trim();
            current.WarrantyMonths = form.WarrantyMonths;

            current.Items = (form.Items ?? new List<QuoteItem>())
                .Where(i => i != null && (!string.IsNullOrWhiteSpace(i.Description) || !string.IsNullOrWhiteSpace(i.Model)))
                .ToList();

            current.Revision += 1;
            current.PrepareForSave();
            await _quotes.ReplaceOneAsync(q => q.Id == current.Id, current);

            var pdfView = new ViewAsPdf("PrintQuote_Sensitech", current)
            {
                FileName = $"Sensitech_{current.QuoteCode}_r{current.Revision}.pdf",
                PageSize = Size.A4,
                PageMargins = new Margins(10, 10, 12, 10),
                ContentDisposition = ContentDisposition.Attachment,
                CustomSwitches = "--print-media-type --disable-smart-shrinking --dpi 96 --zoom 1.0 --encoding utf-8 --enable-local-file-access"
            };

            var pdfInfo = await _quoteSvc.RenderAndStorePdfAsync(current, pdfView);
            await _quoteSvc.AppendHistoryAsync(
                current.Id!,
                new QuoteHistoryEntry
                {
                    Revision = current.Revision,
                    At = DateTime.UtcNow,
                    By = GetCurrentUserName(),
                    Summary = "Edited and exported Sensitech PDF"
                },
                setRevision: current.Revision,
                pdfInfo: pdfInfo
            );

            return pdfView;
        }

        // ====== GET /Quote/EditSensitech/{id} ======
        [HttpGet]
        public async Task<IActionResult> EditSensitech(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var q = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (q == null) return NotFound();

            var filterReps = Builders<Representative>.Filter.Or(
                Builders<Representative>.Filter.Eq(r => r.Active, true),
                Builders<Representative>.Filter.Exists("active", false)
            );
            var reps = await _representatives.Find(filterReps)
                .SortBy(r => r.Order).ThenBy(r => r.FullName)
                .ToListAsync();
            ViewBag.Representatives = reps.Select(r => r.FullName).ToList();

            var (items, _) = await _productService.ListAsync(page: 1, pageSize: 500);
            ViewBag.ProductOptions = items.Select(p => new
            {
                id = p.Id,
                name = p.Name,
                model = p.Model,
                brand = p.Brand,
                price = p.Price,
                description = p.Description
            }).ToList();

            q.EnsureOneRow();
            ViewBag.Template = "sensitech";
            return View("EditSensitech", q);
        }

        // ====== POST /Quote/EditSensitechSave/{id}  (Lưu KHÔNG in) ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditSensitechSave(string id, QuoteModel form)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var current = await _quotes.Find(x => x.Id == id).FirstOrDefaultAsync();
            if (current == null) return NotFound();

            current.QuoteDate = form.QuoteDate == default ? DateTime.Now : form.QuoteDate;
            current.QuoteCode = (form.QuoteCode ?? string.Empty).Trim();
            current.SenderName = form.SenderName?.Trim() ?? "";
            current.SenderAddress = form.SenderAddress?.Trim() ?? "";
            current.SenderRepresentative = form.SenderRepresentative?.Trim() ?? "";
            current.SenderPhone = form.SenderPhone?.Trim() ?? "";
            current.SenderCare = form.SenderCare?.Trim() ?? "";
            current.SenderSupport = form.SenderSupport?.Trim() ?? "";
            current.ReceiverAttention = form.ReceiverAttention?.Trim();
            current.ReceiverName = form.ReceiverName?.Trim() ?? "";
            current.ReceiverAddress = form.ReceiverAddress?.Trim() ?? "";
            current.ReceiverPhone = form.ReceiverPhone?.Trim() ?? "";
            current.ReceiverContactPhone = form.ReceiverContactPhone?.Trim();
            current.ReceiverEmail = form.ReceiverEmail?.Trim();
            current.Note = form.Note?.Trim() ?? "";
            current.ValidityValue = form.ValidityValue;
            current.ValidityUnit = string.IsNullOrWhiteSpace(form.ValidityUnit) ? "days" : form.ValidityUnit.Trim();
            current.WarrantyMonths = form.WarrantyMonths;

            current.Items = (form.Items ?? new List<QuoteItem>())
                .Where(i => i != null && (!string.IsNullOrWhiteSpace(i.Description) || !string.IsNullOrWhiteSpace(i.Model)))
                .ToList();

            current.Revision += 1;
            current.PrepareForSave();
            await _quotes.ReplaceOneAsync(q => q.Id == current.Id, current);

            await _quoteSvc.AppendHistoryAsync(
                current.Id!,
                new QuoteHistoryEntry
                {
                    Revision = current.Revision,
                    At = DateTime.UtcNow,
                    By = GetCurrentUserName(),
                    Summary = "Edited (Sensitech page) without PDF export"
                },
                setRevision: current.Revision,
                pdfInfo: null
            );

            TempData["Ok"] = "Đã lưu thay đổi (Sensitech).";
            return RedirectToAction(nameof(EditSensitech), new { id = current.Id });
        }

        // ====== POST /Quote/PrintPreviewSensitech  (Xem trước KHÔNG lưu DB) ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult PrintPreviewSensitech(QuoteModel model)
        {
            model ??= new QuoteModel();
            model.Items ??= new List<QuoteItem>();
            if (model.Items.Count == 0) model.Items.Add(new QuoteItem());
            if (model.QuoteDate == default) model.QuoteDate = DateTime.Now;

            model.PrepareForSave(); // EnsureOneRow + RecalcAllTotals + audit (Id tạm)
            return View("PrintQuote_Sensitech", model);
        }

        #endregion
    }
}
