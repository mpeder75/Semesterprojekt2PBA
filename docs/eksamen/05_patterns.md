# 05 · Pattern-kort

> Kolonner: **Pattern · Brugt? · Hvor (fil:linje) · Hvordan · Kort kodeuddrag**.
> "Brugt?" er **Ja**, **Delvist** (mønstrets idé er der, men ikke fuldt ud) eller **Nej**. For "Nej"
> står der, hvor der er ledt. Længere kodeuddrag står under tabellerne (markeret med [A], [B] …).
> Stier er relative til repo-roden; linjenumre gælder arbejdskopien.

---

## 5.1 EIP – Message Channels

| Pattern | Brugt? | Hvor | Hvordan | Kort kodeuddrag |
|---|---|---|---|---|
| **Point-to-Point Channel** | **Ja** | `src/OrderService.api/Messages/CheckoutQueues.cs:9-14`; publish `src/OrderService.api/Producers/CheckoutRequestProducer.cs:70-76` | Én kø pr. modtager; default exchange med kønavn som routing key → præcis én consumer får beskeden | `exchange: string.Empty, routingKey: queue` |
| **Publish-Subscribe Channel** | **Nej** | grep efter `ExchangeType.Fanout`/`Topic` og `QueueBindAsync` i `src/`: kun DLX-bindings (`OrderCheckoutReplyConsumer.cs:48-53`, `InventoryCheckoutRequestConsumer.cs:30-31`) | Ingen events, som flere abonnerer på | – |
| **Datatype Channel** | **Nej** | Køerne er pr. *modtager*, ikke pr. *type*: `basket.requests` modtager fire typer (`src/BasketService.api/Messaging/Registry/BasketMessageRegistry.cs:10-25`), `order.checkout.replies` 13 typer | I stedet bærer hver besked sin type (Format Indicator) | – |
| **Invalid Message Channel** | **Nej** (samlet med DLQ) | Order nacker alle fejl ens (`OrderCheckoutReplyConsumer.cs:92-99`); Inventory skelner i log, men samme DLQ (`InventoryCheckoutRequestConsumer.cs:79-92`) | Se 4.8 | – |
| **Dead Letter Channel** | **Ja** (Order) / **Delvist** (Inventory, kræver broker-policy) / **Nej** (Basket, Catalog) | `OrderCheckoutReplyConsumer.cs:30-68`; `InventoryCheckoutRequestConsumer.cs:26-35`; `src/InventoryService.api/README.md:126` | Kø-argument `x-dead-letter-exchange` + nack uden requeue | [A] |
| **Guaranteed Delivery** | **Ja** (Order, Inventory) / **Delvist** (Basket, Catalog: persistent men uden confirms) | `CheckoutRequestProducer.cs:42-67`; `src/InventoryService.api/Producers/InventoryCheckoutReplyProducer.cs:13-24` | Durable kø + `DeliveryModes.Persistent` + publisher confirms | [B] |
| **Channel Adapter** | **Ja** | `src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs:50-64`, `src/CatalogService.api/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:49-63` | Consumer + processor kobler en service, der ikke kender til messaging (`IBasketService`), til en kanal | `var proccessor = scope.ServiceProvider.GetRequiredService<IBasketMessageProcessor>(); await proccessor.ProcessRequestAsync(envelope, replyContext, stoppingToken);` (`BasketRabbitMqRequestConsumer.cs:62-64`) |
| **Messaging Bridge** | **Nej** (i EIP-forstand) | Ingen forbindelse mellem to messaging-systemer (grep efter en anden broker/klient end `RabbitMQ.Client` i csproj: ingen). Web→Basket-"broen" (`src/Web/Services/BasketApiClient.cs:28-67`) er en HTTP-bro mellem to kurv-datamodeller | – | – |
| **Message Bus** | **Delvist** | RabbitMQ + fælles kuvertformat (camelCase JSON, `MessageType`, `CorrelationId`) bruges af fire services | Fælles infrastruktur og fælles "kommandostruktur", men ingen fælles bus-abstraktion eller pub-sub | `public string MessageType { get; set; }` … `public JsonElement Payload { get; set; }` (`src/OrderService.api/Messages/CheckoutMessageEnvelope.cs:11`, `:15`) – samme felter i alle fire kuverter |

## 5.2 EIP – Message Construction

