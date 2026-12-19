using System.Text;
using System.Text.Json;
using Library.Shared.Events;
using RabbitMQ.Client;

namespace Library.API.Services;

public class RabbitMqPublisher(IConfiguration configuration, ILogger<RabbitMqPublisher> logger)
{
    public async Task PublishReservationCreatedAsync(ReservationCreatedEvent message, CancellationToken cancellationToken = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            Port = int.Parse(configuration["RabbitMQ:Port"] ?? "5672"),
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest"
        };

        var queueName = configuration["RabbitMQ:QueueName"] ?? "reservation-created";

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
        var properties = new BasicProperties
        {
            Persistent = true,
            CorrelationId = message.CorrelationId
        };

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(cancellationToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

                await channel.QueueDeclareAsync(
                    queue: queueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: cancellationToken);

                await channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: queueName,
                    mandatory: false,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: cancellationToken);

                logger.LogInformation(
                    "[CorrelationId: {CorrelationId}] Published ReservationCreatedEvent for ReservationId: {ReservationId}",
                    message.CorrelationId,
                    message.ReservationId);
                return;
            }
            catch (RabbitMQ.Client.Exceptions.BrokerUnreachableException ex) when (attempt < 3)
            {
                logger.LogWarning(ex,
                    "[CorrelationId: {CorrelationId}] RabbitMQ unavailable. Retry {Attempt}/3 after 2 seconds",
                    message.CorrelationId,
                    attempt);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }

        throw new InvalidOperationException(
            $"Could not publish reservation {message.ReservationId} after 3 attempts.");
    }
}