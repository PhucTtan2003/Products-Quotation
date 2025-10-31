using System.ComponentModel.DataAnnotations;

namespace BaoGia.Authorization.DTOs
{
    #region Create AccountDto
    public class CreateAccountDto
    {
        [Required, MinLength(3)] public string Username { get; set; } = default!;
        [Required, MinLength(4)] public string Password { get; set; } = default!;
        public int? UserId { get; set; }             // map tới thực thể nhân sự (nếu có)
        public bool IsActive { get; set; } = true;
    }
    #endregion
}