| Pattern | Brugt? | Hvor | Hvordan | Kort kodeuddrag |
|---|---|---|---|---|
| **Command Message** | **Ja** | `CheckoutProcessManager.cs:450-455` (`PrepareBasketForCheckout`), `:527-532` (`ReserveStock`), `:567-572`, `:606-611`, `:643-648`, `:671-676` | Requests i bydeform: "gør dette" | `"ReserveStock", … new ReserveStockPayload { OrderId = orderId, Items = stockLines }` |
| **Document Message** | **Ja** | Replies med data: `CatalogItemsReturned` (`src/OrderService.api/Messages/Catalog/CatalogItemsReturnedPayload.cs:5`), `BasketPrepared` (`Messages/Basket/BasketPreparedPayload.cs:5`) | Overfører data, modtageren bestemmer, hvad den gør | `public List<CatalogItemDto> Items` |
| **Event Message** | **Nej** | Reply-navne er i datid (`StockReserved`), men de sendes point-to-point som svar, ikke som events. grep efter publish uden for reply-producere: kun Orders request-producer | – | – |
| **Request-Reply** | **Ja** | Request: `CheckoutRequestProducer.cs:59-76`; reply: `BasketRabbitMQReplyProducer.cs:41-47`, `CatalogRabbitMQReplyProducer.cs:40-46`, `InventoryCheckoutReplyProducer.cs:26-32`; modtagelse `OrderCheckoutReplyConsumer.cs:72-100` | Asynkront: Order venter ikke i en tråd, men gemmer tilstand og reagerer på reply | [C] |
| **Return Address** | **Ja** (Basket, Catalog) / **Delvist** (Inventory) | Sat: `CheckoutRequestProducer.cs:35` (kuvert) og `:65` (AMQP-property); brugt: `BasketRabbitMqRequestConsumer.cs:56-58`, `CatalogRabbitMQRequestConsumer.cs:55-57`. Inventory validerer kun (`InventoryCheckoutHandler.cs:15`) og sender til hardcodet kø (`InventoryCheckoutReplyProducer.cs:28`) | `ReplyTo` fortæller modtageren, hvor svaret skal hen | `ReplyTo = CheckoutQueues.Replies` |
| **Correlation Identifier** | **Ja** | Genereres pr. request og gemmes: `CheckoutProcessManager.cs:446-448`; tjekkes: `:201-204`; kopieres i reply: `InventoryCheckoutHandler.cs:34`, `BasketReplyEnvelope.cs:19-21` | Matcher reply til det request, Order venter på; gamle/dobbelte replies ignoreres | [D] |
| **Message Sequence** | **Nej** | grep efter `Sequence`, `Position`, `Total` i beskedklasser: ingen. Alle beskeder er små og selvstændige | – | – |
| **Message Expiration** | **Nej** (på broker) / **Delvist** (applikationsdeadline) | grep `Expiration`, `x-message-ttl`: ingen. Deadline: `CheckoutProcess.cs:23`, `:42`; `ExpiredCheckoutsSpec.cs:14-19` | Sagaen har 2 min deadline; beskederne selv udløber ikke | `DefaultTimeout = TimeSpan.FromMinutes(2)` |
| **Format Indicator** | **Ja** | `MessageType` og `SchemaVersion` i kuverten (`src/OrderService.api/Messages/CheckoutMessageEnvelope.cs:11-12`); AMQP `Type`-property (`CheckoutRequestProducer.cs:62`); valideret af Inventory (`InventoryCheckoutHandler.cs:14`) | Modtageren ved, hvordan `Payload` skal læses | `public int SchemaVersion { get; set; } = 1;` |

## 5.3 EIP – Message Routing

| Pattern | Brugt? | Hvor | Hvordan | Kort kodeuddrag |
|---|---|---|---|---|
| **Content-Based Router** | **Ja** (HTTP, gateway) / **Delvist** (beskeder) | Gateway: `src/ApiGateway/appsettings.json:23-146` (match på path og metode); beskeder: `switch (envelope.MessageType)` i `CheckoutProcessManager.cs:206`, `InventoryCheckoutHandler.cs:21-28` | Gatewayen sender requests til forskellige backends ud fra URL; i services vælges handling ud fra `MessageType` (inden for én proces = tættere på Message Dispatcher) | `"Match": { "Path": "/api/orders/{**remainder}" }` |
| **Message Filter** | **Delvist** | `CheckoutProcessManager.cs:196-204` (ukendt checkout/forkert CorrelationId) og `case … when State == …` (fx `:208`) | Uinteressante replies smides væk (ackes og ignoreres) – men filteret ligger i consumeren, ikke som separat filter mellem kanaler | `if (checkout.ExpectedCorrelationId != envelope.CorrelationId) { return; }` |
| **Dynamic Router** | **Nej** | Gatewayens flag læses kun ved opstart (`src/ApiGateway/ServiceRoutingSelection.cs:56-99`; "Restart the gateway after changing flags", `src/ApiGateway/README.md:129`). Ingen control-kanal, der ændrer routing i drift | Statisk, konfigurationsbaseret routing | – |
| **Recipient List** | **Nej** | Hver besked sendes til præcis én kø (`CheckoutRequestProducer.SendAsync(string queue, …)`, `:18`) | – | – |
| **Splitter** | **Nej** | `ReserveStock` sender alle linjer i én besked (`ReserveStockPayload.cs:5-6`); Inventory reserverer alle i én transaktion | Bevidst: all-or-nothing reservation kræver én besked | – |
| **Aggregator** | **Nej** | Ledt i `CheckoutProcessManager.HandleReplyAsync` (`:192-390`): hvert reply flytter tilstanden for sig; intet samles fra flere parallelle replies. grep `Aggregat` i `src/`: kun DDD-mapper (`OrderAggregate`, `BasketAggregate`) | Sekventiel saga | – |
| **Resequencer** | **Nej** | Ingen sekvensnumre (se Message Sequence) | FIFO pr. kø + prefetch 1 giver rækkefølge pr. consumer | – |
| **Composed Message Processor** | **Nej** | Kræver Splitter + Aggregator, som ingen af delene findes (se ovenfor); grep `Split` i `src/*Service.api`: ingen | – | – |
| **Scatter-Gather** | **Nej** | Basket, Catalog og Inventory kaldes **sekventielt** (`CheckoutProcessManager.cs:208-265`), ikke parallelt | Rækkefølgen er nødvendig: Catalog skal bruge linjerne fra Basket, Inventory skal bruge ordre-id | – |
| **Routing Slip** | **Nej** | Kuverterne har ingen rute-liste (`CheckoutMessageEnvelope.cs:7-15`; grep `RoutingSlip`, `Itinerary`: ingen). Ruten (Basket → Catalog → Inventory → Basket) ligger i Process Managerens kode, ikke i beskeden | Det er netop forskellen på Routing Slip og Process Manager | – |
| **Process Manager** | **Ja** | `src/OrderService.api/Services/CheckoutProcessManager.cs:22-692`; tilstand `Entities/OrderAggregate/CheckoutProcess.cs`, `CheckoutState.cs` | Central komponent, der gemmer tilstand pr. checkout og bestemmer næste trin ud fra replies | [E] |
| **Message Broker** | **Ja** (infrastruktur) | RabbitMQ (`docker-compose.rabbitmq.yml:1-14`; CloudAMQP i Azure ifølge `docs/status.md`) | Hub-and-spoke: services kender kun køer, ikke hinandens adresser | `image: rabbitmq:4.3-management-alpine` (`docker-compose.rabbitmq.yml:3`) |

