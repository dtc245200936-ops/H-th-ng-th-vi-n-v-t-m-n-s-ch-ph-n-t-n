# Hệ thống Thư viện và Đặt mượn sách phân tán (Đề tài 20)

Hệ thống cho phép người dùng tra cứu sách, gửi yêu cầu đặt mượn và theo dõi trạng thái xử lý bất đồng bộ qua RabbitMQ.

## Kiến trúc hệ thống

```text
Client -> Library.API -> RabbitMQ -> Reservation.Worker -> PostgreSQL