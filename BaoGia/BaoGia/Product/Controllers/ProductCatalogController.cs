using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;
using System.Linq;
using System;
using BaoGia.Product.Models;
using BaoGia.Product.Services;

namespace BaoGia.Product.Controllers
{
    // ================= ProductCatalogController =================
    #region ProductCatalogController
    public class ProductCatalogController : Controller
    {
        private readonly IProductCatalogService _svc;
        public ProductCatalogController(IProductCatalogService svc) => _svc = svc;
        #endregion

        // ================= Index =================
        #region Index
        // ================= Index =================
        // GET: /ProductCatalog
        public async Task<IActionResult> Index()
        {
            var (items, total) = await _svc.ListAsync(pageSize: 200);
            return View(items);
        }
        #endregion

        // ================= Create =================
        #region Create
        public IActionResult Create() => View(new ProductCatalog());

        // POST: /ProductCatalog/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ProductCatalog Pmodel)
        {
            Pmodel.Specifications ??= new List<SpecItem>();

            // Nếu CreatedAt là DateTime (không nullable), check default
            if (Pmodel.CreatedAt == default)
                Pmodel.CreatedAt = DateTime.UtcNow;

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(kv => kv.Value?.Errors.Count > 0)
                    .Select(kv => new
                    {
                        Field = kv.Key,
                        Messages = kv.Value!.Errors.Select(e => e.ErrorMessage).ToArray()
                    })
                    .ToList();

                ViewBag.Errors = errors;
                TempData["err"] = "Form chưa hợp lệ, kiểm tra các trường bắt buộc.";
                return View(Pmodel);
            }

            try
            {
                await _svc.CreateAsync(Pmodel);
                TempData["ok"] = "Đã thêm sản phẩm thành công!";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["err"] = "Lỗi khi lưu: " + ex.Message;
                return View(Pmodel);
            }
        }
        #endregion

        // ================= Details =================
        #region Deatils
        // GET: /ProductCatalog/Details/{id}
        public async Task<IActionResult> Details(string id)
        {
            var item = await _svc.GetByIdAsync(id);
            if (item == null) return NotFound();
            return View(item);
        }
        #endregion

        // ================= Edit =================
        #region Edit
        // GET: /ProductCatalog/Edit/{id}
        public async Task<IActionResult> Edit(string id)
        {
            var item = await _svc.GetByIdAsync(id);
            if (item == null) return NotFound();
            return View(item);
        }

        // POST: /ProductCatalog/Edit
        // POST: /ProductCatalog/Edit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(ProductCatalog Pmodel)
        {
            // ---- Chuẩn hoá input ----
            Pmodel.Specifications ??= new List<SpecItem>();

            // Trim & lọc các dòng spec trống (Key bắt buộc)
            foreach (var s in Pmodel.Specifications)
            {
                s.Key = s.Key?.Trim();
                s.Value = s.Value?.Trim();
                s.Unit = s.Unit?.Trim();
            }
            Pmodel.Specifications = Pmodel.Specifications
                .Where(s => !string.IsNullOrWhiteSpace(s.Key))
                .ToList();

            if (string.IsNullOrWhiteSpace(Pmodel.Id))
                ModelState.AddModelError("", "Thiếu ID sản phẩm.");

            // ❗ Xoá lỗi cũ rồi validate lại trên model đã được chuẩn hoá
            ModelState.Clear();
            TryValidateModel(Pmodel);

            if (!ModelState.IsValid)
                return View(Pmodel);

            // ---- Nạp bản gốc để giữ các field không hiển thị ----
            var existing = await _svc.GetByIdAsync(Pmodel.Id);
            if (existing == null) return NotFound();

            // ---- Cập nhật các trường cho phép sửa ----
            existing.Name = Pmodel.Name?.Trim();
            existing.Model = Pmodel.Model?.Trim();
            existing.Brand = Pmodel.Brand?.Trim();
            existing.Category = Pmodel.Category?.Trim();
            existing.Description = Pmodel.Description?.Trim();
            existing.Price = Pmodel.Price;
            existing.Currency = string.IsNullOrWhiteSpace(Pmodel.Currency) ? existing.Currency : Pmodel.Currency!.Trim();
            existing.WarrantyMonths = Pmodel.WarrantyMonths;
            existing.LeadTimeDays = Pmodel.LeadTimeDays;
            existing.Origin = Pmodel.Origin?.Trim();
            existing.Status = Pmodel.Status?.Trim();

            // Nếu bạn nhập ảnh bằng chuỗi, map sang mảng; nếu để trống thì giữ nguyên
            existing.ImageUrls = string.IsNullOrWhiteSpace(Pmodel.ImageUrls) ? existing.ImageUrls : Pmodel.ImageUrls!.Trim();
            if (!string.IsNullOrWhiteSpace(Pmodel.ImageUrls))
            {
                existing.Images = Pmodel.ImageUrls!
                    .Split(new[] { '\n', '\r', ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToArray();
            }

            // Specs đã được lọc/trim ở trên
            existing.Specifications = Pmodel.Specifications;

            // Giữ CreatedAt, chỉ cập nhật UpdatedAt
            existing.UpdatedAt = DateTime.UtcNow;

            // ---- Lưu ----
            var ok = await _svc.UpdateAsync(existing.Id!, existing);
            if (!ok) return NotFound();
            TempData["ok"] = "Đã cập nhật sản phẩm.";
            return RedirectToAction(nameof(Index));
        }
        #endregion

        // ================= Delete =================
        #region Delete
        // POST: /ProductCatalog/Delete/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id, bool hard = false)
        {
            var ok = await _svc.DeleteAsync(id, hard);
            TempData["ok"] = ok
                ? hard ? "Đã xóa vĩnh viễn." : "Đã chuyển trạng thái Deleted."
                : "Không tìm thấy sản phẩm.";
            return RedirectToAction(nameof(Index));
        }
        #endregion
    }
}