## 5.4 EIP – Message Transformation

| Pattern | Brugt? | Hvor | Hvordan | Kort kodeuddrag |
|---|---|---|---|---|
| **Message Translator** | **Ja** | `PayloadAsStringConverter` (`src/BasketService.api/Messaging/Envelopes/PayloadAsStringConverter.cs:13-22`, samme i Catalog); Orders payload-DTO'er → domæne (`CheckoutProcessManager.cs:216`, `:244`, `:498-503`) | Oversætter mellem dataformater og mellem kontrakt og intern model | [F] |
| **Envelope Wrapper** | **Ja** | `src/OrderService.api/Messages/CheckoutMessageEnvelope.cs:5-16`; bygges `CheckoutRequestProducer.cs:28-37`; Basket `BasketReplyEnvelope.cs:15-39` | Payload pakkes ind med id'er, type og ReplyTo | `Payload = JsonSerializer.SerializeToElement(payload, …)` |
| **Content Enricher** | **Ja** (i Process Manageren) | `CheckoutProcessManager.cs:233-245` | Kurvens linjer (`catalogItemId`, `quantity`) beriges med navn, pris og billede fra Catalog | `line.SetCatalogSnapshot(item.Name, item.Price, item.PictureUri);` |
| **Content Filter** | **Ja** | `src/BasketService.api/Entities/DTOs/BasketPreparedDTO.cs:6-7` (kun id + antal, **ikke** pris); `src/CatalogService.api/DTOs/CatalogItemDTO.cs:7-10` (4 felter af 7) | Kun det modtageren har brug for sendes; fjerner fx klientens pris | `public int CatalogItemId … public int Quantity` |
| **Claim Check** | **Nej** | Ingen store payloads; ingen opslag af data via reference i beskeder (grep `blob`, `claim`: intet) | – | – |
| **Normalizer** | **Delvist** | `PayloadAsStringConverter` normaliserer to payload-formater (tekst eller objekt) til ét (`PayloadAsStringConverter.cs:15-21`) | To afsenderformater → én intern repræsentation | se [F] |
| **Canonical Data Model** | **Ja** (som aftalt format, ikke som fælles kode) | Kuvertfelterne er ens i Order (`Messages/CheckoutMessageEnvelope.cs:7-15`), Inventory (`Messages/CheckoutMessageEnvelope.cs:9-17`), Basket (`BasketMessageEnvelope.cs:11-19`); alle bruger `JsonSerializerDefaults.Web` | Fælles format på "tråden"; hver service har egne klasser (Published Language). Gruppebeslutning: intet delt kontraktprojekt (`docs/status.md`, afsnit 5) | `private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);` (`CheckoutRequestProducer.cs:10`) |

## 5.5 EIP – Messaging Endpoints

