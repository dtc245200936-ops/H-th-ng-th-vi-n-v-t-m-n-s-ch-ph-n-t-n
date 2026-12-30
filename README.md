# Hệ thống Thư viện và Đặt mượn sách phân tán (Đề tài 20)

Hệ thống cho phép người dùng tra cứu sách, gửi yêu cầu đặt mượn và theo dõi trạng thái xử lý bất đồng bộ qua RabbitMQ.

## Kiến trúc hệ thống

```text
Client -> Library.API -> RabbitMQ -> Reservation.Worker -> PostgreSQL
```

## Hướng dẫn chạy dự án

### Yêu cầu

- Docker Desktop hoặc Docker Engine.
- Docker Compose v2 (`docker compose`, không dùng `docker-compose`).
- Nếu chạy API trực tiếp bằng .NET, cần .NET SDK 10.

### Chạy hoặc khôi phục toàn bộ dự án

1. Mở Docker Desktop và đợi trạng thái `Engine running`.
2. Mở terminal tại thư mục `DistributedLibrary`, nơi có file `docker-compose.yml`.
3. Chọn lệnh theo tình huống:

| Tình huống | Lệnh |
|---|---|
| Lần đầu chạy | `docker compose up -d --build` |
| Đã sửa source code API hoặc worker | `docker compose up -d --build` |
| Đã chạy `docker compose down`, source code chưa thay đổi | `docker compose up -d` |
| Đã chạy `docker compose down`, source code đã thay đổi | `docker compose up -d --build` |
| Đã chạy `docker compose stop` | `docker compose start` |

Nếu source code chưa thay đổi nhưng image hiện có không chạy được, có thể dùng lại `docker compose up -d --build` để rebuild.

Sau khi chạy, kiểm tra container:

```bash
docker compose ps -a
```

Các service cần có trạng thái `Up`:

- `postgres-db`
- `rabbitmq`
- `library-api`
- `reservation-worker`

`postgres-db` và `rabbitmq` cần có trạng thái `healthy`.

Kiểm tra API:

```bash
curl.exe http://localhost:8080/health
```

Kết quả mong đợi:

```json
{"status":"Healthy","service":"Library.API"}
```

Mở giao diện web:

```text
http://localhost:8080/
```

Các địa chỉ sau khi chạy:

- Giao diện web và API: http://localhost:8080
- Health check API: http://localhost:8080/health
- RabbitMQ Management: http://localhost:15672
- PostgreSQL: `localhost:5433`

Tài khoản RabbitMQ mặc định: `guest` / `guest`.

### Xem log khi lỗi

Xem log toàn bộ service:

```bash
docker compose logs
```

Xem log theo thời gian thực:

```bash
docker compose logs -f
```

Xem log của một service:

```bash
docker compose logs -f library-api
docker compose logs -f reservation-worker
docker compose logs -f postgres-db
docker compose logs -f rabbitmq
```

### Dừng dự án

#### Chỉ dừng container, giữ container trong Docker Desktop

```bash
docker compose stop
```

Container vẫn hiện trong Docker Desktop với trạng thái `Exited`. Chạy lại:

```bash
docker compose start
```

Hoặc:

```bash
docker compose up -d
```

#### Dừng và xóa container/network, giữ dữ liệu PostgreSQL

```bash
docker compose down
```

Container sẽ biến mất khỏi Docker Desktop. Network của compose project cũng bị xóa. Volume `postgres_data` vẫn còn nên dữ liệu PostgreSQL được giữ lại.

Sau `docker compose down`, quay lại phần **Chạy hoặc khôi phục toàn bộ dự án** và chọn lệnh theo tình huống.

#### Reset toàn bộ database

```bash
docker compose down -v
```

Cảnh báo: `-v` xóa volume `postgres_data`, nên dữ liệu PostgreSQL hiện có bị mất. Chỉ dùng khi muốn reset database về trạng thái ban đầu.

### Chạy API trực tiếp trong môi trường phát triển

Chỉ cần PostgreSQL và RabbitMQ bằng Docker:

```bash
docker compose up -d postgres-db rabbitmq
```

Sau đó chạy API từ thư mục `DistributedLibrary`:

```bash
dotnet run --project src/Library.API/Library.API.csproj --launch-profile http
```

API trực tiếp chạy tại:

```text
http://localhost:5159
```

Khi chạy trực tiếp, API dùng `appsettings.json` với PostgreSQL tại `localhost:5433` và RabbitMQ tại `localhost:5672`. Worker không được khởi động bằng lệnh `dotnet run` trên API; nếu muốn kiểm tra luồng RabbitMQ, cần chạy worker riêng:

```bash
dotnet run --project src/Reservation.Worker/Reservation.Worker.csproj
```

Các service trong Docker giao tiếp qua Docker network `library-network` bằng tên service:

- `postgres-db`
- `rabbitmq`
- `library-api`
- `reservation-worker`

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
| GET | `/users/{userId}/reservations?activeOnly=true` | Danh sách sách đang đặt hoặc đang mượn |
| PATCH | `/reservations/{id}/status` | Cập nhật trạng thái |

Giao diện web có phần **Tra cứu trạng thái yêu cầu đặt mượn** để gọi
`GET /reservations/{id}` và hiển thị trạng thái, sách, ghi chú, thời gian tạo
và thời gian cập nhật của yêu cầu.

Giao diện web cũng có phần **Sách đang đặt hoặc đang mượn của người dùng**
để gọi `GET /users/{userId}/reservations?activeOnly=true`. Khi `activeOnly=true`,
API chỉ trả các yêu cầu có trạng thái `Reserved` hoặc `Borrowed`.

Request tạo yêu cầu:

```json
{
  "userId": "11111111-1111-1111-1111-111111111111",
  "bookId": "aaaa1111-1111-1111-1111-111111111111"
}
```