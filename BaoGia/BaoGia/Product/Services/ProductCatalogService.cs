using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using BaoGia.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BaoGia.Product.Models;

namespace BaoGia.Product.Services
{
    public class ProductCatalogService : IProductCatalogService
    {
        private readonly IMongoCollection<ProductCatalog> _col;

        public ProductCatalogService(IOptions<MongoDBSettings> options)
        {
            var client = new MongoClient(options.Value.ConnectionString);
            var db = client.GetDatabase(options.Value.DatabaseName);
            _col = db.GetCollection<ProductCatalog>("ProductCatalog");
            EnsureIndexesAsync(_col).GetAwaiter().GetResult();
        }

        private static async Task EnsureIndexesAsync(IMongoCollection<ProductCatalog> col)
        {
            var u = Builders<ProductCatalog>.IndexKeys;

            var ixBrandModel = new CreateIndexModel<ProductCatalog>(
                u.Ascending(x => x.Brand).Ascending(x => x.Model),
                new CreateIndexOptions { Name = "ux_brand_model", Unique = true }
            );

            var ixText = new CreateIndexModel<ProductCatalog>(
                u.Text(x => x.Name)
                 .Text(x => x.Model)
                 .Text(x => x.Brand)
                 .Text(x => x.Category)
                 .Text(x => x.Description),
                new CreateIndexOptions { Name = "ix_text_search" }
            );

            var ixSpecKey = new CreateIndexModel<ProductCatalog>(
                u.Ascending("specifications.key"),
                new CreateIndexOptions { Name = "ix_spec_key" }
            );

            var ixSpecNum = new CreateIndexModel<ProductCatalog>(
                u.Ascending("specifications.key").Ascending("specifications.numericValue"),
                new CreateIndexOptions { Name = "ix_spec_key_num" }
            );

            await col.Indexes.CreateManyAsync(new[] { ixBrandModel, ixText, ixSpecKey, ixSpecNum });
        }

        public async Task<string> CreateAsync(ProductCatalog doc, CancellationToken ct = default)
        {
            doc.CreatedAt = doc.UpdatedAt = DateTime.UtcNow;
            doc.Brand = (doc.Brand ?? "").Trim();
            doc.Model = (doc.Model ?? "").Trim().ToUpperInvariant();

            await _col.InsertOneAsync(doc, cancellationToken: ct);
            return doc.Id!;
        }

        public async Task<bool> UpdateAsync(string id, ProductCatalog patch, CancellationToken ct = default)
        {
            if (!ObjectId.TryParse(id, out _)) return false;

            var u = Builders<ProductCatalog>.Update;
            var updates = new List<UpdateDefinition<ProductCatalog>> { u.Set(x => x.UpdatedAt, DateTime.UtcNow) };

            void SetIf<T>(T? value, Func<UpdateDefinitionBuilder<ProductCatalog>, UpdateDefinition<ProductCatalog>> setter)
            {
                if (value is string s)
                {
                    if (!string.IsNullOrWhiteSpace(s)) updates.Add(setter(u));
                }
                else if (value is not null) updates.Add(setter(u));
            }

            SetIf(patch.Name, _ => u.Set(x => x.Name, patch.Name));
            SetIf(patch.Model, _ => u.Set(x => x.Model, (patch.Model ?? "").Trim().ToUpperInvariant()));
            SetIf(patch.Brand, _ => u.Set(x => x.Brand, (patch.Brand ?? "").Trim()));
            SetIf(patch.Category, _ => u.Set(x => x.Category, patch.Category));
            SetIf(patch.Description, _ => u.Set(x => x.Description, patch.Description));
            SetIf(patch.Price, _ => u.Set(x => x.Price, patch.Price));
            SetIf(patch.Currency, _ => u.Set(x => x.Currency, patch.Currency));
            SetIf(patch.WarrantyMonths, _ => u.Set(x => x.WarrantyMonths, patch.WarrantyMonths));
            SetIf(patch.LeadTimeDays, _ => u.Set(x => x.LeadTimeDays, patch.LeadTimeDays));
            SetIf(patch.Origin, _ => u.Set(x => x.Origin, patch.Origin));
            SetIf(patch.Status, _ => u.Set(x => x.Status, patch.Status));

            if (patch.Specifications is { Count: > 0 })
            {
                foreach (var s in patch.Specifications)
                {
                    s.Key = (s.Key ?? "").Trim();
                    if (string.IsNullOrEmpty(s.Key)) continue;
                    s.Key = char.ToLowerInvariant(s.Key[0]) + s.Key.Substring(1).Replace(" ", "");
                }
                updates.Add(u.Set(x => x.Specifications, patch.Specifications));
            }

            if (!string.IsNullOrWhiteSpace(patch.ImageUrls))
                updates.Add(u.Set(x => x.Images, patch.Images));

            if (updates.Count == 1) return false;

            var res = await _col.UpdateOneAsync(x => x.Id == id, u.Combine(updates), cancellationToken: ct);
            return res.ModifiedCount > 0;
        }