| Pattern | Brugt? | Hvor | Hvordan | Kort kodeuddrag |
|---|---|---|---|---|
| **Messaging Gateway** | **Ja** | `src/OrderService.api/Interfaces/ICheckoutRequestProducer.cs:3-16` + `Producers/CheckoutRequestProducer.cs` | Process Manageren kalder `SendAsync(queue, type, …)` uden at kende kanaler, properties eller confirms | `Task SendAsync(string queue, string messageType, Guid checkoutId, Guid correlationId, object payload, …)` |
| **Messaging Mapper** | **Ja** | Basket/Catalog: registry + deserializer (`BasketMessageRegistry.cs:27-37`, `BasketMessageDeserializer.cs:15-31`); Order: `envelope.Payload.Deserialize<T>` (fx `CheckoutProcessManager.cs:209`) | Mapper mellem beskedformat og domæneobjekter, så domænet ikke kender JSON | `if(!_messageTypes.TryGetValue(messageType, out var type)) { throw new InvalidOperationException(…); }` (`BasketMessageRegistry.cs:32-35`) |
| **Transactional Client** | **Delvist** | Ack efter behandling: `OrderCheckoutReplyConsumer.cs:86-90`; Inventory acker først efter bekræftet reply (`InventoryCheckoutRequestConsumer.cs:42-43`); Orders saga gemmer ordre + checkout i én `SaveChanges` (`CheckoutProcessManager.cs:282-285`) | Ingen transaktion, der omfatter **både** database og broker (ingen outbox) | `await manager.HandleReplyAsync(envelope);` … `await channel.BasicAckAsync(ea.DeliveryTag, …);` (`OrderCheckoutReplyConsumer.cs:86`, `:90`) |
| **Polling Consumer** | **Nej** (for kanaler) / **Ja** (andre steder) | Alle køer bruger push. Polling ses i `CheckoutDeadlineWorker` (poller egen DB hvert 10 s, `Workers/CheckoutDeadlineWorker.cs:28-30`) og Webs status-polling over HTTP (`src/Web/Pages/Basket/CheckoutProcessing.cshtml:57-68`) | – | `using var timer = new PeriodicTimer(Interval);` |
| **Event-Driven Consumer** | **Ja** | Alle fem consumers: `AsyncEventingBasicConsumer` + `ReceivedAsync`, fx `OrderCheckoutReplyConsumer.cs:70-72` | RabbitMQ skubber beskeden til en callback | `consumer.ReceivedAsync += async (_, ea) =>` |
| **Competing Consumers** | **Delvist** (forberedt, ikke brugt) | `prefetchCount: 1` i Basket, Catalog, Inventory (`BasketRabbitMqRequestConsumer.cs:30-34`, `CatalogRabbitMQRequestConsumer.cs:29-33`, `InventoryCheckoutRequestConsumer.cs:36-37`); men kun én instans pr. service (Azure F1) | Flere instanser kunne dele køen fair; Orders consumer mangler prefetch | `BasicQosAsync(prefetchCount: 1, …)` |
| **Message Dispatcher** | **Ja** | `src/BasketService.api/Messaging/BasketMessageDispatcher.cs:34-55`; `src/CatalogService.api/Messaging/Dispatcher/CatalogMessageDispatcher.cs` | Én kanal, mange handlers; dispatcheren vælger handler ud fra beskedens type | [G] |
| **Selective Consumer** | **Nej** | grep `ExchangeType.Headers`, `x-match` og consumer-argumenter i `src/`: ingen. Alle `BasicConsumeAsync` tager hele køen (fx `OrderCheckoutReplyConsumer.cs:103-107`); Orders filter er applikationslogik (se Message Filter) | – | – |
| **Durable Subscriber** | **Nej** | Ingen pub-sub (grep `ExchangeType.Fanout`/`Topic`: ingen). Køerne er durable, men det er Guaranteed Delivery for point-to-point | – | – |
| **Idempotent Receiver** | **Ja** (forretningsnøgler) / **Nej** (generisk message-id) | Order: correlation + tilstand (`CheckoutProcessManager.cs:201-208`), `Idempotency-Key` (`StartCheckoutEndpoint.cs:34-42`); Inventory: `StockService.cs:74-85`, `:161-162`; Basket: `BasketService.cs:135-139` | Se tabellen i 4.10 | [H] |
| **Service Activator** | **Ja** | Handlers kalder en almindelig servicemetode uden messaging-viden: `PrepareBasketForCheckoutHandler.cs:24`, `GetCatalogItemsByIdsHandler.cs:20`, `InventoryCheckoutHandler.cs:63`. For de (ubrugte) `basket.messages`-handlers er det samme metode som HTTP-endpointet (`AddItemToBasket`, `BasketEndpoints.cs:41-45`); checkout-metoderne kaldes kun fra handlers | Gør en almindelig service tilgængelig via messaging | `var preparedBasket = await _basketService.PrepareBasket(message.basketId, message.buyerId);` |

## 5.6 EIP – System Management og øvrigt

| Pattern | Brugt? | Hvor | Hvordan | Kort kodeuddrag |
|---|---|---|---|---|
| **Pipes and Filters** | **Ja** | Gatewayens middleware-kæde (`src/ApiGateway/Program.cs:72-102`); Baskets beskedpipeline (2.2.5) | Hvert filter gør én ting og sender videre | [I] |
| **Wire Tap** | **Nej** | grep efter ekstra publish/kopi af beskeder: ingen. Kun logging af enkelte felter | – | – |
| **Message Store** | **Nej** (delvist via DLQ) | Ingen tabel med beskeder. DLQ'erne gemmer fejlede beskeder (`order.checkout.replies.dead`); `CheckoutProcesses` gemmer sagens tilstand, ikke beskederne | – | – |
| **Control Bus** | **Nej** | Feature-flags ændres via konfiguration + genstart (`src/ApiGateway/README.md:129`); ingen kontrolkanal | – | – |
| **Test Message** | **Nej** | Ingen syntetiske beskeder i drift; health checks er HTTP (`HealthEndpoint.cs:29`) | – | – |
| **Message History** | **Delvist** | `CausationId = request.MessageId` i replies (`InventoryCheckoutHandler.cs:35`, `BasketReplyEnvelope.cs:30`, samme i `src/CatalogService.api/Messaging/Envelopes/CatalogReplyEnvelope.cs`) – ét led tilbage, ikke en fuld historik. Orders producer sætter ikke `CausationId` | – | `causationId = request.MessageId == Guid.Empty ? (Guid?)null : request.MessageId,` (`BasketReplyEnvelope.cs:30`) |

## 5.7 Microservices (Newman m.fl.)

