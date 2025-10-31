using BaoGia.Product.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BaoGia.Product.Services
{
    public interface IProductCatalogService
    {
        Task<string> CreateAsync(ProductCatalog doc, CancellationToken ct = default);
        Task<bool> UpdateAsync(string id, ProductCatalog patch, CancellationToken ct = default);
        Task<ProductCatalog?> GetByIdAsync(string id, CancellationToken ct = default);

        Task<(IReadOnlyList<ProductCatalog> items, long total)> ListAsync(
            string? keyword = null,
            string? brand = null,
            string? category = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default);

        Task<bool> DeleteAsync(string id, bool hard = false, CancellationToken ct = default);
        Task<bool> SetStatusAsync(string id, string status, CancellationToken ct = default);

        Task<bool> AddImagesAsync(string id, IEnumerable<string> imageUrls, CancellationToken ct = default);
        Task<bool> RemoveImageAsync(string id, string imageUrl, CancellationToken ct = default);

        // 🔹 Thiếu cái này nên bị lỗi implements
        Task<bool> UpsertSpecAsync(string id, SpecItem spec, CancellationToken ct = default);
    }
}
