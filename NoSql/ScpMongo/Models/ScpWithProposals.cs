using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ScpMongo.Models;

/// <summary>
/// Kết quả của phép nối $lookup: một SCP kèm danh sách bản đề xuất tìm được từ collection scp_proposals.
/// (Chỉ dùng để đọc kết quả, không lưu vào MongoDB.)
/// </summary>
[BsonIgnoreExtraElements]
public class ScpWithProposals
{
    [BsonId]
    public ObjectId Id { get; set; }

    [BsonElement("item_number")]
    public string ItemNumber { get; set; } = "";

    [BsonElement("number")]
    public int Number { get; set; }

    [BsonElement("name")]
    public string Name { get; set; } = "";

    [BsonElement("object_class")]
    public string? ObjectClass { get; set; }

    [BsonElement("source_url")]
    public string? SourceUrl { get; set; }

    // Trường này do $lookup tạo ra (as: "proposals")
    [BsonElement("proposals")]
    public List<ScpProposal> Proposals { get; set; } = new();
}
