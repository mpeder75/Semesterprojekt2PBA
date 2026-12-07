# BasketService.api – faktanoter til eksamensrapporten

Kilde: arbejdskopien (working tree) 2026-12-01. `git diff --stat HEAD -- src/BasketService.api` er tom, dvs. ingen
lokale ændringer i Basket i forhold til HEAD (`9762388`). Seneste commits der rører mappen: `afbbb02 Logging fixes`,
`6b40826 Fix checkout messaging in Basket and Catalog so they match the OrderService contract`.

Alle stier er relative til repo-roden. `bin/` og `obj/` er udeladt (build-output).
Terminologi: "request" / "reply" (ikke spørgsmål/svar).

Notation: "Biblioteksviden" = noget der følger af et NuGet-biblioteks standardadfærd og ikke står i repoets kode.

---

## 0. Filoversigt (src/BasketService.api, 75 kildefiler inkl. csproj, .http, json og migrationer)

Projekt/konfiguration
- `BasketService.api.csproj` – net8.0, pakker: Ardalis.GuardClauses/Result/Specification(+EFCore), EF Core + SqlServer + Tools, MinimalApi.Endpoint, RabbitMQ.Client, Swashbuckle (versioner central i `Directory.Packages.props`: RabbitMQ.Client 7.2.2 linje 53, EF Core 8.0.2 linje 36/44, Ardalis.Specification 7.0.0 linje 13/15).
- `BasketService.api.http` – skabelonrest: kalder `GET /weatherforecast/` på port 5242 (linje 1-3), som ikke findes.
- `appsettings.json` – connection string `BasketConnection` (LocalDB, Integrated Security, ingen password) + logniveauer.
- `Properties/launchSettings.json` – profil `BasketService.api`, https://localhost:62001 og http://localhost:62002 (linje 9).
- `Program.cs` – composition root: DI, DbContext, RabbitMQ-forbindelse, hosted services, migrering, pipeline.

Data
- `Data/BasketContext.cs` – EF DbContext med `Baskets` og `BasketItems`.
- `Data/BasketContextSeed.cs` – kører `MigrateAsync` med rekursiv retry (ingen data-seed).
- `Data/EfRepository.cs` – generisk repository = Ardalis `RepositoryBase<T>`.
- `Data/Queries/BasketQueryService.cs` – tæller varer i en købers kurv (registreret, men ubrugt).
- `Migrations/20261022162919_InitialCreate.cs` – opretter tabellerne `Baskets` og `BasketItems`.
- `Migrations/20261022162919_InitialCreate.Designer.cs` – EF-genereret model til migrationen.
- `Migrations/BasketContextModelSnapshot.cs` – EF-genereret model-snapshot.

Domæne
- `Entities/BaseEntity.cs` – abstrakt base med `int id` (små bogstaver).
- `Entities/BasketAggregate/Basket.cs` – aggregate root: BuyerId + liste af BasketItem.
- `Entities/BasketAggregate/BasketItem.cs` – varelinje (CatalogItemId, Quantity, UnitPrice, BasketId) med guard på antal.
- `Entities/DTOs/BasketPreparedDTO.cs` – (CatalogItemId, Quantity) sendt i `BasketPrepared`-reply.
- `Entities/DTOs/EmptyDto.cs` – tom klasse brugt som "intet indhold" i Completed/Released-replies.
- `Specifications/BasketWithItemsSpecification.cs` – Ardalis-specifikation: kurv + Items via id eller BuyerId.
- `Services/BasketService.cs` – al forretningslogik (add, delete, set quantities, transfer, get, prepare, complete).

HTTP
- `Endpoints/BasketEndpoints.cs` – Minimal API-endpoints under `/basket`.
- `Requests/AddBasketItemRequest.cs` – body til "læg i kurv".
- `Requests/TransferBasketRequest.cs` – body til transfer (anonym -> bruger).
- `Requests/UpdateBasketQuantitiesRequest.cs` – body til "sæt antal".

Interfaces
- `Interfaces/IAggregateRoot.cs` – markør-interface for aggregate roots.
- `Interfaces/IAppLogger.cs` – egen logger-abstraktion (LogInformation/LogWarning).
- `Interfaces/IBasketMessage.cs` – markør for alle beskeder.
- `Interfaces/IBasketReply.cs` – markør for replies (`IBasketReply : IBasketMessage`) + generisk `IBasketReply<out TResult>`.
- `Interfaces/IBasketMessageHandler.cs` – to varianter: ensrettet `IBasketMessageHandler<TMessage>` og request/reply `IBasketMessageHandler<TMessage,TReply>`.
- `Interfaces/IBasketMessageHandlerAdapter.cs` – ikke-generisk adapter (MessageType + HandleAsync).
- `Interfaces/IBasketMessageDispatcher.cs` – DispatchMessageAsync / DispatchRequestAsync.
- `Interfaces/IBasketMessageProcessor.cs` – ProcesMessageAsync / ProcessRequestAsync.
- `Interfaces/IBasketMessageDeserializer.cs` – Deserialize(payload, Type).
- `Interfaces/IBasketMessageDeserializerResolver.cs` – Deserialize(envelope).
- `Interfaces/IBasketMessageSerializer.cs` – Serialize(IBasketMessage).
- `Interfaces/IBasketRabbitMQReplyProducer.cs` – PublishAsync(payload, messageType, replyContext).
- `Interfaces/IBasketService.cs` – applikationsservice-kontrakt.
- `Interfaces/IBasketQueryService.cs` – læse-query (CountTotalBasketItems).
- `Interfaces/IRepository.cs` / `Interfaces/IReadRepository.cs` – Ardalis-repository-interfaces.

Logging
- `Logging/LoggerAdapter.cs` – implementerer IAppLogger via ILogger<T>.

Messaging
- `Messaging/Consumers/BasketRabbitMqMessageConsumer.cs` – BackgroundService på kø `basket.messages` (ensrettede kommandoer).
- `Messaging/Consumers/BasketRabbitMqRequestConsumer.cs` – BackgroundService på kø `basket.requests` (request/reply).
- `Messaging/Context/BasketReplyContext.cs` – record (ReplyTo, CorrelationId) hentet fra AMQP-properties.
- `Messaging/Processors/BasketMessageProcessor.cs` – orkestrerer deserialize -> dispatch -> serialize -> publish.
- `Messaging/Registry/BasketMessageRegistry.cs` – ordbog fra type-streng til CLR-type.
- `Messaging/Deserialization/Resolver/BasketMessageDeserializerResolver.cs` – validerer envelope og slår type op i registry.
- `Messaging/Deserialization/BasketMessageDeserializer.cs` – JSON-tekst -> typed besked.
- `Messaging/Serialization/BasketMessageSerializer.cs` – reply -> JSON-tekst (runtime-type).
- `Messaging/BasketMessageDispatcher.cs` – finder handler (reflection eller adapter) og kalder den.
- `Messaging/Handlers/Adapters/BasketReplyHandlerAdapter.cs` – generisk adapter fra `IBasketMessage` til `IBasketMessageHandler<TMessage,TReply>`.
- `Messaging/Handlers/AddItemToBasketMessageHandler.cs` – ensrettet: læg vare i kurv.
- `Messaging/Handlers/DeleteBasketMessageHandler.cs` – ensrettet: slet kurv.
- `Messaging/Handlers/SetBasketQuantitesMessageHandler.cs` – ensrettet: sæt antal (stavefejl i filnavn: "Quantites").
- `Messaging/Handlers/TransferBasketMessageHandler.cs` – ensrettet: flyt anonym kurv til bruger.
- `Messaging/Handlers/GetBasketByIdMessageHandler.cs` – request/reply: hent kurv.
- `Messaging/Handlers/PrepareBasketForCheckoutHandler.cs` – checkout trin: forbered kurv (Prepared/Rejected).
- `Messaging/Handlers/CompleteBasketCheckoutHandler.cs` – checkout trin: slet kurv efter ordre.
- `Messaging/Handlers/ReleaseBasketCheckoutHandler.cs` – checkout-kompensation: no-op, returnerer Released.
- `Messaging/Messages/*.cs` (8 filer) – indkommende beskedtyper (records).
- `Messaging/Replies/*.cs` (5 filer) – udgående reply-typer (records).
- `Messaging/Envelopes/BasketMessageEnvelope.cs` – indkommende kuvert (record).
- `Messaging/Envelopes/BasketReplyEnvelope.cs` – statisk builder af udgående reply-kuvert til checkout.
- `Messaging/Envelopes/PayloadAsStringConverter.cs` – JsonConverter der læser payload som tekst uanset om den er streng eller objekt.
- `Messaging/Producers/BasketRabbitMQReplyProducer.cs` – publicerer replies til ReplyTo-køen.

