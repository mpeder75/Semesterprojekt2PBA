using BasketService.api.Interfaces;
using BasketService.api.Messaging.Context;
using BasketService.api.Messaging.Envelopes;

namespace BasketService.api.Messaging.Processors;

// Tager imod en modtaget besked (kuvert) og fører den gennem: deserialisering -> handler -> evt. reply
// EIP: Service Activator – forbinder messaging-laget med service-logikken (handlerne)
public sealed class BasketMessageProcessor : IBasketMessageProcessor
{
    // Finder den rigtige deserializer ud fra beskedtypen i kuverten
    // EIP: Message Translator (JSON -> domæneobjekt)
    private readonly IBasketMessageDeserializerResolver _messageDeserializerResolver;
    // Sender den deserialiserede besked videre til den handler der håndterer den
    // EIP: Message Dispatcher – vælger handler ud fra beskedtypen
    private readonly IBasketMessageDispatcher _messageDispatcher;
    // Laver reply-objektet om til JSON før det sendes
    // EIP: Message Translator (domæneobjekt -> JSON)
    private readonly IBasketMessageSerializer _messageSerializer;
    // Publicerer reply'en tilbage til afsenderens reply-kø
    // EIP: Return Address – sender til den kø, som afsenderen har angivet i ReplyTo
    private readonly IBasketRabbitMQReplyProducer _replyProducer;

    // Afhængighederne injiceres via DI
    public BasketMessageProcessor(
        IBasketMessageDeserializerResolver basketMessageDeserializerResolver,
        IBasketMessageDispatcher basketMessageDispatcher,
        IBasketMessageSerializer basketMessageSerializer,
        IBasketRabbitMQReplyProducer basketRabbitMQReplyProducer)
    {
        _messageDeserializerResolver = basketMessageDeserializerResolver;
        _messageDispatcher = basketMessageDispatcher;
        _messageSerializer = basketMessageSerializer;
        _replyProducer = basketRabbitMQReplyProducer;
    }

    // Envejsbeskeder (fire-and-forget): ingen reply sendes tilbage
    // EIP: Event Message / Command Message (uden reply)
    public async Task ProcesMessageAsync(BasketMessageEnvelope envelope, CancellationToken cancellationToken = default)
    {
        // Fejl tidligt hvis kuverten mangler
        ArgumentNullException.ThrowIfNull(envelope);

        // Kuvert (JSON + type) -> konkret beskedobjekt
        var message = _messageDeserializerResolver.Deserialize(envelope);

        // Lad den matchende handler udføre arbejdet
        await _messageDispatcher.DispatchMessageAsync(message, cancellationToken);
    }

 
    public async Task ProcessRequestAsync(BasketMessageEnvelope envelope, 
        BasketReplyContext replyContext, CancellationToken cancellationToken = default)
    {
               ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(replyContext);

        // 1. Kuvert -> konkret request objekt
        var message = _messageDeserializerResolver.Deserialize(envelope);

        // 2. Kør handleren
        var reply = await _messageDispatcher.DispatchRequestAsync(message, cancellationToken)
        ??
        throw new InvalidOperationException($"Message handler for {message.GetType().Name} returned no reply.");

        // 3. Reply -> JSON
        var payload = _messageSerializer.Serialize(reply);
        var replyType = reply.GetType().Name;

        // 4. Reply pakkes ned i kuvert
        var body = BasketReplyEnvelope.IsCheckoutRequest(envelope)
            ? BasketReplyEnvelope.Build(envelope, replyContext, replyType, payload)
            : payload;

        // 5. Send reply til reply queue
        await _replyProducer.PublishAsync(
            body,
            replyType,
            replyContext,
            cancellationToken);
    }
}
