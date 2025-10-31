namespace BaoGia.Authorization.Helpers
{
    public class PasswordHasher
    {
        #region PassWordHasher
        public static string Hash(string password)
        {
            return BCrypt.Net.BCrypt.HashPassword(password);
        }

        public static bool Verify(string password, string hash)
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        #endregion
    }
}
