using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;


namespace BaoGia.Authorization.Models
{
    #region AccountModel
    public class AccountModel
    {
        [BsonId]
        public ObjectId Id { get; set; }

        [BsonElement("username")]
        public string Username { get; set; }

        [BsonElement("passwordHash")]
        public string PasswordHash { get; set; }

        [BsonElement("isActive")]
        public bool isActive { get; set; }

        [BsonElement("roleId")]
        public int RoleId { get; set; }


        [BsonElement("userId")]
        public int? UserId { get; set; }

        [BsonIgnore]
        public int RemainingPaidLeave { get; set; }
    }
    #endregion
}