| Pattern | Brugt? | Hvor | Hvordan | Kort kodeuddrag |
|---|---|---|---|---|
| **Database per service** | **Ja** | `OrderConnection` (`src/OrderService.api/Program.cs:18`), `BasketConnection` (`src/BasketService.api/Program.cs:33`), `CatalogConnection` → egen db (`src/CatalogService.api/appsettings.json:3`), `InventoryConnection` (`src/InventoryService.api/Repositories/RepositoryRegistration.cs:11`) | Hver service har egen DbContext og migrations; ingen deler connection string | `GetConnectionString("OrderConnection")` |
| **Information hiding** | **Ja** | DTO'er over grænserne (fx `CatalogItemDTO`, `BasketPreparedDTO`); ingen service refererer en andens projekt | Intern model kan ændres uden at bryde andre – undtagen hvor entiteten returneres direkte (Basket HTTP, `BasketEndpoints.cs:47`; `GetBasketByIdReply`) | `public int CatalogItemId … public string Name … public decimal price … public string PictureUri` (`src/CatalogService.api/DTOs/CatalogItemDTO.cs:7-10`) – 4 af entitetens 7 felter |
| **Bounded contexts** | **Ja** | Ordering, Basket, Catalog, Inventory – hver med egen model; samme vare hedder `CatalogItemId` overalt, men betyder forskellige ting | – | Order: `CatalogItemOrdered(int catalogItemId, string productName, string pictureUri)` (snapshot, `src/OrderService.api/Entities/OrderAggregate/CatalogItemOrdered.cs:11`) vs. Inventory: `CatalogItemId`, `Quantity`, `ReservedQuantity` (lager, `src/InventoryService.api/Entities/InventoryItem.cs:5-7`) |
| **Strangler Fig** | **Ja** | Gateway catch-all (`src/ApiGateway/appsettings.json:140-145`) + flags (`ServiceRoutingSelection.cs:9-19`); Web-flag (`src/Web/Pages/Basket/Checkout.cshtml.cs:78-86`) | Ny funktionalitet skæres ud bag facade og kontakter; monolitten kører videre | [J] |
| **Saga** | **Ja, orkestreret** | `CheckoutProcessManager` (se Process Manager) | Lokale transaktioner pr. service + kompenserende handlinger (`ReleaseStockReservation`, `ReleaseBasketCheckout`) | [E] |
| **API Gateway** | **Ja** | `src/ApiGateway` | Én indgang, routing, resiliens, rate limiting | `builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy")).AddConfigFilter<ServiceRoutingFilter>();` (`src/ApiGateway/Program.cs:36-38`) |
| **Rate Limiting** | **Ja** | `src/ApiGateway/Extensions/GatewayRateLimitingExtensions.cs:29-53` | Fixed window pr. klient-IP: `api` 60/min, `login` 10/min → 429 | `RateLimitPartition.GetFixedWindowLimiter(partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown", …)` |
| **Anti-Corruption Layer** | **Delvist** | `src/Web/Services/BasketApiClient.cs:28-67`, `OrderApiClient.cs` | Oversætter mellem monolittens modeller og de nye services' API'er (fx `OrderApiClient` mapper til monolittens view-modeller) | `var add = new { catalogItemId = line.CatalogItemId, price = line.UnitPrice, quantity = line.Quantity };` (`BasketApiClient.cs:44`) |
| **Asynchronous Request-Reply (HTTP)** | **Ja** | `StartCheckoutEndpoint.cs:62-71`; `GetCheckoutStatusEndpoint.cs:52-57`; polling `src/Web/Pages/Basket/CheckoutProcessing.cshtml:57-68` | 202 Accepted + status-URL + polling | `return Results.Accepted(response.StatusUrl, response);` |
| **Service Discovery** | **Nej** | Statiske adresser i konfiguration: gatewayens clusters (`src/ApiGateway/appsettings.Production.json:54-93`), Webs `CheckoutService:BaseUrl` (`ConfigureWebServices.cs:24-25`); grep `Consul`, `Eureka`, `ServiceDiscovery`: ingen | – | – |
| **Transactional Outbox / Inbox** | **Nej** | grep `Outbox`, `Inbox`, `ProcessedMessages` i `src/`: ingen; Inventorys README nævner det som mangel (`src/InventoryService.api/README.md:131`) | – | – |
| **Semantic Lock** (saga-modforanstaltning) | **Nej** | `Basket` har ingen status-/lås-felt (`src/BasketService.api/Entities/BasketAggregate/Basket.cs:7-10`); Release er no-op | – | – |
| **Health checks** | **Delvist** | Order: deep DB-check (`Program.cs:54`, `Endpoints/HealthEndpoints/HealthEndpoint.cs:12-25`); Gateway: shallow (`src/ApiGateway/Program.cs:101`); Web: deep (`src/Web/HealthChecks/ApiHealthCheck.cs:19-33`); Basket/Catalog/Inventory: **ingen** | Ingen liveness/readiness-opdeling; RabbitMQ tjekkes ingen steder | `builder.Services.AddHealthChecks().AddDbContextCheck<OrderDbContext>();` |
| **Correlation id i logging** | **Delvist** | `{CheckoutId}` (`OrderCheckoutReplyConsumer.cs:87`, `CheckoutDeadlineWorker.cs:65`, `src/Web/Services/CheckoutApiClient.cs:56-57`), `{CorrelationId}` i fejl-logs (`OrderCheckoutReplyConsumer.cs:94-95`, `BasketRabbitMqRequestConsumer.cs:73-74`) | Ingen `BeginScope`, ingen trace-header fra Web, ingen central log | `_logger.LogInformation("Reply received: {MessageType} for checkout {CheckoutId}", envelope.MessageType, envelope.CheckoutId);` (`OrderCheckoutReplyConsumer.cs:87`) |
| **Log aggregation / Distributed tracing** | **Nej** | grep `Serilog`, `Elastic`, `OpenTelemetry`, `ApplicationInsights`: ingen pakker eller kode (afsnit 10) | – | – |
| **Circuit Breaker** | **Ja** (kun gateway, kun service-routes) | `src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs:28-75`; routes uden `Metadata.Service` (monolitten) går udenom (`Middleware/GatewayCircuitBreakerMiddleware.cs:32-36`); Web-klienter og services har ingen | Polly, én kreds pr. valgt cluster | [K] |
| **Timeout** | **Ja** | Gateway 2 min/route (`src/ApiGateway/appsettings.json:27` m.fl.); Web HttpClient 10 s (`src/Web/Configuration/ConfigureWebServices.cs:26`); Inventory publish 10 s (`InventoryCheckoutReplyProducer.cs:11-12`); saga-deadline 2 min (`CheckoutProcess.cs:23`) | Begrænser ventetid på flere niveauer | `client.Timeout = TimeSpan.FromSeconds(10);` |
| **Retry** | **Ja** (flere steder) | Inventory-consumer 2/5/15 s (`InventoryCheckoutRequestConsumer.cs:15-16`); Inventory DB 5× (`StockService.cs:206-222`); EF `EnableRetryOnFailure` i Order, Basket, Catalog (`src/OrderService.api/Program.cs:19`, `src/BasketService.api/Program.cs:34`, `src/CatalogService.api/Program.cs:38`); seed-retry (`src/OrderService.api/Data/OrderContextSeed.cs:27-34`); lager-afstemning hvert 30 s (`CheckoutProcessManager.cs:28`, `:156-177`) | Retry findes altså **ikke kun** i Inventory – men kun Inventory har retry af *beskedbehandling* | [L] |
| **Bulkhead** | **Nej** | grep `Bulkhead`, `ConcurrencyLimiter` i `src/`: ingen. Kredsen pr. cluster isolerer fejl, ikke ressourcer | – | – |

