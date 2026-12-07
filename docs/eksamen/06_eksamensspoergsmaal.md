# 06 · Pr. eksamensspørgsmål

> For hvert spørgsmål: (1) hvad i projektet passer til del A og B, (2) 2–3 kodeuddrag til slides
> (maks. ~20 linjer) med én sætning om, hvad de viser, (3) 10 sandsynlige spørgsmål med korte svar og fil:linje.
> Kodeuddrag er kopieret fra arbejdskopien; "…" markerer udeladte linjer.

---

## Spørgsmål 1

**A (SS):** Principper i microservices, forskel fra monolitten, fordele/ulemper, og påvirkning af
systemintegrationsprocessen. **B (SI):** Integrationsteknikker mellem microservices; messaging og
message channels.

### 1.1 Hvad i projektet passer

**Del A**

- *Før:* én proces, én database (`src/Infrastructure/Data/CatalogContext.cs:14-20`: kurv, katalog og
  ordrer i samme `DbContext`), checkout som ét synkront metodekald (`src/ApplicationCore/Services/OrderService.cs:30-52`).
- *Efter:* fire services med egen database (2.1–2.4), uafhængig deploy (seks workflows, afsnit 7),
  bounded contexts (Ordering, Basket, Catalog, Inventory), information hiding (DTO'er, ingen delte projekter).
- Fordele, der kan vises: uafhængig deploy og test (path filters), fejlisolation (circuit breaker pr.
  cluster; Basket nede stopper ikke kataloget), teknologifrihed (Inventory på net10.0).
- Ulemper, der kan vises: distribueret konsistens kræver en **saga** (692 linjers Process Manager i
  stedet for én transaktion), data i to kopier (katalog/kurv/ordrer), flere fejlscenarier (afsnit 3.3),
  sværere test (ingen E2E), flere pipelines og secrets.
- Påvirkning af integrationsprocessen: kontrakter skal aftales eksplicit (gruppens kuvertformat,
  ingen delt kode → feltnavnefejl, som gruppen har haft); Strangler Fig gør, at integrationen sker
  gradvist bag feature-flags.

**Del B**

- Integrationsteknikker i projektet: **HTTP request/response** (Web → Order/Basket, BlazorAdmin →
  gateway), **asynkron messaging** (RabbitMQ mellem Order og Basket/Catalog/Inventory), **API Gateway**
  (YARP). Ikke brugt: delt database (bevidst fravalgt), fil-overførsel, RPC.
- Message channels: Point-to-Point-køer pr. modtager, Dead Letter Channel, Guaranteed Delivery
  (afsnit 4 og 5.1).

### 1.2 Kodeuddrag til slides

**Uddrag 1 – "før": én DbContext for tre domæner** (`src/Infrastructure/Data/CatalogContext.cs:14-20`)

```csharp
public DbSet<Basket> Baskets { get; set; }
public DbSet<CatalogItem> CatalogItems { get; set; }
public DbSet<CatalogBrand> CatalogBrands { get; set; }
public DbSet<CatalogType> CatalogTypes { get; set; }
public DbSet<Order> Orders { get; set; }
public DbSet<OrderItem> OrderItems { get; set; }
public DbSet<BasketItem> BasketItems { get; set; }
```
*Viser monolittens delte database – grunden til, at database-per-service var projektets centrale udfordring.*

**Uddrag 2 – "efter": Order publicerer til en kø** (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-76`, forkortet)

```csharp
var channelOptions = new CreateChannelOptions(
    publisherConfirmationsEnabled: true,
    publisherConfirmationTrackingEnabled: true);
await using var channel = await _connection.CreateChannelAsync(channelOptions, cancellationToken);

await channel.QueueDeclareAsync(queue: queue, durable: true, exclusive: false,
    autoDelete: false, arguments: null, cancellationToken: cancellationToken);

var properties = new BasicProperties
{
    ContentType = "application/json", Type = messageType,
    MessageId = envelope.MessageId.ToString(), CorrelationId = correlationId.ToString(),
    ReplyTo = CheckoutQueues.Replies, DeliveryMode = DeliveryModes.Persistent
};
await channel.BasicPublishAsync(exchange: string.Empty, routingKey: queue, mandatory: true,
    basicProperties: properties, body: body, cancellationToken: cancellationToken);
```
*Viser asynkron integration via en Point-to-Point Channel med Guaranteed Delivery, Return Address og Correlation Identifier.*

**Uddrag 3 – kønavnene = kanalerne** (`src/OrderService.api/Messages/CheckoutQueues.cs:6-19`) – se 2.1.4.
*Viser alle kanaler i checkout ét sted: tre request-kanaler, én reply-kanal og dead letter.*

### 1.3 Sandsynlige spørgsmål

| # | Spørgsmål | Kort svar | Kode |
|---|---|---|---|
| 1 | Hvad er forskellen på monolitten og jeres løsning? | Monolitten har én database og ét synkront checkout-kald; vi har fire services med egen database, og checkout er en asynkron saga over RabbitMQ | `CatalogContext.cs:14-20` vs. `CheckoutProcessManager.cs:22` |
| 2 | Hvorfor database-per-service? | Så hver service kan ændre sit skema og deployes uafhængigt; prisen er distribueret konsistens | `src/OrderService.api/Program.cs:16-20` |
| 3 | Hvordan undgår I at Order afhænger af Catalogs data efter checkout? | Snapshot af navn/pris/billede på ordrelinjen (Value Object) | `Entities/OrderAggregate/CatalogItemOrdered.cs:5-20`; `CheckoutProcessManager.cs:244` |
| 4 | Hvilke integrationsteknikker bruger I? | HTTP udefra og Web→service; RabbitMQ mellem services; API Gateway foran | `src/Web/Configuration/ConfigureWebServices.cs:22-43`; `CheckoutQueues.cs` |
| 5 | Hvorfor messaging og ikke HTTP mellem Order og Basket? | Tidsmæssig afkobling: beskeden venter i køen, hvis Basket er nede; ingen kæde af synkrone kald | `CheckoutRequestProducer.cs:48-55`; 3.3.1 |
| 6 | Hvilken kanaltype? | Point-to-Point via default exchange; ingen pub-sub, fordi Order kommanderer bestemte modtagere | `CheckoutRequestProducer.cs:70-72` |
| 7 | Hvad er ulempen ved jeres opdeling? | Data findes to steder (katalog/kurv/ordrer), og en fejl kan efterlade en checkout i en mellemtilstand | 2.3.5; 3.3 |
| 8 | Hvordan påvirker det integrationsprocessen? | Kontrakter skal aftales og testes; vi har fire separate kuvertklasser uden contract tests | 4.12; 11 punkt 4 |
| 9 | Hvad er en bounded context hos jer? | Fx Ordering: *Order* betyder en bekræftet handel med prissnapshot, ikke en kurv | 2.1.1 |
| 10 | Kan services deployes uafhængigt? | Ja, ét workflow pr. service med path filters | `.github/workflows/order.yml:3-10` |

---

## Spørgsmål 2

**A:** Som 1A. **B (SI):** Identificér og beskyt mod sikkerhedsproblemer i messaging-systemer –
eksempler fra projektet.

### 2.1 Hvad i projektet passer

- **Del A:** som spørgsmål 1.
- **Del B:** afsnit 9. Trusler og status: broker-adgang (guest lokalt, én CloudAMQP-URI i Azure), TLS
  (`amqps://` i Azure), ingen bruger/rettigheder pr. service, ingen signering, validering af indkommende
  beskeder (whitelist af typer, Inventorys kuvert-validering), poison messages (nack uden requeue + DLQ),
  replay (idempotente handlers + correlation), hemmeligheder (ingen egne prod-secrets i git; arvede
  demo-secrets).

### 2.2 Kodeuddrag til slides

**Uddrag 1 – validering af kuverten** (`src/InventoryService.api/Services/InventoryCheckoutHandler.cs:14-28`)

```csharp
if (request.SchemaVersion != 1 || request.MessageId == Guid.Empty || request.CheckoutId == Guid.Empty
    || request.CorrelationId == Guid.Empty || request.ReplyTo != CheckoutQueues.Replies
    || request.Payload.ValueKind != JsonValueKind.Object)
{
    throw new JsonException("Invalid checkout request envelope.");
}

var (messageType, payload) = request.MessageType switch
{
    "ReserveStock" => await ReserveAsync(ReadPayload<ReserveStockPayload>(request), request.CheckoutId, cancellationToken),
    "ConfirmStockReservation" => await ConfirmAsync(…),
    "ReleaseStockReservation" => await ReleaseAsync(…),
    "GetStockReservationStatus" => await GetStatusAsync(…),
    _ => throw new JsonException($"Unknown inventory request type: {request.MessageType}.")
};
```
*Viser input-validering og en whitelist af beskedtyper – ugyldige beskeder afvises (nack → DLQ) i stedet for at blive behandlet.*

**Uddrag 2 – Order ignorerer beskeder, den ikke venter på** (`src/OrderService.api/Services/CheckoutProcessManager.cs:192-208`)

```csharp
var checkout = await _repository.FirstOrDefaultAsync(new CheckoutProcessByCheckoutIdSpec(envelope.CheckoutId));
if (checkout is null) { return; }

if (checkout.ExpectedCorrelationId != envelope.CorrelationId) { return; }

switch (envelope.MessageType)
{
    case "BasketPrepared" when checkout.State == CheckoutState.AwaitingBasket:
```
*Viser beskyttelse mod replay og forfalskede/forældede replies: en besked skal ramme den rigtige checkout, det forventede CorrelationId og den rigtige tilstand.*

**Uddrag 3 – broker-forbindelse og fallback** (`src/OrderService.api/Program.cs:27-39`)

```csharp
builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        Uri = new Uri(
            builder.Configuration["RabbitMQ:Uri"]
            ??
            "amqp://guest:****@localhost:5672/"),     // (lokal standardkonto – maskeret her)
        ClientProvidedName = "OrderService"
    };
    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});
```
*Viser, at legitimationsoplysninger kommer fra konfiguration (App Setting `RabbitMQ__Uri` i Azure) – og diskussionspunktet om en hardcodet fallback.*

### 2.3 Sandsynlige spørgsmål

| # | Spørgsmål | Kort svar | Kode |
|---|---|---|---|
| 1 | Hvilke brugere bruger services mod RabbitMQ? | Lokalt guest; i Azure én CloudAMQP-URI. Ingen bruger pr. service – det ville jeg tilføje | `Program.cs:32-34` (Order/Basket/Catalog) |
| 2 | Er trafikken krypteret? | I Azure via `amqps://` (TLS); lokalt ikke | 9.1 |
| 3 | Hvor ligger jeres secrets? | Azure App Settings og GitHub Secrets (publish profiles); ingen egne prod-secrets i git | `.github/workflows/order.yml:48` (navn) |
| 4 | Er der committet hemmeligheder? | Kun arvede demo-værdier (SA-password, JWT-legacy-nøgle, Data Protection-nøgle) – burde fjernes og roteres | `AuthorizationConstants.cs:5-11`; `docker-compose.yml:23` |
| 5 | Hvordan håndteres en ugyldig besked? | Inventory: validering → `JsonException` → nack uden requeue → DLQ. Order: parse-fejl → DLQ; forkert correlation → ignoreret | `InventoryCheckoutHandler.cs:14-19`; `OrderCheckoutReplyConsumer.cs:92-99` |
| 6 | Hvad er en poison message, og hvordan beskytter I jer? | En besked, der altid fejler; vi requeuer aldrig, så den kan ikke låse køen | `BasicNackAsync(… requeue: false …)` alle consumers |
| 7 | Kan en angriber sende en falsk "lager bekræftet"? | Teknisk ja, hvis de har broker-adgang, men de skal kende CheckoutId og det aktuelle CorrelationId | `CheckoutProcessManager.cs:201-204` |
| 8 | Kan man få services til at deserialisere vilkårlige typer? | Nej – faste typer via registry/switch, ingen type-navne i JSON | `BasketMessageRegistry.cs:27-37` |
| 9 | Hvordan beskytter I mod replay? | Idempotente handlers på forretningsnøgler + correlation-tjek | 4.10 |
| 10 | Er der auth i gateway og services? | Nej – bevidst "Opsætning A"; gatewayen har kun rate limiting | 9.3; `GatewayRateLimitingExtensions.cs:29-53` |

---

## Spørgsmål 3

**A (SS):** Teststrategi med unit-, integrations- og end-to-end-tests og anvendelse i projektet.
**B (SI):** Message transformation og teststrategier i messaging-systemer.

### 3.1 Hvad i projektet passer

- **Del A:** afsnit 8 – unit (Order ≈ 74, Inventory ≈ 54, Web-klienter 23), integration (gateway ≈ 300
  in-process, Inventory ≈ 61 mod rigtig SQL), E2E kun for monolitten. Diamant i stedet for pyramide.
  Mangler: contract tests, broker-tests, E2E-checkout, Basket/Catalog-tests.
- **Del B – transformation:** Envelope Wrapper (`CheckoutMessageEnvelope`), Message Translator
  (`PayloadAsStringConverter`, payload-DTO → domæne), Content Enricher (Catalog-snapshot), Content
  Filter (`BasketPreparedDTO` uden pris), Canonical Data Model (fælles camelCase-format), Normalizer
  (to payload-formater). **Test i messaging:** logik uden transport (sagaen med spy-producer),
  beskedformat (Inventorys camelCase-test), transport (mangler).

### 3.2 Kodeuddrag til slides

**Uddrag 1 – Content Enricher i sagaen** (`src/OrderService.api/Services/CheckoutProcessManager.cs:225-250`, forkortet)

```csharp
case "CatalogItemsReturned" when checkout.State == CheckoutState.AwaitingCatalog:
    var payloadCatalog = envelope.Payload.Deserialize<CatalogItemsReturnedPayload>(JsonOptions);
    if (payloadCatalog is null) { return; }

    foreach (var line in checkout.Lines)
    {
        var item = payloadCatalog.Items.FirstOrDefault(i => i.CatalogItemId == line.CatalogItemId);
        if (item is null)
        {
            await FailAsync(checkout, $"Catalog does not know item {line.CatalogItemId}.", CheckoutState.ReleasingBasket);
            await AdvanceOrderAsync(checkout.CheckoutId);
            return;
        }
        line.SetCatalogSnapshot(item.Name, item.Price, item.PictureUri);
    }
    checkout.MoveTo(CheckoutState.AwaitingStockReservation);
```
*Viser transformation: kurvlinjer (id + antal) beriges med navn, pris og billede fra Catalog – Content Enricher og Message Translator.*

**Uddrag 2 – Message Translator/Normalizer** (`src/BasketService.api/Messaging/Envelopes/PayloadAsStringConverter.cs:11-22`) – se 5.8 [F].
*Viser, hvordan to afsenderformater (payload som tekst eller objekt) normaliseres til ét.*

**Uddrag 3 – test af sagaens kompensation** (`tests/OrderService.Tests/Services/CheckoutProcessManagerTests.cs:635-652`)
*Testen `FailureTrack_ReleasesStockThenBasketInThatOrderAndEndsInFailed` kører sagaen med en spy-producer og asserter rækkefølgen `ReserveStock`, `ConfirmStockReservation`, `ReleaseStockReservation`, `ReleaseBasketCheckout` – og at `CompleteBasketCheckout` aldrig sendes. Viser test af messaging-logik uden broker.*

### 3.3 Sandsynlige spørgsmål

| # | Spørgsmål | Kort svar | Kode |
|---|---|---|---|
| 1 | Hvordan tester I sagaen? | Unit tests med NSubstitute; produceren er en spy, og vi asserter rækkefølgen af sendte beskeder | `CheckoutProcessManagerTests.cs:45-55` |
| 2 | Tester I mod en rigtig RabbitMQ? | Nej – det er den største mangel; jeg ville bruge Testcontainers | 8.4 |
| 3 | Hvad er en contract test, og har I det? | En test af, at afsender og modtager er enige om formatet; vi har det ikke, kun en implicit i Inventory | `InventoryCheckoutMessagingTests.cs:121-139` |
| 4 | Hvilke integrationstests har I? | Gateway i process (WebApplicationFactory), Inventory mod rigtig SQL incl. concurrency | `InventoryConcurrencyTests.cs:57` |
| 5 | Har I E2E-tests? | Kun monolittens (FunctionalTests); ingen på tværs af services | 8.3 |
| 6 | Hvor transformerer I beskeder? | Kuvert ind/ud, `PayloadAsStringConverter`, payload-DTO'er → domæne, Catalog-snapshot | 5.4 |
| 7 | Hvad er Canonical Data Model hos jer? | Det fælles kuvertformat i camelCase JSON – aftalt, men implementeret i hver service | 4.12 |
| 8 | Hvorfor fjerner Basket prisen? | Content Filter: kun det, Order har brug for, og klientens pris kan ikke stoles på | `BasketPreparedDTO.cs:6-7` |
| 9 | Hvordan tester I timeouts? | `ReconcileStockReleaseAsync` tager "nu" som parameter; gatewayen bruger `FakeTimeProvider` | `CheckoutProcessManagerTests.cs:684-686`; `InventoryGatewayTests.cs:84-137` |
| 10 | Hvad er vigtigst at tilføje? | Contract tests, derefter broker-integrationstests og én E2E-checkout | 8.4 |

---

## Spørgsmål 4

**A (SS):** Build og deployment i microservices vs. monolit, og værktøjer. **B (SI):** Hvordan
systemintegration understøtter integration mellem microservices, fx Pipes and Filters og asynkron messaging.

### 4.1 Hvad i projektet passer

- **Del A:** afsnit 7 – seks GitHub Actions-workflows med path filters, build once → artefakt →
  `azure/webapps-deploy`, publish profiles som secrets, ingen staging/slots, Docker kun til gateway og
  lokal RabbitMQ. Sammenligning monolit vs. microservices: 7.8.
- **Del B:** Pipes and Filters i gatewayens middleware-kæde (`src/ApiGateway/Program.cs:72-102`) og i
  Basket/Catalogs beskedpipeline (consumer → processor → resolver → deserializer → dispatcher → handler
  → serializer → producer); asynkron messaging i sagaen.

### 4.2 Kodeuddrag til slides

**Uddrag 1 – path filter + build once** (`.github/workflows/order.yml:3-34`, forkortet)

```yaml
on:
  push:
    branches: [ "main" ]
    paths:
      - 'src/OrderService.api/**'
      - 'tests/OrderService.Tests/**'
      - '.github/workflows/order.yml'
  workflow_dispatch:
…
    - name: Test
      run: dotnet test ${{ env.TEST_PROJECT }} --configuration Release
    - name: Publish
      run: dotnet publish ${{ env.PROJECT }} --configuration Release --output ./publish
    - uses: actions/upload-artifact@v4
      with:
        name: order
        path: ./publish
```
*Viser uafhængig build/deploy pr. service: kun ændringer i OrderService udløser workflowet, og artefaktet bygges én gang.*

**Uddrag 2 – Pipes and Filters i gatewayen** (`src/ApiGateway/Program.cs:93-102`)

```csharp
app.UseRouting();
app.UseRateLimiter();
app.UseMiddleware<ServiceToggleMiddleware>();
app.UseMiddleware<GatewayCircuitBreakerMiddleware>();
app.UseRequestTimeouts();
app.UseMiddleware<ProxyTimeoutMiddleware>();

app.MapGet("/health/gateway", () => Results.Ok(new { status = "Running" }));
app.MapReverseProxy();
```
*Viser en kæde af uafhængige filtre (rate limit → toggle → circuit breaker → timeout → proxy), hvor rækkefølgen bestemmer adfærden.*

**Uddrag 3 – Pipes and Filters i beskedbehandling** (`src/BasketService.api/Messaging/Processors/BasketMessageProcessor.cs:37-61`)

```csharp
public async Task ProcessRequestAsync(BasketMessageEnvelope envelope, BasketReplyContext replyContext, CancellationToken cancellationToken = default)
{
    var message = _messageDeserializerResolver.Deserialize(envelope);

    var reply = await _messageDispatcher.DispatchRequestAsync(message, cancellationToken)
        ?? throw new InvalidOperationException($"Message handler for {message.GetType().Name} returned no reply.");

    var payload = _messageSerializer.Serialize(reply);
    var replyType = reply.GetType().Name;

    var body = BasketReplyEnvelope.IsCheckoutRequest(envelope)
        ? BasketReplyEnvelope.Build(envelope, replyContext, replyType, payload)
        : payload;

    await _replyProducer.PublishAsync(body, replyType, replyContext, cancellationToken);
}
```
*Viser beskedbehandlingen som en pipeline af små trin: oversæt → dispatch → oversæt tilbage → pak ind → send.*

### 4.3 Sandsynlige spørgsmål

| # | Spørgsmål | Kort svar | Kode |
|---|---|---|---|
| 1 | Hvordan deployer I? | GitHub Actions → `azure/webapps-deploy@v3` med publish profile; én App Service pr. service | `.github/workflows/*.yml` |
| 2 | Build once? | Ja: publish → upload-artifact → download-artifact → deploy; kun ét miljø | 7.3 |
| 3 | Hvorfor path filters? | Så en ændring i én service kun bygger og deployer den | `order.yml:3-10` |
| 4 | Bruger I Docker? | Dockerfile til gatewayen og RabbitMQ i compose lokalt; deploy er kode-deploy, ikke containere | `src/ApiGateway/Dockerfile:1-24`; `docker-compose.rabbitmq.yml` |
| 5 | Hvor kører tests i pipelinen? | `dotnet.yml` tester hele løsningen; Order, Inventory og Gateway har egne test-trin; Basket/Catalog ingen | 7.2.1 |
| 6 | Hvordan beskytter I main? | PR + 1 review, ingen force push; men ingen required status checks | 7.7 |
| 7 | Hvad er forskellen på at deploye en monolit og microservices? | Ét artefakt vs. mange; uafhængighed vs. koordinering af kontrakter | 7.8 |
| 8 | Hvad er Pipes and Filters hos jer? | Gatewayens middleware-kæde og Baskets beskedpipeline | `Program.cs:93-102`; `BasketMessageProcessor.cs:37-61` |
| 9 | Hvordan håndteres DB-skemaer ved deploy? | Hver service kører `Migrate()` ved opstart | `OrderContextSeed.cs:15-18` |
| 10 | Hvad ville du forbedre? | Staging-slot, required status checks, tests for Basket/Catalog, branch-guard på `workflow_dispatch` | 7.9 |

---

## Spørgsmål 5

**A (SI):** Message channels og deres typer; synkron vs. asynkron kommunikation. **B:** Vis i
projektet, hvordan messaging understøtter en microservice-arkitektur med mange små services.

### 5.1 Hvad i projektet passer

- **Del A:** afsnit 4 og 5.1 – Point-to-Point (alle køer), Dead Letter Channel (Order), Guaranteed
  Delivery (durable + persistent + confirms), ikke Publish-Subscribe, ikke Datatype Channel (type i
  kuvert), ikke Invalid Message Channel (samlet med DLQ). Synkron: HTTP (Web → Order start/status,
  BlazorAdmin → Inventory). Asynkron: RabbitMQ i sagaen. Hybrid: **Asynchronous Request-Reply over
  HTTP** (202 + polling).
- **Del B:** Sagaen viser, at fire små services samarbejder uden at kende hinandens adresser eller være
  oppe samtidig; Order kan sende til Basket, selv om Basket er nede (3.3.1).

### 5.2 Kodeuddrag til slides

**Uddrag 1 – kanaler med dead letter** (`src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:55-68`) – se 4.7.
*Viser en durable reply-kanal, der sender fejlede beskeder til en Dead Letter Channel.*

**Uddrag 2 – asynkron start, 202 Accepted** (`src/OrderService.api/Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs:52-71`)

```csharp
var checkoutProcess = new CheckoutProcess(checkoutId, request.BasketId, request.BuyerId, address);
await checkoutRepository.AddAsync(checkoutProcess);

// Tag første trin i flowet (AwaitingBasket -> AwaitingCatalog)
await manager.AdvanceOrderAsync(checkoutId);

return AcceptedResponse(request, checkoutProcess.CheckoutId);
…
private static IResult AcceptedResponse(StartCheckoutRequest request, Guid checkoutId)
{
    var response = new StartCheckoutResponse(request.CorrelationId())
    {
        CheckoutId = checkoutId,
        StatusUrl = $"/api/orders/checkouts/{checkoutId}"
    };
    return Results.Accepted(response.StatusUrl, response);
}
```
*Viser overgangen fra synkron HTTP til asynkron behandling: klienten får straks 202 + en status-URL i stedet for at vente på hele sagaen.*

**Uddrag 3 – prefetch og manuel ack** (`src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:34-50`)

```csharp
await channel.QueueDeclareAsync(CheckoutQueues.Inventory, durable: true, exclusive: false,
    autoDelete: false, cancellationToken: stoppingToken);
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false,
    cancellationToken: stoppingToken);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    if (await ProcessAsync(delivery, producer, stoppingToken))
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
    else
        await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false,
            cancellationToken: stoppingToken);
};
await channel.BasicConsumeAsync(CheckoutQueues.Inventory, autoAck: false, consumer: consumer,
    cancellationToken: stoppingToken);
```
*Viser Event-Driven Consumer med fair dispatch (prefetch 1), manuel ack (at-least-once) og nack uden requeue.*

### 5.3 Sandsynlige spørgsmål

| # | Spørgsmål | Kort svar | Kode |
|---|---|---|---|
| 1 | Hvilke kanaltyper bruger I? | Point-to-Point, Dead Letter Channel, Guaranteed Delivery | 5.1 |
| 2 | Hvorfor ikke Publish-Subscribe? | Sagaen er orkestreret – Order sender kommandoer til bestemte modtagere; ingen events | 1.7 |
| 3 | Hvornår bruger I synkron kommunikation? | Når brugeren skal have svar nu: start/status af checkout, admin-CRUD, lager-admin | 3.4.3–3.4.4 |
| 4 | Er start af checkout synkron eller asynkron? | Begge: synkron HTTP-request, men 202 + polling = asynkron request-reply | `StartCheckoutEndpoint.cs:62-71` |
| 5 | Hvad sker der, hvis Basket er nede? | Beskeden venter i den durable kø; efter 2 min annulleres og kompenseres checkouten | 3.3.1 |
| 6 | Hvad betyder prefetch 1? | Højst én unacked besked pr. consumer → fair dispatch mellem flere instanser | `BasketRabbitMqRequestConsumer.cs:30-34` |
| 7 | Hvorfor manuel ack? | At-least-once: beskeden går ikke tabt, hvis consumeren crasher midt i | `OrderCheckoutReplyConsumer.cs:90`, `:103-107` |
| 8 | Hvad er forskellen på durable og persistent? | Durable = køen overlever genstart; persistent = beskeden skrives til disk | `CheckoutRequestProducer.cs:49-55`, `:66` |
| 9 | Hvad er publisher confirms? | Brokeren bekræfter modtagelsen; uden det ved afsenderen ikke, om beskeden nåede frem | `CheckoutRequestProducer.cs:42-46` |
| 10 | Hvordan hjælper messaging mange små services? | Tidsmæssig afkobling, ingen direkte adresser, buffer ved belastning, mulighed for competing consumers | 4.6 |

---

## Spørgsmål 6

**A (SS):** Identificere og prioritere domæner til opdeling (incremental migration, decomposition by
layer) og servicegrænser. **B (SI):** Hvordan message routing sikrer effektiv integration.

### 6.1 Hvad i projektet passer

- **Del A:** Strangler Fig / incremental migration: gateway foran monolitten, catch-all til monolitten
  og flag pr. service (2.5); rækkefølge Catalog (mest læsning) → Order (skrivning + forretningslogik) →
  Basket/Inventory (`CLAUDE.md`; git-tidslinje 12.6). Servicegrænser efter domæne (bounded context),
  ikke efter lag (decomposition by layer ville fx være "data-service" – fravalgt). Monolittens domæner
  var allerede adskilt i `ApplicationCore/Entities` (BasketAggregate, OrderAggregate, Catalog) – det
  gjorde opdelingen naturlig. Den svære del: data i én `DbContext`.
- **Del B:** Content-Based Router i gatewayen (path/metode, prioritet via `Order`), konfigurationsbaseret
  routing via flag (ServiceRoutingFilter), Process Manager (routing-logik for checkout), Message
  Dispatcher (type → handler i Basket/Catalog), Return Address (svar sendes til `ReplyTo`).

### 6.2 Kodeuddrag til slides

**Uddrag 1 – strangler-routing** (`src/ApiGateway/ServiceRoutingSelection.cs:9-19` + `ServiceRoutingFilter.cs:18-34`) – se 2.5.3 og 5.8 [J].
*Viser, hvordan én konfigurationskontakt pr. service flytter trafik fra monolitten til den nye service – og (for Catalog) tilbage igen.*

**Uddrag 2 – strangler-kontakten i Web** (`src/Web/Pages/Basket/Checkout.cshtml.cs:78-86`) – se 2.6.1.
*Viser incremental migration på skrivesiden: ny saga og gammel monolit-checkout side om side bag ét flag.*

**Uddrag 3 – Process Manager som router** (`src/OrderService.api/Services/CheckoutProcessManager.cs:58-74`)

```csharp
while (true)
{
    switch (checkout.State)
    {
        case CheckoutState.AwaitingBasket:
            if (!await HandleAwaitingBasketAsync(checkout)) { return; }
            break;
        case CheckoutState.AwaitingCatalog:
            if (!await HandleAwaitingCatalogAsync(checkout)) { return; }
            break;
        case CheckoutState.AwaitingStockReservation:
            if (!await HandleAwaitingStockReservationAsync(checkout)) { return; }
            break;
        …
```
*Viser, at ruten (Basket → Catalog → Inventory → Basket) ligger i Process Managerens tilstand – ikke i beskeden (Routing Slip) og ikke spredt ud over services (koreografi).*

### 6.3 Sandsynlige spørgsmål

| # | Spørgsmål | Kort svar | Kode |
|---|---|---|---|
| 1 | Hvordan valgte I rækkefølgen af services? | Catalog først (mest læsning, mindst risiko), så Order (skrivning/logik), så Basket og Inventory | 12.6; `CLAUDE.md` |
| 2 | Hvad er Strangler Fig konkret hos jer? | Gatewayens catch-all til monolitten + routes med højere prioritet til nye services bag flag | `src/ApiGateway/appsettings.json:140-145`, `:50-123` |
| 3 | Kan I rulle tilbage? | Catalog: ja (fallback til PublicApi). Order: Web-flag `UseOrderService=false` bruger monolittens checkout | `ServiceRoutingSelection.cs:9-10`; `Checkout.cshtml.cs:78-86` |
| 4 | Hvorfor ikke decomposition by layer? | Det giver services, der skal kaldes sammen for hver funktion; domæne-opdeling giver høj kohæsion og lav kobling | 1.5 |
| 5 | Hvordan fandt I servicegrænserne? | Monolittens aggregates (Basket, Order, Catalog) var allerede adskilt; ingen DB-FK mellem dem | `CatalogContext.cs:14-20`; 2.6.3 |
| 6 | Hvad var sværest at skille ad? | Data: tre domæner i én DbContext og ét checkout-kald, der læste dem alle | `ApplicationCore/Services/OrderService.cs:30-52` |
| 7 | Hvordan router gatewayen? | Path + metode, prioritet med `Order`; flag sætter cluster ved opstart | 2.5.2–2.5.3 |
| 8 | Er det en Content-Based Router? | Ja, på request-URL og metode (ikke body) | `appsettings.json:23-146` |
| 9 | Hvordan routes et reply tilbage? | Return Address: `ReplyTo` i request; Basket/Catalog sender dertil | `BasketRabbitMqRequestConsumer.cs:56-58` |
| 10 | Hvordan finder Basket den rigtige handler? | Message Dispatcher: type-streng → CLR-type (registry) → adapter → handler | `BasketMessageDispatcher.cs:34-55` |
