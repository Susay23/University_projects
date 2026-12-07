# SCP Console App (C# + MongoDB)

Bài luyện tập NoSQL: ứng dụng console thực hiện CRUD trên MongoDB với dữ liệu SCP (SCP-001 → SCP-099, 97 mục). Các bản đề xuất của SCP-001 (64 bản) nằm ở collection thứ hai `scp_proposals`, nối với collection chính `scp` bằng `item_number` (`$lookup`).

## Chạy thử

Cần: Docker Desktop, .NET SDK 8 trở lên.

```bash
docker compose up -d        # bật MongoDB (xem docker ps, chờ trạng thái healthy)
dotnet run                  # chạy ứng dụng (lần đầu sẽ tải gói MongoDB.Driver)
```

Trong menu, chọn **2** để nạp dữ liệu mẫu, rồi thử các chức năng còn lại.

Ở menu **1** (thêm SCP), nếu nhập SCP-001 (đã có sẵn, kèm các bản đề xuất) thì chương trình hiện luôn kết quả giống menu **14** thay vì hỏi tên; các SCP khác vẫn thêm bình thường.

Chuỗi kết nối mặc định (khớp docker-compose.yml):
`mongodb://admin:changeme123@localhost:27017/?authSource=admin`
Muốn đổi, đặt biến môi trường `MONGO_URI`.

## Cấu trúc

| File | Vai trò |
|---|---|
| `Models/Scp.cs` | Lớp model, ánh xạ 1 document của collection `scp` (item_number, number, name, object_class, source_url) |
| `Models/ScpProposal.cs` | Một bản đề xuất của SCP-001 (item_number, code_name, title, source_url), lưu ở collection `scp_proposals` |
| `Models/ScpWithProposals.cs` | Lớp chứa kết quả của `$lookup` (một SCP kèm danh sách bản đề xuất) |
| `Data/ScpRepository.cs` | Mọi thao tác MongoDB: insert, find, update, delete, aggregate, index |
| `Program.cs` | Menu console, nhập liệu an toàn, xác nhận trước khi xóa |
| `Data/scp_series1_seed.json` | Dữ liệu mẫu 97 SCP (collection `scp`) |
| `Data/scp001_proposals_seed.json` | 64 bản đề xuất của SCP-001 (collection `scp_proposals`) |

## Chức năng ↔ lệnh MongoDB

| Menu | Phương thức | Lệnh MongoDB tương ứng |
|---|---|---|
| 1 | `Add` | `insertOne` |
| 2 | `AddMany`, `AddManyProposals` | `insertMany` (lần lượt vào `scp` rồi `scp_proposals`) |
| 3 | `GetAll` | `find()` + `sort({number:1})` |
| 4 | `FindByItemNumber` (SCP-001 thì dùng `FindWithProposals`) | `find({item_number: ...})`; riêng SCP-001 dùng `aggregate` + `$lookup` như menu 14 |
| 5 | `SearchByName` | `find({name: /từ khóa/i})` |
| 6 | `FindByClass` | `find({object_class: /^keter$/i})` |
| 7 | `FindMissingClass` | `find({object_class: null})` |
| 8, 9 | `UpdateClass`, `UpdateName` | `updateOne` + `$set` |
| 10 | `DeleteByItemNumber` | `deleteOne` (và `deleteMany` các bản đề xuất con) |
| 11 | `DeleteByClass` | `deleteMany({object_class: ...})` (và xóa các bản đề xuất con) |
| 12 | `DeleteAll` | `deleteMany({})` trên cả hai collection |
| 13 | `CountByClass` | `aggregate([{ $group: {_id: "$object_class", count: {$sum: 1}} }])` |
| 14 | `FindWithProposals` | `aggregate([{ $match: {item_number: "SCP-001"} }, { $lookup: {from: "scp_proposals", localField: "item_number", foreignField: "item_number", as: "proposals"} }])` |
| 15 | `AddProposal` | `insertOne` vào `scp_proposals` (kiểm tra SCP cha tồn tại trước) |
| 16 | `RemoveProposal` | `deleteOne({item_number: ..., title: ...})` trên `scp_proposals` |
| 17 | `SearchProposals` | `find({$or: [{title: /từ khóa/i}, {code_name: /từ khóa/i}]})` trên `scp_proposals` |
| (khởi động) | `EnsureIndexes` | `createIndex({item_number: 1}, {unique: true})` trên `scp`; `createIndex({item_number: 1, title: 1}, {unique: true})` trên `scp_proposals` |

**Riêng SCP-001:** ở menu 1 (thêm) và menu 4 (tìm theo mã), nhập SCP-001 sẽ hiện luôn danh sách bản đề xuất như menu 14; các SCP khác xử lý như bình thường.

## Vì sao SCP-001 dùng collection riêng (referencing + `$lookup`)

SCP-001 có nhiều bản đề xuất của nhiều tác giả cùng mang số 001. Nếu lưu mỗi bản thành một document trong `scp` thì sẽ trùng `item_number` và vi phạm unique index. Cách làm ở đây: giữ **một document** `SCP-001` trong `scp`, còn mỗi bản đề xuất là một document trong collection `scp_proposals`, nối với document cha bằng trường `item_number` (tham chiếu). Khi cần xem cả hai thì dùng `$lookup` (menu 14).

- MongoDB **không có khóa ngoại**, nên "nối" chỉ là quy ước giữa hai collection. Vì vậy code tự kiểm tra SCP cha tồn tại trước khi thêm bản đề xuất (menu 15), và tự xóa các bản con khi xóa SCP cha (menu 10, 11, 12) để không để lại dữ liệu mồ côi.
- Unique index `(item_number, title)` trên `scp_proposals` chống thêm trùng và cũng giúp `$lookup` theo `item_number` nhanh hơn.
- Mục "Keter Duty" trong danh sách gốc không có bút danh và link nên hai trường này không được lưu.
- Link đề xuất giữ nguyên theo danh sách gốc (miền `scp-wiki.wdfiles.com`).
- Cách còn lại là lồng bản đề xuất vào một mảng trong chính document SCP-001 (embedding, dùng `$push`/`$pull`/`$elemMatch`). Cách đó cho phép đọc bằng một truy vấn nhưng khó truy vấn từng bản đề xuất riêng.

## Lưu ý dữ liệu

- SCP-023, SCP-024, SCP-047 chưa có `object_class` (để `null`) vì không tải được trang wiki, cần điền tay. Có thể dùng menu 7 để tìm và menu 8 để cập nhật.
- Một số mục có phân loại đặc biệt, giữ nguyên theo trang wiki, nên đối chiếu lại: SCP-040 (Anomalous Human), SCP-048 (None, see description), SCP-066 (Safe-prodest Euclid-impetus), SCP-086 (Safe Euclid Safe), SCP-091 (Anomalous Safe). SCP-046 và SCP-089 chỉ ghi phân loại chính (Euclid).
- SCP-029 và SCP-050 bị bỏ vì chỉ là trang giữ chỗ (staff placeholder).
- Nội dung SCP Foundation theo giấy phép CC BY-SA 3.0, nên giữ `source_url` để ghi nguồn.

## Xem dữ liệu trực tiếp trong MongoDB

```bash
docker exec -it mongodb mongosh -u admin -p changeme123 --authenticationDatabase admin scp_db
> db.scp.find({object_class: "Keter"})
> db.scp_proposals.countDocuments({item_number: "SCP-001"})
> db.scp.aggregate([{ $match: {item_number: "SCP-001"} }, { $lookup: {from: "scp_proposals", localField: "item_number", foreignField: "item_number", as: "proposals"} }])
```