---

## 5.8 Kodeuddrag

**[A] Dead Letter Channel** – `src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:30-60` (forkortet: argumenter samlet på færre linjer)

```csharp
// 1. Dead-letter exchange: her havner beskeder, der ikke kan behandles
await channel.ExchangeDeclareAsync(
    exchange: CheckoutQueues.DeadLetterExchange,
    type: ExchangeType.Direct,
    durable: true, autoDelete: false, arguments: null, cancellationToken: stoppingToken);

// 2. Den døde kø og binding til exchangen
await channel.QueueDeclareAsync(queue: CheckoutQueues.RepliesDead, durable: true, exclusive: false,
    autoDelete: false, arguments: null, cancellationToken: stoppingToken);
await channel.QueueBindAsync(queue: CheckoutQueues.RepliesDead, exchange: CheckoutQueues.DeadLetterExchange,
    routingKey: QueueName, arguments: null, cancellationToken: stoppingToken);

// 3. Reply-køen (durable) peger på dead-letter exchangen
var queueArguments = new Dictionary<string, object?>
{
    ["x-dead-letter-exchange"] = CheckoutQueues.DeadLetterExchange,
    ["x-dead-letter-routing-key"] = QueueName
};
```

**[B] Guaranteed Delivery** – `src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-67`

```csharp
var channelOptions = new CreateChannelOptions(
    publisherConfirmationsEnabled: true,
    publisherConfirmationTrackingEnabled: true);
await using var channel = await _connection.CreateChannelAsync(channelOptions, cancellationToken);

await channel.QueueDeclareAsync(queue: queue, durable: true, exclusive: false, autoDelete: false,
    arguments: null, cancellationToken: cancellationToken);

var properties = new BasicProperties
{
    ContentType = "application/json",
    Type = messageType,
    MessageId = envelope.MessageId.ToString(),
    CorrelationId = correlationId.ToString(),
    ReplyTo = CheckoutQueues.Replies,
    DeliveryMode = DeliveryModes.Persistent
};
```

**[C] Request-Reply, modtagelse af reply** – `src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:72-99` (forkortet: kommentarer og log-kaldet `:87` udeladt)

```csharp
consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var body = Encoding.UTF8.GetString(ea.Body.ToArray());
        var envelope = JsonSerializer.Deserialize<CheckoutMessageEnvelope>(body, JsonOptions)
                      ?? throw new InvalidOperationException("Empty reply message");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<CheckoutProcessManager>();
        await manager.HandleReplyAsync(envelope);

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Failed to process checkout reply {MessageId} …", …);
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
    }
};
```

**[D] Correlation Identifier** – `src/OrderService.api/Services/CheckoutProcessManager.cs:444-456` og `:201-204`

```csharp
var correlationId = Guid.NewGuid();
checkout.ExpectReply(correlationId);           // gemmes FØR afsendelse
await _repository.UpdateAsync(checkout);
await _producer.SendAsync(CheckoutQueues.Basket, "PrepareBasketForCheckout",
    checkout.CheckoutId, correlationId, new PrepareBasketForCheckoutPayload { … });
// …
if (checkout.ExpectedCorrelationId != envelope.CorrelationId)
{
    return;                                    // gammelt eller ukendt reply ignoreres
}
```

**[E] Process Manager / orkestreret Saga** – `src/OrderService.api/Services/CheckoutProcessManager.cs:289-308`
(afvist lagerreservation → kompensation)

```csharp
case "StockReservationRejected" when checkout.State == CheckoutState.AwaitingStockReservation:
    var stockReservationRejected = envelope.Payload.Deserialize<StockReservationRejectedPayload>(JsonOptions);
    if (stockReservationRejected is null) { return; }

    var rejectedOrder = await _orderRepository.FirstOrDefaultAsync(new OrderByCheckoutIdSpec(checkout.CheckoutId));
    if (rejectedOrder?.Status == OrderStatus.Confirmed)
        return;
    rejectedOrder?.Reject();

    var releaseState = stockReservationRejected.Code is "CheckoutBindingMismatch" or "ReservationItemsMismatch"
        ? CheckoutState.ReleasingStock
        : CheckoutState.ReleasingBasket;
    await FailAsync(checkout, $"Stock reservation failed: {stockReservationRejected.Reason}", releaseState);
    await AdvanceOrderAsync(checkout.CheckoutId);
    break;
```