        public async Task<ProductCatalog?> GetByIdAsync(string id, CancellationToken ct = default)
        {
            if (!ObjectId.TryParse(id, out _)) return null;
            return await _col.Find(x => x.Id == id).FirstOrDefaultAsync(ct);
        }

        public async Task<(IReadOnlyList<ProductCatalog> items, long total)> ListAsync(
            string? keyword = null,
            string? brand = null,
            string? category = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default)
        {
            if (page <= 0) page = 1;
            if (pageSize <= 0 || pageSize > 200) pageSize = 20;

            var filter = Builders<ProductCatalog>.Filter.Empty;

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var text = Builders<ProductCatalog>.Filter.Text(keyword);
                var regex = Builders<ProductCatalog>.Filter.Or(
                    Builders<ProductCatalog>.Filter.Regex(x => x.Name, new BsonRegularExpression(keyword, "i")),
                    Builders<ProductCatalog>.Filter.Regex(x => x.Model, new BsonRegularExpression(keyword, "i"))
                );
                filter &= Builders<ProductCatalog>.Filter.Or(text, regex);
            }
            if (!string.IsNullOrWhiteSpace(brand))
                filter &= Builders<ProductCatalog>.Filter.Eq(x => x.Brand, brand.Trim());
            if (!string.IsNullOrWhiteSpace(category))
                filter &= Builders<ProductCatalog>.Filter.Eq(x => x.Category, category.Trim());

            var find = _col.Find(filter);
            var total = await find.CountDocumentsAsync(ct);
            var items = await find
                .SortByDescending(x => x.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Limit(pageSize)
                .ToListAsync(ct);

            return (items, total);
        }

        public async Task<bool> DeleteAsync(string id, bool hard = false, CancellationToken ct = default)
        {
            if (!ObjectId.TryParse(id, out _)) return false;

            if (hard)
            {
                var del = await _col.DeleteOneAsync(x => x.Id == id, ct);
                return del.DeletedCount > 0;
            }

            var upd = await _col.UpdateOneAsync(x => x.Id == id,
                Builders<ProductCatalog>.Update
                    .Set(x => x.Status, "Deleted")
                    .Set(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken: ct);
            return upd.ModifiedCount > 0;
        }

        public async Task<bool> SetStatusAsync(string id, string status, CancellationToken ct = default)
        {
            if (!ObjectId.TryParse(id, out _)) return false;

            var upd = await _col.UpdateOneAsync(x => x.Id == id,
                Builders<ProductCatalog>.Update
                    .Set(x => x.Status, status)
                    .Set(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken: ct);
            return upd.ModifiedCount > 0;
        }

        public async Task<bool> AddImagesAsync(string id, IEnumerable<string> imageUrls, CancellationToken ct = default)
        {
            if (!ObjectId.TryParse(id, out _)) return false;

            var clean = (imageUrls ?? Array.Empty<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct()
                .ToArray();

            if (clean.Length == 0) return true;

            var upd = Builders<ProductCatalog>.Update
                .AddToSetEach(x => x.Images, clean)
                .Set(x => x.UpdatedAt, DateTime.UtcNow);

            var res = await _col.UpdateOneAsync(x => x.Id == id, upd, cancellationToken: ct);
            return res.ModifiedCount > 0;
        }

        public async Task<bool> RemoveImageAsync(string id, string imageUrl, CancellationToken ct = default)
        {
            if (!ObjectId.TryParse(id, out _)) return false;

            var upd = Builders<ProductCatalog>.Update
                .Pull(x => x.Images, imageUrl)
                .Set(x => x.UpdatedAt, DateTime.UtcNow);

            var res = await _col.UpdateOneAsync(x => x.Id == id, upd, cancellationToken: ct);
            return res.ModifiedCount > 0;
        }

        public async Task<bool> UpsertSpecAsync(string id, SpecItem spec, CancellationToken ct = default)
        {
            if (!ObjectId.TryParse(id, out _)) return false;
            if (spec == null || string.IsNullOrWhiteSpace(spec.Key)) return false;

            spec.Key = char.ToLowerInvariant(spec.Key.Trim()[0]) + spec.Key.Trim().Substring(1).Replace(" ", "");

            var filterHas = Builders<ProductCatalog>.Filter.And(
                Builders<ProductCatalog>.Filter.Eq(x => x.Id, id),
                Builders<ProductCatalog>.Filter.ElemMatch(x => x.Specifications, s => s.Key == spec.Key)
            );
            var u = Builders<ProductCatalog>.Update;

            var resUpdate = await _col.UpdateOneAsync(
                filterHas,
                u.Set("specifications.$.value", spec.Value)
                 .Set("specifications.$.numericValue", spec.NumericValue)
                 .Set("specifications.$.unit", spec.Unit)
                 .Set(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken: ct
            );

            if (resUpdate.ModifiedCount > 0) return true;

            var resPush = await _col.UpdateOneAsync(
                x => x.Id == id,
                u.Push(x => x.Specifications, spec).Set(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken: ct
            );

            return resPush.ModifiedCount > 0;
        }
    }
}
