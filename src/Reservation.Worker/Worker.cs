using System.Text;
using System.Text.Json;
using Library.Shared.Data;
using Library.Shared.Enums;
using Library.Shared.Events;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Reservation.Worker;

public class Worker(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            Port = int.Parse(configuration["RabbitMQ:Port"] ?? "5672"),
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest"
        };

        var queueName = configuration["RabbitMQ:QueueName"] ?? "reservation-created";

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var body = ea.Body.ToArray();
            var json = Encoding.UTF8.GetString(body);
            var message = JsonSerializer.Deserialize<ReservationCreatedEvent>(json);

            if (message is not null)
            {
                await ProcessReservationAsync(message, stoppingToken);
            }

            await channel.BasicAckAsync(deliveryTag: ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        };

        await channel.BasicConsumeAsync(
            queue: queueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("Reservation.Worker dang lang nghe tren queue '{QueueName}'...", queueName);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task ProcessReservationAsync(ReservationCreatedEvent message, CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LibraryDbContext>();

        var reservation = await db.Reservations
            .FirstOrDefaultAsync(r => r.Id == message.ReservationId, stoppingToken);

        if (reservation is null || reservation.Status != ReservationStatus.Pending)
            return;

        var book = await db.Books
            .FirstOrDefaultAsync(b => b.Id == message.BookId, stoppingToken);

        if (book is not null && book.AvailableCopies > 0)
        {
            book.AvailableCopies -= 1;
            reservation.Status = ReservationStatus.Reserved;
            reservation.Note = "Dat muon thanh cong";
            reservation.UpdatedAt = DateTime.UtcNow;

            logger.LogInformation("[CorrelationId: {CorrelationId}] Reservation {ReservationId} -> Reserved (Con {AvailableCopies} ban)",
                message.CorrelationId, reservation.Id, book.AvailableCopies);
        }
        else
        {
            reservation.Status = ReservationStatus.Rejected;
            reservation.Note = "Tu choi: Sach da het ban kha dung";
            reservation.UpdatedAt = DateTime.UtcNow;

            logger.LogWarning("[CorrelationId: {CorrelationId}] Reservation {ReservationId} -> Rejected (Het sach)",
                message.CorrelationId, reservation.Id);
        }

        await db.SaveChangesAsync(stoppingToken);
    }
}