**[F] Message Translator / Normalizer** – `src/BasketService.api/Messaging/Envelopes/PayloadAsStringConverter.cs:11-22`

```csharp
public sealed class PayloadAsStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();                     // gammelt format: payload som tekst
        }

        using var document = JsonDocument.ParseValue(ref reader);
        return document.RootElement.GetRawText();          // nyt format: payload som objekt
    }
```

**[G] Message Dispatcher** – `src/BasketService.api/Messaging/BasketMessageDispatcher.cs:34-55`

```csharp
public async Task<IBasketReply> DispatchRequestAsync(IBasketMessage message, CancellationToken cancellationToken = default)
{
    await using var scope = _serviceScopeFactory.CreateAsyncScope();

    var handlerInterface = scope.ServiceProvider
        .GetServices<IBasketMessageHandlerAdapter>()
        .SingleOrDefault(x => x.MessageType == message.GetType());

    if (handlerInterface is null)
    {
        throw new InvalidOperationException($"No reply for handler registered for {message.GetType().Name}.");
    }

    var reply = await handlerInterface.HandleAsync(scope.ServiceProvider, message, cancellationToken);
    return reply ?? throw new InvalidOperationException(…);
}
```

**[H] Idempotent Receiver (forretningsnøgle)** – `src/InventoryService.api/Services/StockService.cs:74-85`

```csharp
var existing = await FindReservationForUpdateAsync(requested.OrderId, requested.CheckoutId, cancellationToken);
if (existing is not null)
{
    if (existing.Status == ReservationStatus.Rejected || (existing.IsReleased && requested.CheckoutId.HasValue))
        return (existing, false);
    if (existing.IsReleased && existing.Items.Count == 0)
        throw new InventoryConflictException("This order was released before stock was reserved.");
    if (!existing.Matches(requested))
        throw new InventoryConflictException("This order already has a reservation with different items.",
            code: "ReservationItemsMismatch");
    return (existing, false);                          // samme request igen → samme resultat
}
```

**[I] Pipes and Filters (gatewayens middleware)** – `src/ApiGateway/Program.cs:72-102` (forkortet: swagger-blokken `:79-91` er erstattet af en kommentar)

```csharp
app.UseForwardedHeaders();
if (app.Environment.IsProduction()) { app.UseHsts(); }
// (swagger-blokering uden for Development)
app.UseRouting();
app.UseRateLimiter();
app.UseMiddleware<ServiceToggleMiddleware>();
app.UseMiddleware<GatewayCircuitBreakerMiddleware>();
app.UseRequestTimeouts();
app.UseMiddleware<ProxyTimeoutMiddleware>();
app.MapGet("/health/gateway", () => Results.Ok(new { status = "Running" }));
app.MapReverseProxy();
```

**[J] Strangler Fig (gateway)** – `src/ApiGateway/ServiceRoutingFilter.cs:18-34` (forkortet: if-sætningen er skrevet på én linje)

```csharp
public ValueTask<RouteConfig> ConfigureRouteAsync(RouteConfig route, ClusterConfig? cluster, CancellationToken cancel)
{
    var service = ServiceRouteMetadata.GetService(route);
    if (service is null) return ValueTask.FromResult(route);          // umærket route: uændret
    var clusterId = _selection.GetClusterId(service);
    // Disabled routes remain matchable so the middleware can return 503.
    return ValueTask.FromResult(clusterId is null ? route : route with { ClusterId = clusterId });
}
```

**[K] Circuit Breaker** – `src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs:28-51` (forkortet)

```csharp
return _pipelines.GetOrAddPipeline<ProxyOutcome>(clusterId, builder =>
{
    builder.TimeProvider = _timeProvider;
    builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions<ProxyOutcome>
    {
        FailureRatio = _options.FailureRatio,                       // 0.5
        MinimumThroughput = _options.MinimumThroughput,             // 5
        SamplingDuration = TimeSpan.FromSeconds(_options.SamplingDurationSeconds),  // 30 s
        BreakDuration = TimeSpan.FromSeconds(_options.BreakDurationSeconds),        // 15 s
        ShouldHandle = args => ValueTask.FromResult(
            args.Outcome.Exception is null && (args.Outcome.Result.IsBackendFailure || …)),
```

**[L] Retry med cachet reply** – `src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:60-97` (forkortet)

```csharp
for (var attempt = 0; ; attempt++)
{
    try
    {
        request ??= JsonSerializer.Deserialize<CheckoutMessageEnvelope>(delivery.Body.Span, …);
        if (reply is null)
        {
            await using var scope = services.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<InventoryCheckoutHandler>();
            reply = await handler.HandleAsync(request, stoppingToken);   // forretningslogik kun én gang
        }
        await producer.SendAsync(reply, stoppingToken);
        return true;
    }
    catch (Exception error) when (reply is null && error is (JsonException or ArgumentException))
    {
        return false;                                                    // ugyldig: ingen retry
    }
    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
    {
        if (attempt == RetryDelays.Length) { return false; }             // opbrugt → nack
        await Task.Delay(RetryDelays[attempt], stoppingToken);           // 2, 5, 15 s
    }
}
```

---

## 5.9 Ikke brugt, men kunne give mening