Ikke fundet: Dockerfile, health checks, tests for BasketService (mappen `tests/` indeholder ApiGateway.Tests, FunctionalTests, IntegrationTests, InventoryService.Tests, OrderService.Tests, PublicApiIntegrationTests, UnitTests; grep efter "BasketService.api" i tests/*.csproj og *.cs gav 0 hits).
CI: `.github/workflows/basket.yml` bygger og deployer til Azure App Service `app-eshop-basket` (linje 13, 38-43) ved push til main på stien `src/BasketService.api/**` (linje 4-8).

---

## 1. Ansvar og bounded context

- Servicen ejer **kurven**: aggregatet `Basket` (`Entities/BasketAggregate/Basket.cs:5`) med `BuyerId` (:7) og en privat liste `_items` (:8) eksponeret read-only som `Items` (:9). `BasketItem` gemmer `UnitPrice`, `Quantity`, `CatalogItemId`, `BasketId` (`Entities/BasketAggregate/BasketItem.cs:7-10`).
- Regler der håndhæves i domænet:
  - Samme vare lægges sammen i stedet for ny linje (`Basket.cs:17-26`: hvis `CatalogItemId` findes, `AddQuantity`).
  - Antal skal være 0..int.MaxValue (`BasketItem.cs:21` og `:28`, `Guard.Against.OutOfRange`).
  - Linjer med antal 0 fjernes (`Basket.cs:28-31`, kaldt fra `Services/BasketService.cs:66`).
  - Kurv kan skifte ejer (`Basket.cs:33-36`, `SetNewBuyerId`) – Ikke fundet brugt nogen steder (grep `SetNewBuyerId` kun i Basket.cs).
- Regler i applikationsservicen (`Services/BasketService.cs`):
  - Ejerskab ved checkout: `basket.BuyerId != buyerId` -> `UnauthorizedAccessException` (`:108-112` for Prepare, `:141-145` for Complete).
  - Tom kurv kan ikke checkes ud (`:114-117`).
  - Transfer slår anonym kurv sammen med brugerens kurv og sletter den anonyme (`:71-89`).
- Kurven refererer kun til katalogvarer via `CatalogItemId` (int), ingen FK til Catalog – dvs. ingen datakobling til Catalog-databasen (`Migrations/20261022162919_InitialCreate.cs:34`, kun FK til `Baskets`, `:40-45`).
- `BuyerId` er en tekststreng (brugernavn eller anonymt cookie-id ifølge `docs/status.md:89-90`), ingen FK til Identity (`InitialCreate.cs:19`).
- Kurven bærer en **pris** (`UnitPrice`), men den sendes **ikke** videre ved checkout: `BasketPreparedDTO` indeholder kun `CatalogItemId` og `Quantity` (`Entities/DTOs/BasketPreparedDTO.cs:6-7`). Prisen til ordren kommer altså fra Catalog (OrderService slår op i Catalog efter `BasketPrepared`, jf. `src/OrderService.api/Services/CheckoutProcessManager.cs:208-216` og `:226-239`).
- Rolle i checkout: Basket er **deltager** i OrderService' Process Manager (OrderService sender `PrepareBasketForCheckout`, `CompleteBasketCheckout`, `ReleaseBasketCheckout` til køen `basket.requests`, `src/OrderService.api/Messages/CheckoutQueues.cs:9`).
- Web (monolitten) bruger i dag BasketService via HTTP som "bro" ved checkout: `src/Web/Services/BasketApiClient.cs:45-46` (POST `basket/{buyerId}/items`) og `:59-60` (PUT `basket/{id}/items/quantities`); kaldt fra `src/Web/Pages/Basket/Checkout.cshtml.cs:124`.
- Ingen afsender af beskeder til `basket.messages` eller af `GetBasketByIdMessage` fundet i `src/` (grep efter `basket.messages`, `AddItemToBasketMessage`, `GetBasketByIdMessage` uden for BasketService.api: 0 hits i kode; kun nævnt i `docs/status.md:86-87`).

---

## 2. Program.cs

### 2.1 Web/API-opsætning
- `builder.Services.AddControllers();` (`Program.cs:26`) og `app.MapControllers();` (`:131`) – men der findes ingen controllers (grep `ControllerBase|[ApiController]`: 0 hits). Reelt ubrugt.
- Swagger: `AddEndpointsApiExplorer()` (`:28`), `AddSwaggerGen()` (`:29`); `UseSwagger()`/`UseSwaggerUI()` kun i Development (`:119-123`).
- `builder.Services.AddEndpoints();` (`:96`) fra MinimalApi.Endpoint – der findes ingen `IEndpoint`-implementeringer og intet `MapEndpoints()`-kald (grep: 0 hits). Reelt no-op. De rigtige endpoints mappes manuelt med `app.MapBasketEndpoints();` (`:129`).
- `app.UseHttpsRedirection();` (`:125`).
- Auth: kun `app.UseAuthorization();` (`:127`). Ingen `AddAuthentication`, `UseAuthentication`, `[Authorize]` eller `RequireAuthorization` (grep: 0 hits). => Ingen autentificering/autorisation på HTTP-endpoints.
- CORS: Ikke fundet (grep `AddCors|UseCors` i src/BasketService.api: 0 hits).
- Health checks: Ikke fundet (grep `HealthCheck`: 0 hits).
- Logging-opsætning: ingen egen konfiguration i Program.cs; standard ASP.NET Core-logging styret af `appsettings.json:5-10` (`Default: Information`, `Microsoft.AspNetCore: Warning`).

### 2.2 Database
```csharp
// Program.cs:31-35
builder.Services.AddDbContext<BasketContext>(c =>
    {
        var connetionString = builder.Configuration.GetConnectionString("BasketConnection");
        c.UseSqlServer(connetionString, SqlOptions => SqlOptions.EnableRetryOnFailure());
    });
```
- Connection string-navn: `BasketConnection` (`Program.cs:33`), værdi i `appsettings.json:3`: LocalDB, `Integrated Security=true`, `Initial Catalog=BasketService.api.BasketDb`. Ingen password i filen.
- Provider: SQL Server (`UseSqlServer`), med `EnableRetryOnFailure()` med standardværdier (`:34`).
- Migrering ved opstart (`Program.cs:102-116`): opretter scope, henter `BasketContext`, kalder `BasketContextSeed.SeedAsync(basketContext, app.Logger)` (`:110`). Fejl logges med `LogError(ex, "An error occurred migrating the DB.")` (`:114`) og appen **fortsætter** uden database.
- `BasketContextSeed.SeedAsync` (`Data/BasketContextSeed.cs:7-28`): kalder `MigrateAsync()` hvis provider er SQL Server (`:14-17`). Ved fejl: rekursiv retry op til 10 gange (`:21` `if (retryForAvailability >= 10) throw;`, `:26` rekursivt kald) – **uden ventetid** mellem forsøg. **Ingen data-seed** (ingen testkurve). Ingen `EnsureCreated`.

### 2.3 RabbitMQ-forbindelse
```csharp
// Program.cs:37-49
builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        Uri = new Uri(
            builder.Configuration["RabbitMQ:Uri"]
            ??
            "amqp://***:***@localhost:5672/"),   // maskeret her; i koden står standard-credentials
        ClientProvidedName = "BasketService"
    };
    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});
```
- URI fra konfigurationsnøglen `RabbitMQ:Uri` (`Program.cs:42`); fallback er en hardcodet lokal URI med indlejret brugernavn/password (`Program.cs:44`, maskeret her).
- Nøglen `RabbitMQ:Uri` er ikke sat i nogen json/yml i repoet (grep `RabbitMQ__Uri|RabbitMQ:Uri|"RabbitMQ"` i *.json, *.yml, *.yaml, *.bicep: 0 hits uden for Program.cs). Lokalt bruges altså altid fallback. I Azure må den sættes som app setting/miljøvariabel (`RabbitMQ__Uri` efter ASP.NET Core-konvention) – Ikke fundet i repoet.
- `ClientProvidedName = "BasketService"` (`:45`) – synligt i RabbitMQ Management UI.
- Singleton, delt af begge consumers og reply-produceren.
- Synkron blokering: `.GetAwaiter().GetResult()` (`:48`) (sync-over-async i en DI-factory).
- `AutomaticRecoveryEnabled`, `TopologyRecoveryEnabled`, `RequestedHeartbeat`, `ConsumerDispatchConcurrency`: Ikke sat i koden (grep: 0 hits). Biblioteksviden: i RabbitMQ.Client 7.x er automatic recovery og topology recovery slået til som standard, og ConsumerDispatchConcurrency er 1.

### 2.4 DI-registreringer (lifetimes)
| Linje | Registrering | Lifetime |
|---|---|---|
| `Program.cs:51` | `IRepository<>` -> `EfRepository<>` | Scoped |
| `:52` | `IReadRepository<>` -> `EfRepository<>` | Scoped (ikke injiceret nogen steder – grep) |
| `:53` | `IAppLogger<>` -> `LoggerAdapter<>` | Scoped |
| `:54` | `IBasketService` -> `Services.BasketService` | Scoped |
| `:55` | `IBasketQueryService` -> `BasketQueryService` | Scoped (ikke injiceret nogen steder – grep) |
| `:58` | `BasketMessageRegistry` | Singleton |
| `:61-64` | ensrettede handlers: AddItem, Delete, SetQuantities, Transfer (`IBasketMessageHandler<T>`) | Scoped |
| `:65` | `IBasketMessageHandler<GetBasketByIdMessage, GetBasketByIdReply>` | Scoped |
| `:68-71` | 4 x `IBasketMessageHandlerAdapter` (`BasketReplyHandlerAdapter<GetBasketById,…>`, `<PrepareBasketForCheckout, IBasketReply>`, `<CompleteBasketCheckout, BasketCheckoutCompleted>`, `<ReleaseBasketCheckout, BasketCheckoutReleased>`) | Scoped |
| `:74` | `IBasketMessageDispatcher` -> `BasketMessageDispatcher` | Singleton |
| `:77` | `IBasketMessageProcessor` -> `BasketMessageProcessor` | Scoped |
| `:80` | `IBasketMessageDeserializer` -> `BasketMessageDeserializer` | Singleton |
| `:81` | `IBasketMessageDeserializerResolver` -> `BasketMessageDeserializerResolver` | Singleton |
| `:84` | `IBasketMessageSerializer` -> `BasketMessageSerializer` | Scoped |
| `:87` | `AddHostedService<BasketRabbitMqMessageConsumer>` | Hosted (singleton) |
| `:88` | `AddHostedService<BasketRabbitMqRequestConsumer>` | Hosted (singleton) |
| `:89` | `IBasketRabbitMQReplyProducer` -> `BasketRabbitMQReplyProducer` | Singleton |
| `:92-94` | checkout-handlers Prepare/Complete/Release (under kommentaren `//Forbidden`, `:91`) | Scoped |

- Ingen captive dependency: singletons (dispatcher, resolver, producer) afhænger kun af singletons eller `IServiceScopeFactory`; dispatcheren opretter selv scope til handlerne (`Messaging/BasketMessageDispatcher.cs:20` og `:38`).
- Kommentaren `//Forbidden` (`Program.cs:91`) er uforklaret – Usikker på hvad den betyder (måske "checkout-delen"); ingen effekt på koden.

### 2.5 Hosted services
- `BasketRabbitMqMessageConsumer` (`Messaging/Consumers/BasketRabbitMqMessageConsumer.cs:11`) og `BasketRabbitMqRequestConsumer` (`Messaging/Consumers/BasketRabbitMqRequestConsumer.cs:11`) arver begge fra `BackgroundService` og holder sig i live med `await Task.Delay(Timeout.Infinite, stoppingToken);` (MessageConsumer `:102-104`, RequestConsumer `:92-94`).
- `StopAsync` lukker og disposer kanalen (MessageConsumer `:107-120`, RequestConsumer `:97-108`).

### 2.6 Porte / adresse
- `launchSettings.json:9`: https 62001, http 62002.
- Gatewayens dev-cluster forventer `https://localhost:7102/` (`src/ApiGateway/appsettings.Development.json:21`); README kører derfor Basket med `--no-launch-profile -- --urls "https://localhost:7102"` (`src/ApiGateway/README.md:405`).
- Gateway-rute: `/api/baskets/{**remainder}` -> fjerner præfiks og sætter `/basket` foran (`src/ApiGateway/appsettings.json:117-121`). `UseBasketService` er `false` i `src/ApiGateway/appsettings.json:5` og `true` i `src/ApiGateway/appsettings.Production.json:5`.

---

## 3. HTTP-endpoints (`Endpoints/BasketEndpoints.cs`)

Gruppe: `app.MapGroup("/basket").WithTags("Basket")` (`:11-12`).

| Metode | Rute | Handler | Fil:linje | Hvad den gør | Svar |
|---|---|---|---|---|---|
| POST | `/basket/{username}/items` | `AddItemToBasket` | map `:14-15`, impl `:31-48` | Body `AddBasketItemRequest(CatalogItemId, Price, Quantity=1)` (`Requests/AddBasketItemRequest.cs:3-6`). Afviser `Quantity < 0` (`:36-39`). Kalder `IBasketService.AddItemToBasket` (`:41-45`) som opretter kurv hvis ingen findes for brugernavnet. | 400 ved negativt antal, ellers 200 med hele `Basket`-entiteten (`:47`) |
| DELETE | `/basket/{basketId:int}` | `DeleteBasket` | map `:18-19`, impl `:50-57` | Sletter kurv via id (`BasketService.cs:39-50`) | 204 / 404 (`:56`) |
| PUT | `/basket/{basketId:int}/items/quantities` | `SetQuantities` | map `:22-23`, impl `:59-81` | Body `UpdateBasketQuantitiesRequest(Dictionary<string,int> Quantities)` (`Requests/UpdateBasketQuantitiesRequest.cs:3-4`). Nøglen er **BasketItem.id som tekst** (`BasketService.cs:60`). Antal 0 fjerner linjen (`BasketService.cs:66`). | 400 hvis null eller negativt (`:64-69`), 404 hvis kurv ikke findes (`:75-78`), ellers 200 + `Basket` (`:80`) |
| POST | `/basket/transfer` | `TransferBasket` | map `:25-26`, impl `:83-92` | Body `TransferBasketRequest(AnonymousId, Username)` (`Requests/TransferBasketRequest.cs:3-5`). Flytter anonym kurv til bruger (`BasketService.cs:71-89`). | Altid 204 (`:91`), også hvis anonym kurv ikke findes (`BasketService.cs:75`) |

- Ingen GET-endpoint (kurven kan ikke læses via HTTP; kun via `GetBasketByIdMessage` på RabbitMQ). Bekræftet i `docs/status.md:85-86`.
- Endpoints returnerer domæneentiteten `Basket` direkte (ingen response-DTO) (`:47`, `:80`).
- Ingen auth og ingen ejerskabstjek på HTTP (alle kan slette/ændre en kurv ud fra et fortløbende int-id).

---

## 4. RabbitMQ i detaljer

### 4.1 Køer og exchanges
| Kø | Erklæret | durable | exclusive | autoDelete | arguments |
|---|---|---|---|---|---|
| `basket.messages` | `BasketRabbitMqMessageConsumer.cs:41-47` | true (`:43`) | false (`:44`) | false (`:45`) | `null` (`:46`) |
| `basket.requests` | `BasketRabbitMqRequestConsumer.cs:36-42` | true (`:38`) | false (`:39`) | false (`:40`) | `null` (`:41`) |

- Ingen exchanges erklæres og ingen `QueueBind` (grep `ExchangeDeclare|QueueBind`: 0 hits). Begge køer bruges via **default exchange** (direct, routing key = kønavn).
- Ingen `x-dead-letter-exchange`, `x-message-ttl`, `x-max-length` e.l. (`arguments: null` begge steder; grep `x-dead|x-message-ttl`: 0 hits).
- `basket.requests` erklæres også af OrderService med identiske argumenter (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:49-55`, durable true, arguments null). Argumenterne skal matche; ellers giver RabbitMQ en kanalfejl (PRECONDITION_FAILED – biblioteks-/brokerviden).
- Kønavne er hardcodede strenglitteraler, gentaget to gange i hver consumer: `"basket.messages"` (`MessageConsumer:42` og `:94`), `"basket.requests"` (`RequestConsumer:37` og `:85`). Ingen konstantklasse (OrderService har `CheckoutQueues`, `src/OrderService.api/Messages/CheckoutQueues.cs:6-19`).
- Reply-køen erklæres ikke af Basket – den ejes af afsenderen (OrderService: `order.checkout.replies`, `CheckoutQueues.cs:14`).

### 4.2 Consumer-indstillinger
- **Prefetch/BasicQos**: ja, `prefetchCount: 1, prefetchSize: 0, global: false` (`MessageConsumer:35-39`, `RequestConsumer:30-34`). Én ukvitteret besked ad gangen pr. kanal.
- **autoAck: false** (manuel kvittering) (`MessageConsumer:93-97`, `RequestConsumer:84-88`).
- Consumer-type: `AsyncEventingBasicConsumer` med `ReceivedAsync`-event (push) (`MessageConsumer:49-51`, `RequestConsumer:44-46`).
- Kanaler: hver consumer opretter sin egen kanal (`MessageConsumer:32-33`, `RequestConsumer:27-28`), gemt i feltet `_channel`. Reply-produceren opretter en **ny kanal pr. publish** (`Producers/BasketRabbitMQReplyProducer.cs:28`, `await using`). Ingen kanal deles mellem consumers.

### 4.3 Ack/Nack – alle steder
| Fil:linje | Kald | multiple | requeue | Hvornår |
|---|---|---|---|---|
| `BasketRabbitMqMessageConsumer.cs:74-77` | `BasicAckAsync` | false | – | Efter `processor.ProcesMessageAsync` er færdig (inkl. DB-commit) |
| `BasketRabbitMqMessageConsumer.cs:85-89` | `BasicNackAsync` | false | **false** | Enhver exception i try-blokken |
| `BasketRabbitMqRequestConsumer.cs:66-69` | `BasicAckAsync` | false | – | Efter `ProcessRequestAsync` (inkl. handler, DB-commit **og** publicering af reply) |
| `BasketRabbitMqRequestConsumer.cs:76-80` | `BasicNackAsync` | false | **false** | Enhver exception i try-blokken |

- `BasicReject`: Ikke fundet (grep: 0 hits).
- Da køerne ikke har DLX, betyder `requeue: false` at beskeden **slettes permanent** af brokeren.

### 4.4 Fejlscenarier ved modtagelse
- **Exception generelt**: alt i `ReceivedAsync` er inde i `try` (`MessageConsumer:53-78`, `RequestConsumer:48-70`) -> `catch (Exception ex)` -> `LogError` + `BasicNack(requeue:false)`. Ingen retry, ingen skelnen mellem forbigående (DB nede) og permanente fejl.
- **Ugyldig JSON**: `JsonSerializer.Deserialize<BasketMessageEnvelope>` kaster `JsonException` (`MessageConsumer:58-62`, `RequestConsumer:52-54`); JSON-literal `null` giver eksplicit `JsonException("Failed to deserialize BasketMessageEnvelope.")`. -> nack, tabt.
- **Manglende messageType/payload**: resolveren kaster `InvalidOperationException` (`Deserialization/Resolver/BasketMessageDeserializerResolver.cs:24-28` og `:30-34`) -> nack.
- **Ugyldig payload-JSON / null**: `BasketMessageDeserializer.cs:25-30` kaster `JsonException` -> nack.
- **Ukendt beskedtype**: `BasketMessageRegistry.GetMessageType` kaster `InvalidOperationException($"Unknown basket message type: {messageType}")` (`Messaging/Registry/BasketMessageRegistry.cs:32-35`) -> nack. Opslaget er case-sensitivt (`StringComparer.Ordinal`, `:8`).
- **Kendt type på forkert kø**:
  - Request-type (fx `PrepareBasketForCheckout`) på `basket.messages`: `GetRequiredService(IBasketMessageHandler<T>)` kaster, da der ikke er en ensrettet handler (`BasketMessageDispatcher.cs:22-24`) -> nack.
  - Ensrettet type (fx `AddItemToBasketMessage`) på `basket.requests`: ingen adapter -> `InvalidOperationException("No reply for handler registered for …")` (`BasketMessageDispatcher.cs:44-47`) -> nack, intet reply.
  - Reply-typer står også i registry (`BasketMessageRegistry.cs:15, 18, 19, 22, 25`), så fx `"BasketPrepared"` kan deserialiseres som indgående, men fejler i dispatcheren på samme måde.
- **Handler returnerer null-reply**: `InvalidOperationException` i dispatcher (`BasketMessageDispatcher.cs:54`) og igen i processor (`Processors/BasketMessageProcessor.cs:44-46`) -> nack.

### 4.5 Publicering af replies (`Producers/BasketRabbitMQReplyProducer.cs`)
```csharp
// BasketRabbitMQReplyProducer.cs:23-47
if (string.IsNullOrWhiteSpace(replyContext.ReplyTo))
    throw new InvalidOperationException("Cannont publish reply: ReplyTo is missing.");
await using var channel = await _connection.CreateChannelAsync(cancellationToken: token);
var properties = new BasicProperties
{
    ContentType = "application/json",
    Type = messageType,
    CorrelationId = replyContext.CorrelationId,
    DeliveryMode = DeliveryModes.Persistent
};
var body = Encoding.UTF8.GetBytes(payload);
//TODO:
await channel.BasicPublishAsync(exchange: string.Empty, routingKey: replyContext.ReplyTo,
    mandatory: false, basicProperties: properties, body: body, cancellationToken: token);
```
- Exchange: `string.Empty` = default exchange (`:42`). Routing key: `replyContext.ReplyTo` (`:43`).
- `mandatory: false` (`:44`) – hvis reply-køen ikke findes, smider brokeren beskeden stille væk (ingen basic.return).
- BasicProperties (`:30-36`):
  - `ContentType = "application/json"` (`:32`)
  - `Type = messageType` (`:33`) – reply-typens klassenavn (fx `BasketPrepared`), sat i processoren (`BasketMessageProcessor.cs:49`).
  - `CorrelationId = replyContext.CorrelationId` (`:34`) – kopieret fra requestens AMQP-property.
  - `DeliveryMode = DeliveryModes.Persistent` (`:35`).
  - **Ikke sat**: `MessageId`, `ReplyTo`, `Expiration`, `Headers`, `Timestamp`, `AppId` (Ikke fundet i filen).
- **Publisher confirms: nej.** `CreateChannelAsync(cancellationToken: token)` uden `CreateChannelOptions` (`:28`); grep `publisherConfirm|CreateChannelOptions|ConfirmSelect` i Basket: 0 hits. Til sammenligning bruger OrderService `publisherConfirmationsEnabled: true` og `mandatory: true` (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-46` og `:73`).
- `//TODO:` står lige over publish (`:40`) – uafsluttet.
- **Hvor kommer reply-køen fra?** Fra requestens AMQP-property `ReplyTo` (`BasketRabbitMqRequestConsumer.cs:56-58`: `new BasketReplyContext(eventArgs.BasicProperties.ReplyTo, eventArgs.BasicProperties.CorrelationId)`). Den er **ikke** hardcodet i Basket, og envelopens eget `ReplyTo`-felt (`BasketMessageEnvelope.cs:18`) læses aldrig (grep `.ReplyTo`: kun `RequestConsumer:57` og `Producer:23,43`). OrderService sætter begge til `order.checkout.replies` (`CheckoutRequestProducer.cs:35` envelope, `:65` property).
- `BasketReplyContext` = `record(string? ReplyTo, string? CorrelationId)` (`Messaging/Context/BasketReplyContext.cs:3-5`).
- `basket.messages` sender aldrig reply (ensrettet).

---

## 5. Beskeder og envelopes

### 5.1 Envelope ind: `BasketMessageEnvelope` (`Messaging/Envelopes/BasketMessageEnvelope.cs:10-19`)
```csharp
public sealed record BasketMessageEnvelope(
    Guid MessageId, Guid CheckoutId, Guid CorrelationId, Guid? CausationId,
    string MessageType, int SchemaVersion, DateTime SentAtUtc, string? ReplyTo,
    [property: JsonConverter(typeof(PayloadAsStringConverter))] string Payload);
```
| Felt | Brugt hvor | Bemærkning |
|---|---|---|
| `MessageId` | `BasketReplyEnvelope.cs:30` (bliver `causationId` i reply) | Ikke brugt til dublet-tjek |
| `CheckoutId` | `BasketReplyEnvelope.cs:15` (afgør kuvert-reply), `:28` (kopieres) | `Guid.Empty` på gamle beskeder |
| `CorrelationId` | `BasketReplyEnvelope.cs:19-21` | Fallback til AMQP-property |
| `CausationId` | Ikke brugt (grep) | |
| `MessageType` | `Resolver:24`, `:36` | Type-streng til registry |
| `SchemaVersion` | Ikke brugt (grep) | Ingen versionstjek |
| `SentAtUtc` | Ikke brugt (grep) | `DateTime` her, `DateTimeOffset` i OrderService (`src/OrderService.api/Messages/CheckoutMessageEnvelope.cs:13`) |
| `ReplyTo` | Ikke brugt | AMQP-property bruges i stedet |
| `Payload` | `Resolver:30`, `:38` | Altid tekst pga. converteren |

Envelopen deserialiseres med `JsonSerializerDefaults.Web` (camelCase, case-insensitiv) (`MessageConsumer:60`, `RequestConsumer:52`).

### 5.2 `PayloadAsStringConverter` (`Messaging/Envelopes/PayloadAsStringConverter.cs:11-28`)
```csharp
public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
{
    if (reader.TokenType == JsonTokenType.String) { return reader.GetString(); }   // :15-18
    using var document = JsonDocument.ParseValue(ref reader);                      // :20
    return document.RootElement.GetRawText();                                      // :21
}
```
- **Hvorfor**: to kuvertformater lever side om side. Det gamle Basket-format har `payload` som en JSON-**streng** (`docs/status.md:87-88`: "payload er en **streng**"). OrderService' checkout-kuvert har `payload` som et JSON-**objekt** (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:36`: `JsonSerializer.SerializeToElement(...)`; `CheckoutMessageEnvelope.cs:15`: `JsonElement Payload`). Converteren normaliserer begge til rå JSON-tekst, så resolver/deserializer ikke skal ændres (kommentaren `PayloadAsStringConverter.cs:6-10`). Det er en "tolerant reader" / bagudkompatibilitet.
- `Write` skriver værdien som en JSON-streng (`:24-27`) – bruges ikke til replies (de bygges som anonymt objekt, se 5.3).
- Usikker: om en JSON-`null`-payload rammer converteren eller tildeles direkte. Biblioteksviden: System.Text.Json kalder som standard ikke en converter for `null` på referencetyper (`HandleNull = false`), så `Payload` bliver `null` og afvises af resolveren (`Resolver:30-34`). Afvises under alle omstændigheder.

### 5.3 Envelope ud: `BasketReplyEnvelope` (`Messaging/Envelopes/BasketReplyEnvelope.cs:10-40`)
- `IsCheckoutRequest(request) => request.CheckoutId != Guid.Empty` (`:15`). Kun checkout-requests får kuvert-reply; gamle requests (fx `GetBasketByIdMessage` uden CheckoutId) får kun rå payload (`BasketMessageProcessor.cs:51-54`).
- `Build(...)` (`:17-39`):
  - `correlationId` = envelopens `CorrelationId`, ellers AMQP-property parset som Guid, ellers `Guid.Empty` (`:19-21`).
  - Payload-JSON parses til `JsonDocument` og indlejres som **objekt** (`:23`, `:35`) – matcher OrderService' `JsonElement Payload`.
  - Felter: `messageId = Guid.NewGuid()` (`:27`), `checkoutId = request.CheckoutId` (`:28`), `correlationId` (`:29`), `causationId = request.MessageId` (eller null) (`:30`), `messageType` (`:31`), `schemaVersion = 1` hardcodet (`:32`), `sentAtUtc = DateTimeOffset.UtcNow` (`:33`), `replyTo = null` (`:34`), `payload` (`:35`).
  - Serialiseres med Web-defaults (camelCase) (`:12`, `:38`).
- OrderService matcher reply på `CheckoutId` og ignorerer reply hvis `CorrelationId` ikke er den forventede (`src/OrderService.api/Services/CheckoutProcessManager.cs:194-204`). Derfor skal begge kopieres (kommentar `BasketReplyEnvelope.cs:6-9`).

### 5.4 Indkommende beskedtyper
Type-strengen er `nameof(Klasse)` (`BasketMessageRegistry.cs:10-25`).

Kø `basket.messages` (ensrettede, ingen reply):
| MessageType | Record (fil:linje) | Felter | Handler |
|---|---|---|---|
| `AddItemToBasketMessage` | `Messages/AddItemToBasketMessage.cs:5-9` | `string Username, int CatalogItemid, decimal price, int Quantity = 1` | `Handlers/AddItemToBasketMessageHandler.cs:15-24` -> `BasketService.AddItemToBasket` |
| `DeleteBasketMessage` | `Messages/DeleteBasketMessage.cs:5-6` | `int BasketId` | `Handlers/DeleteBasketMessageHandler.cs:15-20` -> `DeleteBasketAsync` (bool ignoreres) |
| `SetBasketQuantitiesMessage` | `Messages/SetBasketQuantitiesMessage.cs:5-7` | `int BasketId, Dictionary<string,int> Quantities` | `Handlers/SetBasketQuantitesMessageHandler.cs:14-20` (Result ignoreres, `:18`) |
| `TransferBasketMessage` | `Messages/TransferBasketMessage.cs:5` | `string AnonmousId` (stavefejl), `string Username` | `Handlers/TransferBasketMessageHandler.cs:14-19` |

Kø `basket.requests` (request/reply via adapter):
| MessageType ind | Record (fil:linje) | Felter | Reply-type(r) ud |
|---|---|---|---|
| `GetBasketByIdMessage` | `Messages/GetBasketByIdMessage.cs:5-6` | `int basketId` | `GetBasketByIdReply(Basket basket)` (`Replies/GetBasketByIdReply.cs:6`) |
| `PrepareBasketForCheckout` | `Messages/PrepareBasketForCheckout.cs:5-6` | `int basketId, string buyerId` | `BasketPrepared(List<BasketPreparedDTO> items)` (`Replies/BasketPrepared.cs:6`) eller `BasketPreparationRejected(string reason)` (`Replies/BasketPreparationRejected.cs:5`) |
| `CompleteBasketCheckout` | `Messages/CompleteBasketCheckout.cs:5` | `int basketId, string buyerId, int orderId` | `BasketCheckoutCompleted(EmptyDto dto)` (`Replies/BasketCheckoutCompleted.cs:6`) |
| `ReleaseBasketCheckout` | `Messages/ReleaseBasketCheckout.cs:5` | `int basketId, string buyerId, string reason` | `BasketCheckoutReleased(EmptyDto dto)` (`Replies/BasketCheckoutReleased.cs:6`) |

### 5.5 Udgående replies – JSON-form
Serialisering: `JsonSerializer.Serialize(message, message.GetType(), _option)` med Web-defaults (`Serialization/BasketMessageSerializer.cs:12`, `:19`). Brug af runtime-typen betyder at `IBasketReply`-returværdien serialiseres med den konkrete types felter.
- `BasketPrepared` -> `{"items":[{"catalogItemId":…,"quantity":…}]}` (fra `BasketPrepared.cs:6` + `BasketPreparedDTO.cs:6-7`). OrderService læser `Items` / `CatalogItemId` / `Quantity` (`src/OrderService.api/Messages/Basket/BasketPreparedPayload.cs:5`, `BasketLineDto.cs:5-6`).
- `BasketPreparationRejected` -> `{"reason":"…"}`. OrderService læser `Reason` (`BasketPreparationRejectedPayload.cs:5`).
- `BasketCheckoutCompleted` / `BasketCheckoutReleased` -> `{"dto":{}}`. OrderService' payload-klasser er tomme (`BasketCheckoutCompletedPayload.cs:3`, `BasketCheckoutReleasedPayload.cs:3`).
- `GetBasketByIdReply` -> `{"basket":{…hele Basket-entiteten…}}` (entiteten eksponeres direkte, inkl. `id`, `buyerId`, `items`, `totalItems`).
- AMQP `Type`-property = reply-klassenavn (`BasketMessageProcessor.cs:49`), og i checkout-kuverten også `messageType` (`BasketReplyEnvelope.cs:31`).
- Feltnavnene i Basket-records er blandet store/små (`basketId`, `CatalogItemid`, `price`) – virker kun fordi Web-defaults er case-insensitive ved læsning. `AnonmousId` (`TransferBasketMessage.cs:5`) kræver at afsenderen staver nøglen `anonmousId`; `anonymousId` giver `null`.

---

## 6. Pipelinen og EIP-patterns

Flow (request/reply): `BasketRabbitMqRequestConsumer` -> `BasketMessageProcessor.ProcessRequestAsync` -> `BasketMessageDeserializerResolver` -> `BasketMessageRegistry` -> `BasketMessageDeserializer` -> `BasketMessageDispatcher.DispatchRequestAsync` -> `BasketReplyHandlerAdapter<TMessage,TReply>` -> konkret handler -> `IBasketService` -> retur: `BasketMessageSerializer` -> (`BasketReplyEnvelope.Build`) -> `BasketRabbitMQReplyProducer` -> ack.
Flow (ensrettet): `BasketRabbitMqMessageConsumer` -> `ProcesMessageAsync` -> resolver/registry/deserializer -> `DispatchMessageAsync` (reflection) -> handler -> `IBasketService` -> ack.

| Trin | Klasse (fil:linje) | Rolle | EIP-pattern og hvorfor |
|---|---|---|---|
| 1 | `BasketRabbitMqMessageConsumer` / `BasketRabbitMqRequestConsumer` (`…MessageConsumer.cs:29-105`, `…RequestConsumer.cs:25-95`) | Åbner kanal, erklærer kø, QoS, modtager bytes, læser envelope, opretter DI-scope, kalder processor, ack/nack | **Event-Driven Consumer** (push via `AsyncEventingBasicConsumer`, `:49`/`:44`). **Point-to-Point Channel** (kø via default exchange). **Transactional Client**-lignende: manuel ack efter behandling (`autoAck:false`) giver at-least-once. **Competing Consumers** mulig: durable, delt kø + prefetch 1 betyder at flere instanser kan dele køen fair. Request-consumeren udtrækker **Return Address** (`ReplyTo`) og **Correlation Identifier** (`RequestConsumer:56-58`). |
| 2 | `BasketMessageProcessor` (`Processors/BasketMessageProcessor.cs:27-34`, `:37-61`) | Orkestrerer: deserialize -> dispatch -> (serialize -> evt. kuvert -> publish) | Facade/orkestrering. Sammen med handlerne udgør den en **Service Activator**: forbinder en messaging-kanal med en almindelig service (`IBasketService`), som ikke kender til RabbitMQ. |
| 3 | `BasketMessageDeserializerResolver` (`Deserialization/Resolver/BasketMessageDeserializerResolver.cs:20-39`) | Validerer envelope (type/payload ikke tom), slår CLR-type op, kalder deserializer | Del af **Messaging Mapper** (oversætter mellem besked og domæneobjekt). Læser envelopens type-header. |
| 4 | `BasketMessageRegistry` (`Registry/BasketMessageRegistry.cs:8-38`) | Ordbog `string -> Type` | Mapping fra **type-indikator** til datatype. Fordi flere beskedtyper deler én kø (ikke **Datatype Channel**), skal hver besked bære sin type i et header-felt (`MessageType`), som registry slår op. `SchemaVersion` i envelopen svarer til **Format Indicator** (versionsnummer), men bruges ikke. |
| 5 | `BasketMessageDeserializer` (`Deserialization/BasketMessageDeserializer.cs:15-31`) | JSON-tekst -> record der implementerer `IBasketMessage`; tjekker at typen implementerer interfacet (`:20-23`) | **Message Translator** (dataformat JSON -> .NET-objekt) / **Messaging Mapper**. |
| 6 | `BasketMessageDispatcher` (`BasketMessageDispatcher.cs:16-32`, `:34-55`) | Ensrettet: `MakeGenericType` + `GetMethod("HandleAsync")` + `Invoke` (reflection, `:22-30`). Request: henter alle `IBasketMessageHandlerAdapter` og vælger den med matchende `MessageType` (`:40-42`) | **Message Dispatcher**: én kanal, mange "performers" (handlers); dispatcheren vælger performer ud fra beskedens type. Fungerer også som intern type-baseret router (ligner **Content-Based Router**, men inde i processen). |
| 7 | `BasketReplyHandlerAdapter<TMessage,TReply>` (`Handlers/Adapters/BasketReplyHandlerAdapter.cs:5-17`) | Ikke-generisk facade over generisk handler; caster `IBasketMessage` til `TMessage` (`:15`) | GoF **Adapter** (ikke et EIP-pattern). Gør at dispatcheren kan finde request-handlere uden reflection. |
| 8 | Handlers (`Messaging/Handlers/*.cs`) | Pakker beskedfelter ud og kalder `IBasketService` | **Service Activator** (handler kalder samme `IBasketService` som HTTP-endpoints, `BasketEndpoints.cs:41`, `:54`, `:71`, `:87`). Checkout-handlerne er **deltagere** i OrderService' **Process Manager**. `CompleteBasketCheckout` er en (tilstandsbaseret) **Idempotent Receiver** (`BasketService.cs:135-139`). |
| 9 | `BasketMessageSerializer` (`Serialization/BasketMessageSerializer.cs:15-20`) | Reply -> JSON (runtime-type) | **Message Translator** (objekt -> JSON). |
| 10 | `BasketReplyEnvelope` (`Envelopes/BasketReplyEnvelope.cs:17-39`) / `BasketMessageEnvelope` | Pakker payload ind med id'er og type | **Envelope Wrapper** (header-felter rundt om payload). Kopiering af `correlationId` = **Correlation Identifier**; `causationId = request.MessageId` = kausalitetskæde (Message History-lignende, ét led). |
| 11 | `BasketRabbitMQReplyProducer` (`Producers/BasketRabbitMQReplyProducer.cs:17-48`) | Publicerer til `ReplyTo` med `CorrelationId`, `Type`, persistent | **Request-Reply** (Basket er replier), **Return Address** (routing key = ReplyTo), **Correlation Identifier**, **Guaranteed Delivery** kun delvist (persistent, men ingen publisher confirms og `mandatory:false`). |
| – | `PayloadAsStringConverter` | Accepterer to payload-formater | **Message Translator** ved grænsen / tolerant reader (bagudkompatibilitet). |
| – | Kø-opdeling `basket.messages` vs `basket.requests` | Opdelt efter interaktionsform (ensrettet **Command Message** vs **Request-Reply**), ikke efter datatype | Derfor **ikke** Datatype Channel; i stedet type-header + Message Dispatcher. |
| – | Manglende DLX | `requeue:false` uden DLX | **Dead Letter Channel / Invalid Message Channel** findes ikke i Basket. |

Scopes: consumeren opretter et scope (`MessageConsumer:64-65`, `RequestConsumer:60`) for at hente processoren; dispatcheren opretter derefter sit **eget** scope til handleren (`BasketMessageDispatcher.cs:20`, `:38`). Handlerens `BasketContext` lever altså i det inderste scope.

---

## 7. Checkout-handlers linje for linje

### 7.0 Tilstand på Basket-entiteten
- `Basket` har kun `BuyerId`, `_items`, `Items`, `TotalItems` (`Basket.cs:7-10`). **Ingen status, ingen "låst/frosset"-flag, ingen checkoutId/reservation, intet concurrency token.** Grep `IsConcurrencyToken|RowVersion|Timestamp`: 0 hits.
- `IBasketService` har ingen "release"-metode (`Interfaces/IBasketService.cs:7-16`).
- => Kurven låses ikke under checkout. Den kan ændres (HTTP eller `basket.messages`) mellem Prepare og Complete.
- Bemærk: OrderService antager det modsatte: "Afviser Catalog opslaget (CatalogLookupRejected), frigives kurven (ReleasingBasket), for den er allerede låst." (`src/OrderService.api/Services/CheckoutProcessManager.cs:189`).

### 7.1 PrepareBasketForCheckout
Handler: `Messaging/Handlers/PrepareBasketForCheckoutHandler.cs:18-38`; service: `Services/BasketService.cs:101-128`.
1. `cancellationToken.ThrowIfCancellationRequested();` (`Handler:20`) – står **uden for** try, så annullering kaster videre -> nack, intet reply.
2. `try { var preparedBasket = await _basketService.PrepareBasket(message.basketId, message.buyerId);` (`Handler:22-24`).
   - Henter kurv med items via specifikation (`BasketService.cs:103-104`; spec `Specifications/BasketWithItemsSpecification.cs:8-13`).
   - `Guard.Against.Null(basket, nameof(basket), $"Basket with ID {basketId} was not found");` (`:106`) – kaster `ArgumentNullException` hvis kurven ikke findes (Ardalis GuardClauses).
   - `if (basket.BuyerId != buyerId) throw new UnauthorizedAccessException($"Buyer {buyerId} does not own basket {basketId}.");` (`:108-112`) – case-sensitiv strengsammenligning.
   - `if (basket.Items.Count == 0) throw new InvalidOperationException($"Basket {basketId} is empty.");` (`:114-117`).
   - Mapper hver linje til `BasketPreparedDTO(CatalogItemId, Quantity)` (`:119-127`) – uden pris.
   - **Ingen skrivning til DB**, ingen tilstandsændring.
3. Succes: `return new BasketPrepared(preparedBasket);` (`Handler:26`).
4. `catch (UnauthorizedAccessException ex)` (`Handler:28-32`): `LogWarning("Checkout preparation was denied for basket {BasketId}", …)` **uden** exception-objektet, returnerer `BasketPreparationRejected(ex.Message)`.
5. `catch (Exception ex)` (`Handler:33-37`): `LogError(ex, "Checkout preparation failed for basket {BasketId}", …)`, returnerer `BasketPreparationRejected(ex.Message)`. Fanger: kurv ikke fundet, tom kurv, **og** DB-/infrastrukturfejl.

Replies:
| Situation | Reply | reason |
|---|---|---|
| OK | `BasketPrepared { items }` | – |
| Kurv findes ikke | `BasketPreparationRejected` | `ArgumentNullException.Message` med "Basket with ID {id} was not found" (Usikker på præcis tekst: .NET tilføjer typisk " (Parameter 'basket')") |
| Forkert køber | `BasketPreparationRejected` | "Buyer {buyerId} does not own basket {basketId}." |
| Tom kurv | `BasketPreparationRejected` | "Basket {basketId} is empty." |
| DB-fejl e.l. | `BasketPreparationRejected` | exceptionens tekst |

Dublet: læse-only, så en gentaget besked giver blot et nyt reply med samme indhold (hvis kurven er uændret), nyt `messageId` og samme `correlationId`. Naturligt idempotent. OrderService ignorerer reply med forkert/gammelt CorrelationId (`CheckoutProcessManager.cs:201-204`).

### 7.2 CompleteBasketCheckout
Handler: `Messaging/Handlers/CompleteBasketCheckoutHandler.cs:16-23`; service: `Services/BasketService.cs:130-150`.
```csharp
// BasketService.cs:130-150
public async Task<EmptyDto> CompleteBasketCheckout(int basketId, string buyerId, int orderId)
{
    var basketSpec = new BasketWithItemsSpecification(basketId);
    var basket = await _basketRepository.FirstOrDefaultAsync(basketSpec);
    // Kurven er allerede ryddet (fx en gentaget besked): svar ok, ellers hænger checkouten uden svar
    if (basket is null) { return new EmptyDto(); }
    if (basket.BuyerId != buyerId)
        throw new UnauthorizedAccessException($"Buyer {buyerId} does not own basket {basketId}.");
    await _basketRepository.DeleteAsync(basket);
    return new EmptyDto();
}
```
1. Cancel-tjek (`Handler:18`).
2. `CompleteBasketCheckout(message.basketId, message.buyerId, message.orderId)` (`Handler:20`).
   - Henter kurv (`:132-133`).
   - **Findes ikke -> returnerer `EmptyDto` = succes** (`:136-139`). Det er den bevidste idempotens (kommentar `:135`).
   - Forkert køber -> `UnauthorizedAccessException` (`:141-145`). **Fanges ikke i handleren** -> bobler op gennem adapter/dispatcher/processor -> `RequestConsumer:71-80`: `LogError` + `BasicNack(requeue:false)`. **Intet reply sendes**; beskeden er tabt.
   - `DeleteAsync(basket)` (`:147`) – sletter kurven; `BasketItems` slettes via FK med `ON DELETE CASCADE` (`Migrations/20261022162919_InitialCreate.cs:40-45`). Biblioteksviden: Ardalis `RepositoryBase.DeleteAsync` kalder `SaveChangesAsync`, så sletningen er committet før metoden returnerer.
   - `orderId` modtages men bruges ikke (`:130`; ingen reference i metodens krop).
3. `return new BasketCheckoutCompleted(dto);` (`Handler:22`).

Rækkefølge: DB-commit (`BasketService.cs:147`) -> reply publiceres (`BasketMessageProcessor.cs:56-60`) -> ack (`RequestConsumer:66-69`). Reply sendes altså **efter** commit.

Dublet: anden gang er kurven væk -> samme `BasketCheckoutCompleted`. Idempotent via tilstand (ikke via MessageId).

### 7.3 ReleaseBasketCheckout
```csharp
// ReleaseBasketCheckoutHandler.cs:8-16
public class ReleaseBasketCheckoutHandler : IBasketMessageHandler<ReleaseBasketCheckout, BasketCheckoutReleased>
{
    public async Task<BasketCheckoutReleased> HandleAsync(ReleaseBasketCheckout message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EmptyDto dto = new EmptyDto();
        return new BasketCheckoutReleased(dto);
    }
}
```
- Ingen afhængigheder (ingen constructor, ingen `IBasketService`), ingen DB, ingen logging.
- `basketId`, `buyerId`, `reason` (`Messages/ReleaseBasketCheckout.cs:5`) ignoreres – ingen validering, intet ejerskabstjek.
- Returnerer altid `BasketCheckoutReleased` (`:14`), også hvis kurven ikke findes.
- Konsistent med at Prepare intet låser: der er intet at frigive. Kompensationen er en **no-op**.
- Dublet: trivielt idempotent.
- Metoden er `async` uden `await` (giver compiler-advarsel CS1998 – biblioteks/compiler-viden).

### 7.4 Samlet: hvad sker hvis kurven ikke findes
| Besked | Resultat |
|---|---|
| `PrepareBasketForCheckout` | `BasketPreparationRejected` (reason: not found) |
| `CompleteBasketCheckout` | `BasketCheckoutCompleted` (behandles som allerede gennemført) |
| `ReleaseBasketCheckout` | `BasketCheckoutReleased` (tjekker slet ikke) |
| `GetBasketByIdMessage` | `Guard.Against.Null` kaster (`BasketService.cs:96`) -> nack, **intet reply** |

Checkout-requests fra OrderService har `CheckoutId` sat (`CheckoutRequestProducer.cs:31`), så de får kuvert-reply (`BasketMessageProcessor.cs:52-54`).

---

## 8. Database

- DbContext: `BasketContext` (`Data/BasketContext.cs:7-20`), `DbSet<Basket> Baskets` (`:12`), `DbSet<BasketItem> BasketItems` (`:13`). `ApplyConfigurationsFromAssembly` (`:18`), men der findes ingen `IEntityTypeConfiguration`-klasser (grep: 0 hits) -> rene EF-konventioner (backing field `_items` findes via konvention).
- Database: `BasketService.api.BasketDb` på LocalDB (`appsettings.json:3`).
- Migrationer: kun én, `20261022162919_InitialCreate` (`Migrations/20261022162919_InitialCreate.cs:8`; `Designer.cs:14`). EF ProductVersion 8.0.2 (`Designer.cs:22`).
- Tabeller (`InitialCreate.cs:13-51`):
  - `Baskets`: `id int IDENTITY(1,1)` PK `PK_Baskets` (`:17-18`, `:23`), `BuyerId nvarchar(max) NOT NULL` (`:19`).
  - `BasketItems`: `id int IDENTITY(1,1)` PK `PK_BasketItems` (`:30-31`, `:39`), `UnitPrice decimal(18,2) NOT NULL` (`:32`), `Quantity int NOT NULL` (`:33`), `CatalogItemId int NOT NULL` (`:34`), `BasketId int NOT NULL` (`:35`); FK `FK_BasketItems_Baskets_BasketId` -> `Baskets.id`, `ON DELETE CASCADE` (`:40-45`); index `IX_BasketItems_BasketId` (`:48-51`).
- Nøglekolonnen hedder `id` med lille begyndelsesbogstav, fordi `BaseEntity` har `public virtual int id` (`Entities/BaseEntity.cs:7`).
- **Intet index og ingen unik constraint på `BuyerId`** (ingen `CreateIndex` for den; `nvarchar(max)` kan ikke indekseres direkte). Alle opslag efter køber (`BasketWithItemsSpecification.cs:15-20`, `BasketQueryService.cs:17-20`) laver table scan.
- Concurrency tokens: ingen (grep: 0 hits).
- Seed: ingen data (se 2.2).
- Deles databasen? Nej: connection string-navnet `BasketConnection` og DB-navnet findes kun i BasketService (grep i *.cs, *.json, *.yml uden for mappen: kun omtale i `docs/status.md:410`). Ingen anden service refererer `BasketContext`. Web har sin egen kurv i `CatalogDb` (`docs/status.md:97-98`).
- Data access: Ardalis Specification-repository (`Data/EfRepository.cs:6-11`). Biblioteksviden: `AddAsync`, `UpdateAsync`, `DeleteAsync` i `RepositoryBase` (v7) kalder hver især `SaveChangesAsync`.

---

## 9. Logging

Alle logkald i servicen:
| Fil:linje | Niveau | Template | Struktureret? |
|---|---|---|---|
| `Program.cs:100` | Information | "App created..." | ja (ingen parametre) |
| `Program.cs:102` | Information | "Migrating Database..." | ja |
| `Program.cs:114` | Error (+ex) | "An error occurred migrating the DB." | ja |
| `Data/BasketContextSeed.cs:25` | Error (+ex) | "Basket database migration failed. Retrying attempt {RetryAttempt}" | ja |
| `BasketRabbitMqMessageConsumer.cs:81-83` | Error (+ex) | "Failed to process RabbitMQ message" | ja, men **ingen id'er** (hverken MessageId, MessageType eller CorrelationId) |
| `BasketRabbitMqMessageConsumer.cs:99-100` | Information | "Basket RabbitMQ message consumer started." | ja |
| `BasketRabbitMqMessageConsumer.cs:110-111` | Information | "Stopping Basket RabbitMQ message consumer." | ja |
| `BasketRabbitMqRequestConsumer.cs:73-74` | Error (+ex) | "Failed to process basket request {MessageId} with correlation {CorrelationId}" (fra AMQP-properties) | ja |
| `BasketRabbitMqRequestConsumer.cs:90` | Information | "Basket RabbitMQ request consumer started." | ja |
| `BasketRabbitMqRequestConsumer.cs:99` | Information | "Stopping Basket RabbitMQ request consumer." | ja |
| `PrepareBasketForCheckoutHandler.cs:30` | Warning (uden ex) | "Checkout preparation was denied for basket {BasketId}" | ja |
| `PrepareBasketForCheckoutHandler.cs:35` | Error (+ex) | "Checkout preparation failed for basket {BasketId}" | ja |
| `Services/BasketService.cs:62` | Information | `$"Updating quantity of item ID:{item.id} to {quantity}."` | **nej – string-interpolation** via `IAppLogger` (`Logging/LoggerAdapter.cs:12-15`); desuden overflødigt `if (_logger != null)` |

- **CorrelationId**: logges kun ved fejl i request-consumeren (`RequestConsumer:73-74`). **CheckoutId logges aldrig** (grep `CheckoutId` i logkald: 0 hits). Ingen `BeginScope` (Ikke fundet).
- Ingen log ved succesfuld behandling af en besked og ingen log af modtaget beskedtype.
- **Følsomme data**: `buyerId` logges ikke som parameter, men indgår i exception-teksterne (`BasketService.cs:110-111`, `:143-144`). Complete-fejlen logges med exception-objektet (`RequestConsumer:73`), så buyerId havner i loggen. Ved Prepare logges Unauthorized uden ex (`Handler:30`), men teksten med buyerId sendes til OrderService som `reason` (`Handler:31`). `BuyerId` er brugernavn eller anonymt cookie-id (`docs/status.md:89-90`). Brugernavnet står også i HTTP-ruten `/basket/{username}/items` (`BasketEndpoints.cs:14`); ASP.NET Core-request-logs er på Warning (`appsettings.json:8`), så ruten logges ikke som standard på Information.

---

## 10. Validering

Indkommende beskeder:
- Envelope: kun at JSON kan parses (`MessageConsumer:58-62`, `RequestConsumer:52-54`). `MessageType` og `Payload` må ikke være tomme (`Resolver:24-34`). `MessageType` skal findes i registry (`Registry:30-35`). Type skal implementere `IBasketMessage` (`Deserializer:20-23`). Payload må ikke være tom/whitespace (`Deserializer:17`).
- Ikke valideret: `SchemaVersion`, `SentAtUtc`, `MessageId` (dubletter), `CheckoutId`, `CorrelationId`.
- `ReplyTo` valideres først **efter** handleren har kørt (`Producer:23-26`).
- Payload-felter: ingen eksplicit validering i handlers. Manglende felter får default-værdier (System.Text.Json). Konsekvenser:
  - `AddItemToBasketMessage` uden `username` -> `new Basket(null)` -> DB-fejl, fordi `BuyerId` er NOT NULL (`InitialCreate.cs:19`) -> nack.
  - Negativt antal -> `Guard.Against.OutOfRange` kaster (`BasketItem.cs:21`, `:28`) -> nack. Antal 0 er tilladt og giver en linje med 0.
  - Pris: aldrig valideret (negativ pris accepteres).
  - `SetBasketQuantitiesMessage` med `quantities: null` -> `NullReferenceException` ved `TryGetValue` (`BasketService.cs:60`) -> nack.
  - Checkout-beskeder: `buyerId`/`basketId` valideres kun indirekte via ejerskabstjekket.

HTTP:
- AddItem: kun `Quantity < 0` (`BasketEndpoints.cs:36-39`); pris, catalogItemId og username valideres ikke.
- SetQuantities: `Quantities` ikke null og ingen negative værdier (`:64-69`).
- Delete: `{basketId:int}` route-constraint (`:18`).
- Transfer: ingen validering (`:83-92`).
- Ingen DataAnnotations, ingen FluentValidation (Ikke fundet).
- Prisen kommer fra klienten (`AddBasketItemRequest.cs:5`). Det afbødes ved checkout, fordi Prepare kun sender `CatalogItemId`+`Quantity` (`BasketPreparedDTO.cs:6-7`) og OrderService henter pris hos Catalog.

---

## 11. Fejl, risici og mangler (konkret)

1. **Tabte beskeder ved enhver fejl**: `BasicNack(requeue:false)` (`MessageConsumer:85-89`, `RequestConsumer:76-80`) på køer uden DLX (`arguments: null`, `MessageConsumer:46`, `RequestConsumer:41`). Også forbigående fejl (DB nede, RabbitMQ-blip) giver permanent tab. Mangler Dead Letter Channel og retry.
2. **Reply kan forsvinde mens request er kvitteret**: ingen publisher confirms (`Producer:28`) og `mandatory:false` (`Producer:44`). Request ackes bagefter (`RequestConsumer:66-69`), så broker-fejl eller manglende reply-kø opdages ikke. `//TODO:` (`Producer:40`).
3. **ReplyTo tjekkes for sent**: handleren (fx Complete med `DeleteAsync`, `BasketService.cs:147`) kører først; `ReplyTo`-tjekket ligger i produceren (`Producer:23-26`). Mangler ReplyTo, er kurven slettet, men intet reply sendes og beskeden nackes.
4. **Complete med forkert køber giver intet reply**: exception fanges ikke (`CompleteBasketCheckoutHandler.cs:16-23`, `BasketService.cs:141-145`) -> nack -> OrderService venter. Det samme gælder `GetBasketByIdMessage` for ukendt kurv (`BasketService.cs:96`). OrderService har en `CheckoutDeadlineWorker` (`src/OrderService.api/Workers/CheckoutDeadlineWorker.cs:28`, `PeriodicTimer`); om den håndterer manglende Basket-replies er ikke undersøgt her.
5. **Ingen lås mellem Prepare og Complete** (`Basket.cs` har ingen status): kurven kan ændres efter Prepare. Complete sletter alt, også varer tilføjet efter Prepare (`BasketService.cs:147`). Release er en no-op (`ReleaseBasketCheckoutHandler.cs:10-15`). OrderService' antagelse om "låst" kurv (`CheckoutProcessManager.cs:189`) passer ikke med Basket. To samtidige checkouts på samme kurv er ikke forhindret fra Baskets side (mulig konsekvens, ikke testet).
6. **Prepare gør forbigående fejl til permanente afvisninger**: `catch (Exception)` (`PrepareBasketForCheckoutHandler.cs:33-37`) svarer `BasketPreparationRejected` på fx SQL-timeout, og så fejler OrderService checkouten (`CheckoutProcessManager.cs:363-371`). `ex.Message` lækker interne detaljer og buyerId til en anden service.
7. **Ensrettede beskeder er ikke idempotente**: en dublet af `AddItemToBasketMessage` lægger antallet til igen (`Basket.cs:24-25`). `MessageId` tjekkes aldrig (ingen inbox-tabel). Dubletter kan opstå hvis forbindelsen ryger efter DB-commit men før ack (`MessageConsumer:70-77`), eller hvis `StopAsync` lukker kanalen midt i en behandling (`MessageConsumer:113-117`) (mulig konsekvens).
8. **Race condition på ny kurv**: ingen unik constraint på `BuyerId` (`InitialCreate.cs:19`, ingen index). To samtidige `AddItem` for en ny køber kan oprette to kurve; `FirstOrDefaultAsync` vælger derefter en vilkårlig (`BasketService.cs:24-31`). Ingen concurrency token, så samtidige antal-ændringer kan overskrive hinanden (lost update).
9. **Ikke-atomare operationer** (biblioteksviden om at hver repository-metode gemmer): `TransferBasketAsync` gemmer brugerkurven og sletter den anonyme i to commits (`BasketService.cs:87-88`). Et nedbrud imellem giver varer i begge kurve. `AddItemToBasket` gemmer en tom kurv (`:30`) og derefter varen (`:35`).
10. **Opstart**: `IConnection` oprettes synkront (`Program.cs:48`) uden retry. Er RabbitMQ nede ved opstart, fejler resolvingen af de hosted services, og appen starter ikke (forventet adfærd, ikke testet). DB-migrering har 10 retries uden pause (`BasketContextSeed.cs:21-26`), og fejl sluges (`Program.cs:112-115`), så appen kører videre uden DB.
11. **Hardcodede værdier**: kønavne som literaler (`MessageConsumer:42,94`; `RequestConsumer:37,85`); fallback-URI med standard-credentials (`Program.cs:44`, maskeret); `schemaVersion = 1` (`BasketReplyEnvelope.cs:32`); `ClientProvidedName` (`Program.cs:45`). `new JsonSerializerOptions(...)` oprettes pr. besked i consumerne (`MessageConsumer:60`, `RequestConsumer:52`) – lille performance-omkostning.
12. **Kanaler/tråde**: ingen deling af kanal mellem consumers (godt). Reply-produceren åbner og lukker en kanal pr. reply (`Producer:28`) – korrekt, men dyrt. Ack sker på consumerens egen kanal i callbacken (biblioteksviden: dispatch-concurrency 1 som standard, så ingen samtidig brug).
13. **To dispatch-mekanismer**: reflection i `DispatchMessageAsync` (`BasketMessageDispatcher.cs:22-30`) og adapter i `DispatchRequestAsync` (`:40-52`). Inkonsistent. `GetServices<IBasketMessageHandlerAdapter>()` instansierer alle fire adaptere pr. besked (`:40-42`).
14. **Dobbelte scopes**: consumer-scope (`MessageConsumer:64`) + dispatcher-scope (`Dispatcher:20/38`). Det ydre scope bruges kun til processor/serializer.
15. **Sikkerhed**: ingen auth (`Program.cs:127` uden policies). I Production er Basket-ruten åben via gatewayen (`src/ApiGateway/appsettings.Production.json:5` `UseBasketService: true`). Alle kan slette/ændre kurve via fortløbende int-id (`BasketEndpoints.cs:18`, `:22`). Prisen sættes af klienten (`AddBasketItemRequest.cs:5`).
16. **Domæneentitet som kontrakt**: `Basket` returneres direkte i HTTP (`BasketEndpoints.cs:47`, `:80`) og i `GetBasketByIdReply` (`Replies/GetBasketByIdReply.cs:6`). Kobler kontrakten til den interne model.
17. **Kontrakt-stavefejl**: `AnonmousId` (`TransferBasketMessage.cs:5`), `CatalogItemid`/`price` (`AddItemToBasketMessage.cs:7-8`), `ProcesMessageAsync` (`IBasketMessageProcessor.cs:8`), `ctancellationToken` (`IBasketMessageProcessor.cs:15`), `anonmousId` (`IBasketService.cs:9`), "Cannont" (`Producer:25`), `connetionString` (`Program.cs:33`).
18. **Død kode / rester**: `IBasketQueryService` (`Program.cs:55`, aldrig injiceret), `IReadRepository` (`Program.cs:52`), `AddEndpoints()` (`:96`), `AddControllers`/`MapControllers` (`:26`, `:131`), `SetNewBuyerId` (`Basket.cs:33-36`), `orderId`-parameter (`BasketService.cs:130`), ubrugte envelope-felter (`CausationId`, `SchemaVersion`, `SentAtUtc`, `ReplyTo`), `.http`-filen med weatherforecast (`BasketService.api.http:3`), `IAppLogger` har kun Information/Warning (`IAppLogger.cs:5-6`).
19. **Ingen health checks** -> gateway/Azure kan ikke probe readiness (Ikke fundet).
20. **Ingen tests** for BasketService (se afsnit 0).
21. **Logging-huller**: ingen checkoutId, ingen id'er i `MessageConsumer:81-83`, string-interpolation i `BasketService.cs:62`.

---

## 12. Bedste kodeuddrag til eksamensslides

1. `src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs:30-88` – QoS prefetch 1, durable kø, manuel ack/nack, udtræk af `ReplyTo` + `CorrelationId` til `BasketReplyContext`. Viser Event-Driven Consumer, Return Address, Correlation Identifier og at-least-once (og svagheden `requeue:false` uden DLX).
2. `src/BasketService.api/Messaging/Processors/BasketMessageProcessor.cs:37-61` – hele request/reply-pipelinen i én metode: deserialize -> dispatch -> serialize -> kuvert (kun for checkout) -> publish.
3. `src/BasketService.api/Messaging/BasketMessageDispatcher.cs:34-55` + `src/BasketService.api/Messaging/Handlers/Adapters/BasketReplyHandlerAdapter.cs:5-17` – Message Dispatcher + Adapter: vælger handler ud fra runtime-type uden switch.
4. `src/BasketService.api/Messaging/Registry/BasketMessageRegistry.cs:8-38` – type-streng -> CLR-type. Viser hvorfor en type-header er nødvendig, når flere typer deler én kanal (modsat Datatype Channel).
5. `src/BasketService.api/Messaging/Envelopes/PayloadAsStringConverter.cs:11-22` + `BasketMessageEnvelope.cs:10-19` – Envelope Wrapper og bagudkompatibel læsning af to payload-formater.
6. `src/BasketService.api/Messaging/Envelopes/BasketReplyEnvelope.cs:15-39` – reply-kuvert: kopierer `checkoutId`/`correlationId`, sætter `causationId = request.MessageId`, indlejrer payload som objekt.
7. `src/BasketService.api/Services/BasketService.cs:130-150` – idempotent Complete (Idempotent Receiver via tilstand: "kurven er allerede væk = OK").
8. `src/BasketService.api/Messaging/Handlers/PrepareBasketForCheckoutHandler.cs:18-38` – forretningsfejl oversat til en reply-besked (`BasketPreparationRejected`) i stedet for en exception; godt diskussionsstof om den brede `catch (Exception)`.
9. (Sammenligning) `src/BasketService.api/Messaging/Producers/BasketRabbitMQReplyProducer.cs:28-47` vs `src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-76` – persistent men ingen publisher confirms og `mandatory:false` i Basket, mod confirms + `mandatory:true` i Order. God slide om Guaranteed Delivery.
