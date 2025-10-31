using System.Collections.Generic;
using System.Threading.Tasks;

namespace BaoGia.Authorization.Services
{
    #region DailyCount
    public record DailyCount(string Date, int Count);

    public interface IAccessStatsService
    {
        /// <summary>Đếm lượt truy cập mỗi ngày trong N ngày gần nhất (tính theo giờ VN).</summary>
        Task<IReadOnlyList<DailyCount>> GetDailyCountsAsync(int days);
    }
    #endregion
}
