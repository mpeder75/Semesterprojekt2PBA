using System.Text;
using System.Text.Json;
using OrderService.api.Messages;
using OrderService.api.Services;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OrderService.api.Consumers;

public class OrderCheckoutReplyConsumer : BackgroundService
{
    private const string QueueName = CheckoutQueues.Replies;
    private readonly ILogger<OrderCheckoutReplyConsumer> _logger;
    private readonly IConnection _connection;
    private readonly IServiceScopeFactory _scopeFactory;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public OrderCheckoutReplyConsumer(ILogger<OrderCheckoutReplyConsumer> logger, IConnection connection, IServiceScopeFactory scopeFactory)
    {
        _logger = logger;
        _connection = connection;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // 1. Dead-letter exchange: her havner beskeder, der ikke kan behandles
        await channel.ExchangeDeclareAsync(
            exchange: CheckoutQueues.DeadLetterExchange,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        // 2. Den døde kø og binding til exchangen
        await channel.QueueDeclareAsync(
            queue: CheckoutQueues.RepliesDead,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.QueueBindAsync(
            queue: CheckoutQueues.RepliesDead,
            exchange: CheckoutQueues.DeadLetterExchange,
            routingKey: QueueName,
            arguments: null,
            cancellationToken: stoppingToken);

        // 3. Reply-køen (durable) peger på dead-letter exchangen, så nackede beskeder flyttes til den døde kø
        var queueArguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = CheckoutQueues.DeadLetterExchange,
            ["x-dead-letter-routing-key"] = QueueName
        };

        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: queueArguments,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                // 4. Læs kuverten fra beskeden
                var body = Encoding.UTF8.GetString(ea.Body.ToArray());

                var envelope = JsonSerializer.Deserialize<CheckoutMessageEnvelope>(body, JsonOptions)
                              ?? throw new InvalidOperationException("Empty reply message");

                // 5. Nyt scope pr. besked; Process Manageren tjekker CorrelationId og går til næste trin
                await using var scope = _scopeFactory.CreateAsyncScope();
                var manager = scope.ServiceProvider.GetRequiredService<CheckoutProcessManager>();

                // OrderCheckoutReplyConsumer håndterer alle reply beskeder, og sender dem videre til CheckoutProcessManager
                await manager.HandleReplyAsync(envelope);
                _logger.LogInformation("Reply received: {MessageType} for checkout {CheckoutId}", envelope.MessageType, envelope.CheckoutId);

                // 6. Ack først efter succes: beskeden fjernes fra køen
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process checkout reply {MessageId} with correlation {CorrelationId} and delivery tag {DeliveryTag}",
                    ea.BasicProperties.MessageId, ea.BasicProperties.CorrelationId, ea.DeliveryTag);

                // 7. Fejl: nack uden requeue, så beskeden går til den døde kø
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            }
        };

        // 8. Begynd at lytte; autoAck: false betyder, at vi selv bekræfter hver besked
        await channel.BasicConsumeAsync(
            queue: QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
