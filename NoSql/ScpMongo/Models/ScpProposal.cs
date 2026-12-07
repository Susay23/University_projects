using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ScpMongo.Models;

/// <summary>
/// Một bản đề xuất của SCP-001. Lưu trong collection riêng "scp_proposals" và
/// "nối" với collection chính "scp" qua trường item_number (tham chiếu, không phải khóa ngoại thật).
/// </summary>
[BsonIgnoreExtraElements]
public class ScpProposal
{
    [BsonId]
    [JsonIgnore]
    public ObjectId Id { get; set; }

    [BsonElement("item_number")]
    [JsonPropertyName("item_number")]
    public string ItemNumber { get; set; } = "";      // mã SCP cha, ví dụ "SCP-001"

    [BsonElement("code_name")]
    [BsonIgnoreIfNull]
    [JsonPropertyName("code_name")]
    public string? CodeName { get; set; }             // bút danh / tác giả trên wiki

    [BsonElement("title")]
    [JsonPropertyName("title")]
    public string Title { get; set; } = "";           // tiêu đề bản đề xuất

    [BsonElement("source_url")]
    [BsonIgnoreIfNull]
    [JsonPropertyName("source_url")]
    public string? SourceUrl { get; set; }            // link trang trên wiki
}