| Pattern | Hvorfor det ville give mening her |
|---|---|
| **Transactional Outbox** | Order gemmer tilstand (`UpdateAsync`) og publicerer bagefter (`CheckoutProcessManager.cs:447-450`). Crasher den imellem, sendes intet, og sagaen må vente på deadline. En outbox-tabel i `OrderDb` + en relay ville gøre "gem + send" atomisk. |
| **Inbox / generisk Idempotent Receiver** | Basket-beskeder på `basket.messages` er ikke idempotente (`AddItemToBasketMessage` lægger antal til igen). En tabel med behandlede `MessageId` ville løse det. |
| **Invalid Message Channel** | Skille "kan ikke forstås" (afsenderfejl) fra "kunne ikke behandles" (systemfejl), så man ved, hvem der skal rette fejlen. |
| **Dead Letter Channel på Basket og Catalog** | I dag forsvinder fejlede beskeder (`arguments: null`). Det koster én linje kø-argumenter – men skal deklareres ens af Order og modtager (eller via policy). |
| **Publish-Subscribe / Event Message** | `CatalogItemPriceChanged` eller `OrderConfirmed` som events ville løse "to kataloger"-problemet og lade monolitten opdatere sig selv (Event-Carried State Transfer). |
| **Message Expiration** | `Expiration` på requests (fx 2 min, samme som deadline) ville fjerne forældede requests fra køen, når en service har været nede. |
| **Competing Consumers (rigtigt i brug)** | Flere instanser af Inventory ville give skalering og høj tilgængelighed; kræver prefetch i Orders consumer og at idempotensen holder (det gør den). |
| **Circuit Breaker / Retry i Web-klienterne** | `CheckoutApiClient`, `BasketApiClient` og `OrderApiClient` har kun timeout (`ConfigureWebServices.cs:26`, `:34`, `:42`). `AddStandardResilienceHandler` ville give retry + circuit breaker. |
| **Bulkhead** | Én langsom backend kan binde gatewayens forbindelser; en `ConcurrencyLimiter` pr. cluster ville isolere ressourcerne. |
| **Control Bus** | Skifte feature-flags uden genstart (fx Azure App Configuration + refresh). |
| **Wire Tap** | Kopi af alle checkout-beskeder til en audit-kø – nyttigt til fejlfinding og til eksamensdemo. |
| **Contract tests** | Fire separate kuvertklasser uden delt kode; en test, der serialiserer Orders payload og deserialiserer med Baskets klasse, ville fange feltnavnefejl. |

## 5.10 Brugt, men med et andet navn i koden

| Pattern (pensum) | Navn i koden | Hvor |
|---|---|---|
| Process Manager / Saga Orchestrator | `CheckoutProcessManager`, `CheckoutProcess` | `src/OrderService.api/Services/CheckoutProcessManager.cs` |
| Correlation Identifier | `ExpectedCorrelationId`, `ExpectReply()` | `CheckoutProcess.cs:17`, `:71-74` |
| Return Address | `ReplyTo`, `BasketReplyContext`, `CatalogReplyContext` | `CheckoutRequestProducer.cs:65`; `src/BasketService.api/Messaging/Context/BasketReplyContext.cs` |
| Envelope Wrapper / Canonical Data Model | `CheckoutMessageEnvelope`, `BasketMessageEnvelope`, `CatalogMessageEnvelope` | se 4.12 |
| Format Indicator | `MessageType`, `SchemaVersion` | `CheckoutMessageEnvelope.cs:11-12` |
| Messaging Gateway | `ICheckoutRequestProducer` / `CheckoutRequestProducer` | `src/OrderService.api/Interfaces/ICheckoutRequestProducer.cs` |
| Message Dispatcher | `BasketMessageDispatcher`, `CatalogMessageDispatcher` | `src/BasketService.api/Messaging/BasketMessageDispatcher.cs` |
| Messaging Mapper | `…MessageRegistry`, `…MessageDeserializer`, `…DeserializerResolver` | `src/BasketService.api/Messaging/Registry/`, `Deserialization/` |
| Service Activator | `…Handler` (fx `PrepareBasketForCheckoutHandler`) | `src/BasketService.api/Messaging/Handlers/` |
| Message Translator / Normalizer | `PayloadAsStringConverter` | `src/BasketService.api/Messaging/Envelopes/PayloadAsStringConverter.cs` |
| Content Enricher | "Catalog snapshot" (`SetCatalogSnapshot`) | `CheckoutLine.cs:20-25`; `CheckoutProcessManager.cs:244` |
| Timeout i Process Manager | `CheckoutDeadlineWorker`, `DeadlineAt`, `CancelAsync` | `src/OrderService.api/Workers/CheckoutDeadlineWorker.cs` |
| Kompenserende transaktion | `ReleaseStockReservation`, `ReleaseBasketCheckout`, tilstande `ReleasingStock`/`ReleasingBasket` | `CheckoutState.cs:11-12` |
| Idempotent Receiver (HTTP) | `Idempotency-Key`-header, `IsSameRequest` | `StartCheckoutEndpoint.cs:77`; `CheckoutProcess.cs:49-58` |
| Tombstone (beskyttelse mod sen reservation) | `RecordEarlyRelease` | `src/InventoryService.api/Entities/StockReservation.cs:35-39` |
| Strangler Fig-kontakt | `FeatureManagement:Use…Service`, `CheckoutService:UseOrderService` | `src/ApiGateway/appsettings.json:3-8`; `src/Web/Configuration/CheckoutServiceSettings.cs:14` |
| Asynchronous Request-Reply (HTTP) | `202 Accepted` + `StatusUrl` + polling | `StartCheckoutEndpoint.cs:62-71`; `CheckoutProcessing.cshtml:57-68` |
