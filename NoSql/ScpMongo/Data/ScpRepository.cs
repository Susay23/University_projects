using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using ScpMongo.Models;

namespace ScpMongo.Data;

/// <summary>Kết quả khi thêm một bản đề xuất.</summary>
public enum AddProposalResult
{
    Added,           // thêm thành công
    ParentNotFound,  // không có SCP cha trong collection scp
    Duplicate        // đã có bản đề xuất cùng tiêu đề của SCP này
}

/// <summary>
/// Toàn bộ thao tác với MongoDB nằm ở đây. Program.cs chỉ lo menu và nhập liệu.
/// Có 2 collection: "scp" (chính) và "scp_proposals" (các bản đề xuất của SCP-001),
/// nối với nhau qua trường item_number.
/// </summary>
public class ScpRepository
{
    private readonly IMongoDatabase _db;
    private readonly IMongoCollection<Scp> _col;
    private readonly IMongoCollection<ScpProposal> _proposals;

    public ScpRepository(string connectionString, string dbName = "scp_db")
    {
        var settings = MongoClientSettings.FromConnectionString(connectionString);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5); // báo lỗi nhanh nếu chưa bật MongoDB
        var client = new MongoClient(settings);
        _db = client.GetDatabase(dbName);
        _col = _db.GetCollection<Scp>("scp");
        _proposals = _db.GetCollection<ScpProposal>("scp_proposals");
    }

    /// <summary>Kiểm tra kết nối (ném exception nếu không kết nối được).</summary>
    public void Ping() => _db.RunCommand<BsonDocument>(new BsonDocument("ping", 1));

    /// <summary>
    /// Tạo index:
    /// - scp: unique item_number (không thêm trùng mã SCP);
    /// - scp_proposals: unique (item_number, title) để không thêm trùng bản đề xuất,
    ///   đồng thời index này cũng làm $lookup theo item_number nhanh hơn.
    /// </summary>
    public void EnsureIndexes()
    {
        var scpKeys = Builders<Scp>.IndexKeys.Ascending(x => x.ItemNumber);
        _col.Indexes.CreateOne(new CreateIndexModel<Scp>(scpKeys, new CreateIndexOptions { Unique = true }));

        var proposalKeys = Builders<ScpProposal>.IndexKeys
            .Ascending(p => p.ItemNumber)
            .Ascending(p => p.Title);
        _proposals.Indexes.CreateOne(new CreateIndexModel<ScpProposal>(proposalKeys, new CreateIndexOptions { Unique = true }));
    }

    // ===================== CREATE =====================

    /// <summary>Thêm 1 SCP. Trả về false nếu mã đã tồn tại.</summary>
    public bool Add(Scp scp)
    {
        try
        {
            _col.InsertOne(scp);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    /// <summary>Thêm nhiều SCP một lần; bỏ qua các mã đã có. Trả về số document thực sự được thêm.</summary>
    public int AddMany(IEnumerable<Scp> items)
    {
        var list = items.ToList();
        if (list.Count == 0) return 0;
        try
        {
            _col.InsertMany(list, new InsertManyOptions { IsOrdered = false });
            return list.Count;
        }
        catch (MongoBulkWriteException<Scp> ex)
        {
            // IsOrdered = false: các bản ghi trùng bị lỗi nhưng những bản ghi còn lại vẫn được thêm
            return (int)ex.Result.InsertedCount;
        }
    }

    // ===================== READ =====================

    public List<Scp> GetAll() =>
        _col.Find(FilterDefinition<Scp>.Empty).SortBy(x => x.Number).ToList();

    public Scp? FindByItemNumber(string itemNumber) =>
        _col.Find(x => x.ItemNumber == itemNumber).FirstOrDefault();

    /// <summary>Tìm theo tên chứa từ khóa (không phân biệt hoa/thường).</summary>
    public List<Scp> SearchByName(string keyword)
    {
        var regex = new BsonRegularExpression(Regex.Escape(keyword), "i");
        var filter = Builders<Scp>.Filter.Regex(x => x.Name, regex);
        return _col.Find(filter).SortBy(x => x.Number).ToList();
    }

    /// <summary>Lọc theo phân loại (không phân biệt hoa/thường), ví dụ "keter".</summary>
    public List<Scp> FindByClass(string objectClass)
    {
        var regex = new BsonRegularExpression("^" + Regex.Escape(objectClass) + "$", "i");
        var filter = Builders<Scp>.Filter.Regex(x => x.ObjectClass, regex);
        return _col.Find(filter).SortBy(x => x.Number).ToList();
    }

    /// <summary>Các SCP chưa có phân loại (null hoặc thiếu trường).</summary>
    public List<Scp> FindMissingClass()
    {
        var filter = Builders<Scp>.Filter.Eq(x => x.ObjectClass, null);
        return _col.Find(filter).SortBy(x => x.Number).ToList();
    }

    // ===================== UPDATE =====================

    public bool UpdateClass(string itemNumber, string newClass)
    {
        var update = Builders<Scp>.Update.Set(x => x.ObjectClass, newClass);
        var result = _col.UpdateOne(x => x.ItemNumber == itemNumber, update);
        return result.MatchedCount > 0;
    }

    public bool UpdateName(string itemNumber, string newName)
    {
        var update = Builders<Scp>.Update.Set(x => x.Name, newName);
        var result = _col.UpdateOne(x => x.ItemNumber == itemNumber, update);
        return result.MatchedCount > 0;
    }

    // ===================== PROPOSALS (collection thứ hai, nối bằng item_number) =====================

    /// <summary>Thêm 1 bản đề xuất. SCP cha phải tồn tại trước (MongoDB không tự kiểm tra khóa ngoại).</summary>
    public AddProposalResult AddProposal(ScpProposal proposal)
    {
        if (_col.CountDocuments(x => x.ItemNumber == proposal.ItemNumber) == 0)
            return AddProposalResult.ParentNotFound;

        try
        {
            _proposals.InsertOne(proposal);
            return AddProposalResult.Added;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return AddProposalResult.Duplicate;
        }
    }

    /// <summary>Thêm nhiều bản đề xuất một lần; bỏ qua các bản đã có. Trả về số bản thực sự được thêm.</summary>
    public int AddManyProposals(IEnumerable<ScpProposal> items)
    {
        var list = items.ToList();
        if (list.Count == 0) return 0;
        try
        {
            _proposals.InsertMany(list, new InsertManyOptions { IsOrdered = false });
            return list.Count;
        }
        catch (MongoBulkWriteException<ScpProposal> ex)
        {
            return (int)ex.Result.InsertedCount;
        }
    }

    /// <summary>Các bản đề xuất của một SCP, theo thứ tự thêm vào.</summary>
    public List<ScpProposal> GetProposals(string itemNumber) =>
        _proposals.Find(p => p.ItemNumber == itemNumber).SortBy(p => p.Id).ToList();

    public long CountProposals(string itemNumber) =>
        _proposals.CountDocuments(p => p.ItemNumber == itemNumber);

    /// <summary>
    /// Nối hai collection bằng $lookup: lấy 1 SCP kèm toàn bộ bản đề xuất của nó.
    /// Tương đương: db.scp.aggregate([ {$match: {item_number: ...}},
    ///   {$lookup: {from: "scp_proposals", localField: "item_number", foreignField: "item_number", as: "proposals"}} ])
    /// </summary>
    public ScpWithProposals? FindWithProposals(string itemNumber)
    {
        var result = _col.Aggregate()
            .Match(x => x.ItemNumber == itemNumber)
            .Lookup<Scp, ScpProposal, ScpWithProposals>(
                _proposals,
                x => x.ItemNumber,
                p => p.ItemNumber,
                r => r.Proposals)
            .FirstOrDefault();

        // $lookup không đảm bảo thứ tự, nên sắp lại theo thứ tự thêm vào (ObjectId tăng dần)
        if (result != null)
            result.Proposals = result.Proposals.OrderBy(p => p.Id).ToList();
        return result;
    }

    /// <summary>Xóa bản đề xuất theo tiêu đề. Trả về true nếu có xóa được.</summary>
    public bool RemoveProposal(string itemNumber, string title) =>
        _proposals.DeleteOne(p => p.ItemNumber == itemNumber && p.Title == title).DeletedCount > 0;

    /// <summary>Tìm các bản đề xuất có tiêu đề hoặc bút danh chứa từ khóa (không phân biệt hoa/thường).</summary>
    public List<ScpProposal> SearchProposals(string keyword)
    {
        var regex = new BsonRegularExpression(Regex.Escape(keyword), "i");
        var builder = Builders<ScpProposal>.Filter;
        var filter = builder.Or(
            builder.Regex(p => p.Title, regex),
            builder.Regex(p => p.CodeName, regex));
        return _proposals.Find(filter).SortBy(p => p.ItemNumber).ThenBy(p => p.Id).ToList();
    }

    // ===================== DELETE =====================
    // MongoDB không có xóa dây chuyền (cascade) tự động, nên khi xóa SCP cha
    // ta phải tự xóa các bản đề xuất con để không để lại dữ liệu mồ côi.

    public bool DeleteByItemNumber(string itemNumber)
    {
        var deleted = _col.DeleteOne(x => x.ItemNumber == itemNumber).DeletedCount > 0;
        _proposals.DeleteMany(p => p.ItemNumber == itemNumber);
        return deleted;
    }

    public long DeleteByClass(string objectClass)
    {
        var regex = new BsonRegularExpression("^" + Regex.Escape(objectClass) + "$", "i");
        var filter = Builders<Scp>.Filter.Regex(x => x.ObjectClass, regex);

        // Lấy trước danh sách mã sắp bị xóa để xóa luôn các bản đề xuất của chúng
        var itemNumbers = _col.Find(filter).Project(x => x.ItemNumber).ToList();
        var deleted = _col.DeleteMany(filter).DeletedCount;
        if (itemNumbers.Count > 0)
            _proposals.DeleteMany(Builders<ScpProposal>.Filter.In(p => p.ItemNumber, itemNumbers));
        return deleted;
    }

    public long DeleteAll()
    {
        var deleted = _col.DeleteMany(FilterDefinition<Scp>.Empty).DeletedCount;
        _proposals.DeleteMany(FilterDefinition<ScpProposal>.Empty);
        return deleted;
    }

    // ===================== AGGREGATE =====================

    /// <summary>Đếm số SCP theo từng phân loại (tương đương GROUP BY trong SQL).</summary>
    public List<(string ObjectClass, int Count)> CountByClass()
    {
        var rows = _col.Aggregate()
            .Group(x => x.ObjectClass, g => new { ObjectClass = g.Key, Count = g.Count() })
            .ToList();

        return rows
            .Select(r => (r.ObjectClass ?? "(chưa có phân loại)", r.Count))
            .OrderByDescending(r => r.Item2)
            .ToList();
    }

    public long CountAll() => _col.CountDocuments(FilterDefinition<Scp>.Empty);
}
