using System.ComponentModel.DataAnnotations;

namespace BaoGia.Authorization.DTOs
{
    #region UpdateAccountDto
    public class UpdateAccountDto
    {
        [Required] public string Id { get; set; } = default!; // ObjectId string
        public bool IsActive { get; set; }
        public string? NewPassword { get; set; }              // nếu null/empty thì không đổi pass
        public int? UserId { get; set; }
    }
    #endregion
}
