using System.Text.Json;
using OrderService.api.Interfaces;
using OrderService.api.Messages;
using RabbitMQ.Client;

namespace OrderService.api.Producers;

public class CheckoutRequestProducer : ICheckoutRequestProducer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IConnection _connection;

    public CheckoutRequestProducer(IConnection connection)
    {
        _connection = connection;
    }

    public async Task SendAsync( string queue, string messageType, Guid checkoutId,
        Guid correlationId,
        object payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);
        ArgumentException.ThrowIfNullOrWhiteSpace(messageType);
        ArgumentNullException.ThrowIfNull(payload);

        // 1. Pak beskeden i en fælles kuvert (id'er, type og payload) Envelope Wrapper pattern
        var envelope = new CheckoutMessageEnvelope
        {
            MessageId = Guid.NewGuid(),
            CheckoutId = checkoutId,
            CorrelationId = correlationId,
            MessageType = messageType,
            SentAtUtc = DateTimeOffset.UtcNow,
            ReplyTo = CheckoutQueues.Replies,
            Payload = JsonSerializer.SerializeToElement(payload, payload.GetType(), JsonOptions)
        };

        var body = JsonSerializer.SerializeToUtf8Bytes(envelope, JsonOptions);

        // 2. Åbn kanal med publisher confirms: RabbitMQ bekræfter, at beskeden er modtaget
        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        await using var channel = await _connection.CreateChannelAsync(channelOptions, cancellationToken);

        // 3. Sørg for at køen findes (durable), så beskeden bliver liggende, selv hvis modtageren er nede
        await channel.QueueDeclareAsync(
            queue: queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        // 4. Beskedens egenskaber: CorrelationId + ReplyTo til svaret, 
        //Persistent så den overlever en genstart
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            Type = messageType,
            MessageId = envelope.MessageId.ToString(),
            CorrelationId = correlationId.ToString(),
            ReplyTo = CheckoutQueues.Replies,
            DeliveryMode = DeliveryModes.Persistent
        };

        // 5. Send direkte til køen (standard-exchange); mandatory giver fejl, hvis ingen kø modtager den
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: queue,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }
}
