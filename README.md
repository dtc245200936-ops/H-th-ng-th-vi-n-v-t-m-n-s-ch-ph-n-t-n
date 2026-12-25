# Hệ thống Thư viện và Đặt mượn sách phân tán (Đề tài 20)

Hệ thống cho phép người dùng tra cứu sách, gửi yêu cầu đặt mượn và theo dõi trạng thái xử lý bất đồng bộ qua RabbitMQ.

## Kiến trúc hệ thống

```text
Client -> Library.API -> RabbitMQ -> Reservation.Worker -> PostgreSQL
```

## Chạy toàn bộ hệ thống bằng Docker Compose

Yêu cầu: Docker Desktop hoặc Docker Engine.

1. Mở Docker Desktop và đợi trạng thái `Engine running`.
2. Mở terminal tại thư mục chứa file `docker-compose.yml`.
3. Chạy lệnh sau để build và khởi động toàn bộ hệ thống ở chế độ nền:

```bash
docker compose up --build -d
```

4. Kiểm tra các container đang chạy:

```bash
docker compose ps
```

Các container cần có trạng thái `Up` hoặc `running`:

- `library-api`
- `reservation-worker`
- `postgres-db`
- `rabbitmq`

5. Nếu Docker Desktop chưa hiện container mới, nhấn nút refresh trong Docker Desktop.

6. Mở giao diện web:

```text
http://localhost:8080/
```

Sau khi các service khởi động:

- Giao diện web và API: http://localhost:8080
- RabbitMQ Management: http://localhost:15672
- PostgreSQL: `localhost:5433`

Tài khoản RabbitMQ mặc định: `guest` / `guest`.

Các service giao tiếp qua Docker network `library-network` bằng tên service:

- `postgres-db`
- `rabbitmq`
- `library-api`
- `reservation-worker`

Để dừng toàn bộ hệ thống:

```bash
docker compose down
```

## Chạy API trực tiếp trong môi trường phát triển

```bash
dotnet run --project src/Library.API/Library.API.csproj --launch-profile http
```

API sẽ chạy tại http://localhost:5159. PostgreSQL và RabbitMQ vẫn cần được khởi động,
ví dụ bằng `docker compose up postgres-db rabbitmq`.

## Cập nhật trạng thái đặt mượn

`PATCH /reservations/{id}/status`

Request:

```json
{
  "status": "Borrowed"
}
```

Các trạng thái được hỗ trợ: `Pending`, `Reserved`, `Rejected`, `Borrowed`, `Returned`.

Luồng chuyển trạng thái hợp lệ:

```text
Pending -> Reserved -> Borrowed -> Returned
Pending -> Rejected
```

Khi chuyển sang `Reserved`, API giảm số bản khả dụng. Khi chuyển sang `Returned`, API tăng lại số bản khả dụng.

## API chức năng 1-7

| Method | Endpoint | Chức năng |
|---|---|---|
| GET | `/books` | Danh sách sách |
| GET | `/books/{id}` | Chi tiết sách |
| GET | `/books/{id}/availability` | Số bản khả dụng |
| POST | `/reservations` | Tạo yêu cầu đặt mượn |
| GET | `/reservations/{id}` | Tra cứu trạng thái yêu cầu |
| GET | `/users/{userId}/reservations` | Danh sách yêu cầu của người dùng |
| PATCH | `/reservations/{id}/status` | Cập nhật trạng thái |

Giao diện web có phần **Tra cứu trạng thái yêu cầu đặt mượn** để gọi
`GET /reservations/{id}` và hiển thị trạng thái, sách, ghi chú, thời gian tạo
và thời gian cập nhật của yêu cầu.

Request tạo yêu cầu:

```json
{
  "userId": "11111111-1111-1111-1111-111111111111",
  "bookId": "aaaa1111-1111-1111-1111-111111111111"
}
```