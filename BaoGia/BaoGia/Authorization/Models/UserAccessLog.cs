using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson;

namespace BaoGia.Authorization.Models
{
    #region UserAccessLog
    public class UserAccessLog
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; }

        public string UserId { get; set; }
        public string Username { get; set; }
        public DateTime AccessTime { get; set; }
        public string Page { get; set; }
    }
    #endregion
}
