# InventoryService — faktanoter (arbejdskopi pr. 2026-12-01)

Alle stier er relative til repo-roden. Linjenumre er fra arbejdskopien (working tree) som den er nu.
`src/InventoryService.api` har ingen uncommittede ændringer (git status viser kun ændringer i OrderService + docs).

---

## 0. Filoversigt — src/InventoryService.api

| Fil | Indhold (én linje) |
|---|---|
| `InventoryService.api.csproj` | Web-SDK-projekt, **`<TargetFramework>net10.0</TargetFramework>`** (:3); pakker EF Core SqlServer/Design, RabbitMQ.Client, Swashbuckle (:8-11) |
| `Program.cs` | Composition root: DI, RabbitMQ-`IConnection`, hosted consumer, migrering ved opstart, Swagger, endpoints (:1-46) |
| `README.md` | Servicens egen dokumentation: arkitektur, HTTP-API, reservations-livscyklus, RabbitMQ-checkout, tests (:1-152) |
| `appsettings.json` | Connection string `InventoryConnection` → LocalDB `InventoryDb`, logging-niveauer, AllowedHosts (:1-12) |
| `Properties/launchSettings.json` | Profil `InventoryService.api`, https://localhost:56562 / http://localhost:56563 (:9) |
| `Consumers/InventoryCheckoutRequestConsumer.cs` | `BackgroundService` der erklærer DLX/DLQ + `inventory.requests`, forbruger med manuel ack/nack og retry 2/5/15 s |
| `Producers/InventoryCheckoutReplyProducer.cs` | Sender replies til `order.checkout.replies` via default exchange med publisher confirms, persistent, mandatory |
| `Messages/CheckoutMessageEnvelope.cs` | Fælles kuvert (MessageId, CheckoutId, CorrelationId, CausationId, MessageType, SchemaVersion, SentAtUtc, ReplyTo, Payload) |
| `Messages/CheckoutQueues.cs` | Konstanter for kø-/exchange-navne |
| `Services/InventoryCheckoutHandler.cs` | Transport-uafhængig handler: validerer kuvert, dispatcher på MessageType, bygger reply-kuvert; private payload-records |
| `Services/StockService.cs` | Applikationsservice: lager-CRUD, reservér/bekræft/frigiv, transaktion + optimistisk retry (5 forsøg) |
| `Services/InventoryConflictException.cs` | Forretningskonflikt-exception (Shortage, Retryable, Code) + record `StockShortage` |
| `Interfaces/IStockService.cs` | Kontrakt for StockService |
| `Interfaces/IInventoryRepository.cs` | Repository-kontrakt (læs, læs-for-update, add/remove, BeginTransaction) |
| `Interfaces/IInventoryTransaction.cs` | `CommitAsync` + `IAsyncDisposable` (dispose uden commit = abandon) |
| `Interfaces/InventoryConcurrencyException.cs` | Intern "prøv igen"-exception (stale RowVersion / samtidig insert) |
| `Entities/InventoryItem.cs` | Domæneobjekt for lager pr. katalogvare (Quantity, ReservedQuantity, RowVersion) med invarianter |
| `Entities/StockReservation.cs` | Reservation pr. ordre + enum `ReservationStatus` (Reserved, Confirmed, Released, Rejected) |
| `Entities/ReservationItem.cs` | Reservationslinje (CatalogItemId, Quantity) |
| `Endpoints/InventoryEndpoints.cs` | Minimal-API: 9 endpoints under `/api/inventory`, endpoint-filter der mapper exceptions → 400/404/409 |
| `Models/Requests/*.cs` (5 filer) | HTTP-request-DTO'er med nullable ints: AdjustStock, CreateStock, ReservationItem, ReserveStock, SetStock |
| `Models/Responses/*.cs` (3 filer) | HTTP-response-DTO'er: StockResponse, ReservationResponse, ReservationItemResponse |
| `Repositories/InventoryDbContext.cs` | EF-model: 3 tabeller, check constraints, RowVersion, unikt indeks på CheckoutId |
| `Repositories/InventoryRepository.cs` | EF-implementering af repository + privat `InventoryTransaction` (oversætter concurrency-fejl) |
| `Repositories/RepositoryRegistration.cs` | `AddInventoryRepositories` (UseSqlServer) + `MigrateInventoryDatabaseAsync` |
| `Repositories/Migrations/20261103193913_InitialCreate(.Designer).cs` | Opretter `InventoryItems` |
| `Repositories/Migrations/20261103201706_AddReservations(.Designer).cs` | `ReservedQuantity`, `Reservations`, `ReservationItems` |
| `Repositories/Migrations/20261104073822_AddRowVersion(.Designer).cs` | `RowVersion` (rowversion) på begge hovedtabeller |
| `Repositories/Migrations/20261109122502_AddReservationConfirmation(.Designer).cs` | `IsConfirmed` bit |
| `Repositories/Migrations/20261112084559_AddCheckoutReservationLifecycle(.Designer).cs` | `Status`-enum, `CheckoutId`, Rejection*-kolonner, dropper IsConfirmed/IsReleased, unikt filtreret indeks |
| `Repositories/Migrations/InventoryDbContextModelSnapshot.cs` | EF-snapshot (ProductVersion 8.0.2, :20) |

Ingen `Dockerfile` i `src/InventoryService.api` (kun `src/ApiGateway/Dockerfile`, `src/PublicApi/Dockerfile`, `src/Web/Dockerfile` findes i `src/*/`). Inventory nævnes ikke i `docker-compose*.yml` (grep "inventory" gav ingen træf).

---

## 1. Ansvar, bounded context og domænemodel

### Ansvar / bounded context
- README: "Inventory owns stock quantities and order reservations in its own SQL Server database. It provides stock operations through HTTP and handles checkout requests from Order through RabbitMQ when configured." (`src/InventoryService.api/README.md:3`)
- Ny service (findes ikke i eShopOnWeb). Ejer to begreber: **lagerbeholdning pr. katalogvare** (`InventoryItem`) og **reservationer pr. ordre** (`StockReservation` + `ReservationItem`).
- Grænser mod andre contexts: "Catalog and Order IDs are references supplied by callers. Inventory has no foreign keys into either service's database, no shared entities, and no HTTP dependency on those services. It does not verify that their IDs exist." (`README.md:114`). Kommentar i koden: `// This relationship stays entirely inside Inventory's own database.` (`Repositories/InventoryDbContext.cs:37`).
- Uden for scope: "Payment, shipping/fulfillment, automatic expiry and automatic changes to Order statuses are outside this standalone service." (`README.md:104`)
- Arkitektur: "folder-based onion-style structure within one project" (`README.md:9`); lag håndhæves kun via mapper/namespaces/interfaces, ikke separate assemblies (`README.md:24`).

### InventoryItem (`src/InventoryService.api/Entities/InventoryItem.cs`)
Felter:
```csharp
5  public int CatalogItemId { get; private set; }
6  public int Quantity { get; private set; }
7  public int ReservedQuantity { get; private set; }
8  public byte[] RowVersion { get; private set; } = Array.Empty<byte>();
9  public int AvailableQuantity => Quantity - ReservedQuantity;
```
- `Quantity` = on-hand; `AvailableQuantity` er beregnet (ikke gemt — `item.Ignore(x => x.AvailableQuantity)`, `InventoryDbContext.cs:24`).
- Private settere → ændringer kun via metoder (rigt domæneobjekt).

Invarianter og metoder:
| Metode | Linjer | Regel |
|---|---|---|
| ctor | :11-16 | `CatalogItemId > 0` (`ThrowIfNegativeOrZero`, :13), kalder `SetQuantity` |
| `SetQuantity` | :18-26 | `quantity >= 0` (:20, ArgumentOutOfRange); `quantity >= ReservedQuantity` ellers `InvalidOperationException("On-hand stock cannot be lower than reserved stock.")` (:21-24) |
| `AdjustQuantity` | :28-42 | `change != 0` (:30-33); `checked(Quantity + change)` → `OverflowException` ved overløb (:35); ny mængde ≥ reserveret (:36-39) |
| `Reserve` | :44-52 | `quantity > 0` (:46); `quantity <= AvailableQuantity` (:47-50); øger kun `ReservedQuantity` (:51) |
| `Release` | :54-62 | `quantity > 0` (:56); `quantity <= ReservedQuantity` (:57-60); sænker `ReservedQuantity` (:61) |

Bemærk: Reservation/frigivelse ændrer **ikke** on-hand `Quantity` (også `README.md:81`: "Reserving and releasing do not reduce on-hand stock.").

### StockReservation (`src/InventoryService.api/Entities/StockReservation.cs`)
Felter (:5-17): `_items` (List<ReservationItem>), `OrderId`, `CheckoutId` (Guid?), `Status` (ReservationStatus), `IsReleased`/`IsConfirmed` (beregnede, :9-10), `RejectionCode`, `RejectionReason`, `RejectionProductId`, `RejectionRequestedQuantity`, `RejectionAvailableQuantity`, `RowVersion`, `Items` (IReadOnlyCollection, :17).

Konstruktører/fabrikker:
- Privat parameterløs ctor til EF/fabrikker (:19).
- Offentlig ctor (:21-29): `orderId > 0` (:23); mindst én linje og hvert produkt kun én gang, ellers `ArgumentException` (:24-25); linjer sorteres efter CatalogItemId (:28). Status sættes ikke eksplicit → enum-default `Reserved = 0` (:66).
- `Matches(other)` (:31-33): sammenligner (CatalogItemId, Quantity)-sekvenser sorteret → rækkefølge-uafhængig dublet-detektion.
- `RecordEarlyRelease(orderId, checkoutId)` (:35-39): opretter "tombstone" med `Status = Released` og ingen linjer.
- `RecordRejection(...)` (:41-48): opretter afvist reservation med `Status = Rejected` + afvisningsdetaljer, ingen linjer.
- `Confirm()` (:50-56): kun fra `Reserved` eller `Confirmed`, ellers `InvalidOperationException("Only an active reservation can be confirmed.")` → idempotent bekræftelse.
- `MarkReleased()` (:58-61): sætter `Status = Released` **uden guard** (se risici).

Enum (:64-70):
```csharp
64 public enum ReservationStatus
65 {
66     Reserved = 0,
67     Confirmed = 1,
68     Released = 2,
69     Rejected = 3
70 }
```

### ReservationItem (`src/InventoryService.api/Entities/ReservationItem.cs`)
- Felter `CatalogItemId`, `Quantity` (:5-6); begge `> 0` (:10-11). Ingen egen id — sammensat nøgle `(OrderId, CatalogItemId)` via skyggeegenskab `OrderId` (`InventoryDbContext.cs:48`).

### Reservationens livscyklus (tilstandsmaskine, udledt af koden)
| Fra | Hændelse | Til | Kode |
|---|---|---|---|
| (ingen) | Reserve OK (alle linjer har nok) | Reserved | `Services/StockService.cs:120-124` |
| (ingen) | Reserve fejler, checkout-sti | Rejected (gemt) | `StockService.cs:113-117`, `:64-67` |
| (ingen) | Release før Reserve, checkout-sti | Released (tombstone) | `StockService.cs:152-159` |
| Reserved/Confirmed | Confirm | Confirmed | `StockReservation.cs:50-56`, `StockService.cs:128-138` |
| Released/Rejected | Confirm | (konflikt) | `StockReservation.cs:52-53` → `ApplyStockRule` → `InventoryConflictException` (`StockService.cs:225-229`) |
| Reserved/Confirmed | Release | Released (+ ReservedQuantity tilbageføres) | `StockService.cs:164-179` |
| Released | Release | Released (no-op, idempotent) | `StockService.cs:161-162` |
| Rejected | Release | Released (ingen linjer at frigive) | `StockService.cs:161-178` + `MarkReleased` uden guard |
README beskriver samme: `README.md:100-102`.

---

## 2. Program.cs (`src/InventoryService.api/Program.cs`)

```csharp
11 builder.Services.AddInventoryRepositories(builder.Configuration);
12 builder.Services.AddScoped<IStockService, StockService>();
13 builder.Services.AddScoped<InventoryCheckoutHandler>();
14 builder.Services.AddEndpointsApiExplorer();
15 builder.Services.AddSwaggerGen();
17 builder.Services.AddSingleton<IConnection>(services => new ConnectionFactory
18 {
19     Uri = new Uri(services.GetRequiredService<IConfiguration>()["RabbitMQ:Uri"]!),
20     ClientProvidedName = "InventoryService"
21 }.CreateConnectionAsync().GetAwaiter().GetResult());
22 builder.Services.AddSingleton<InventoryCheckoutReplyProducer>();
23 builder.Services.AddHostedService<InventoryCheckoutRequestConsumer>();
```
- **DI**: DbContext + `IInventoryRepository` scoped (via `Repositories/RepositoryRegistration.cs:10-13`), `IStockService` scoped (:12), `InventoryCheckoutHandler` scoped (:13), `IConnection` singleton (:17-21), producer singleton (:22), consumer som hosted service (:23).
- **Hosted services**: kun `InventoryCheckoutRequestConsumer` (:23).
- **Database**: connection string-navn `InventoryConnection` (`RepositoryRegistration.cs:11`), provider SQL Server `UseSqlServer` (:10); manglende → `InvalidOperationException("Configure ConnectionStrings:InventoryConnection.")` (:12). Værdi: `Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Initial Catalog=InventoryDb;` (`appsettings.json:3`) — Windows-auth, **intet password i filen**. Ingen `EnableRetryOnFailure` (`RepositoryRegistration.cs:10-12`).
- **Migrate ved opstart**: `await app.Services.MigrateInventoryDatabaseAsync();` (`Program.cs:29`) → `database.Database.MigrateAsync` (`RepositoryRegistration.cs:17-23`). Fejl logges og genkastes → appen stopper (`Program.cs:31-35`: `app.Logger.LogError(exception, "Inventory database migration failed"); throw;`).
- **Seed**: Ingen. Grep efter `HasData`/`seed` i `src/InventoryService.api` gav kun README-tekst: "It adds no sample stock and preserves existing quantities on subsequent starts." (`README.md:35`). Lager oprettes eksplicit via `POST /api/inventory`.
- **RabbitMQ-forbindelse**: URI fra konfig-nøgle `RabbitMQ:Uri` (:19). **Ingen fallback-URI** i Inventory (modsat OrderService, der falder tilbage til en lokal guest-URI `amqp://***:***@localhost:5672/` i `src/OrderService.api/Program.cs:31-34`). `RabbitMQ:Uri` findes ikke i `appsettings.json` (grep i hele repoet: kun `Program.cs:19` og `Consumer:20` i Inventory) → messaging er slået fra som standard; sættes via env `RabbitMQ__Uri` (`README.md:118`: "Leaving the setting empty runs the HTTP API on its own."). Det holder fordi singleton-fabrikken er lazy: consumeren returnerer før den resolver `IConnection` når URI er tom (`Consumers/InventoryCheckoutRequestConsumer.cs:20-23`).
- **AutomaticRecovery**: Ikke sat eksplicit i koden (`Program.cs:17-21`). RabbitMQ.Client 7.2.2 (`Directory.Packages.props:53`) har ifølge pakkens XML-dokumentation `AutomaticRecoveryEnabled` "Defaults to true" → automatisk genopkobling er aktiv som default.
- `ClientProvidedName = "InventoryService"` (:20) → forbindelsen kan identificeres i RabbitMQ Management UI.
- Forbindelsen oprettes synkront (`.GetAwaiter().GetResult()`, :21) og uden retry hvis broker er nede.
- **Logging**: kun standard ASP.NET-logging; niveauer `Default: Information`, `Microsoft.AspNetCore: Warning` (`appsettings.json:5-10`). Ingen Serilog/OpenTelemetry (grep: ikke fundet).
- **Health checks**: Ikke fundet i koden (grep `HealthCheck` i `src/InventoryService.api`: 0 træf).
- **Swagger**: kun i Development (`Program.cs:37-41`).
- **Auth**: Ikke fundet i koden (ingen `AddAuthentication`/`AddAuthorization`/`RequireAuthorization`; grep 0 træf). README bekræfter: "Inventory accepts stock and reservation requests directly without credentials." (`README.md:67`).
- Ingen `UseHttpsRedirection`, ingen global exception handler/ProblemDetails (grep 0 træf).
- `public partial class Program { }` (:46) → bruges af `WebApplicationFactory` i integrationstests.

---

## 3. HTTP-endpoints (`src/InventoryService.api/Endpoints/InventoryEndpoints.cs`)

Gruppe: `endpoints.MapGroup("/api/inventory").WithTags("Inventory")` (:13). Endpoint-filter (:14-21) mapper exceptions:
```csharp
16 try { return await next(context); }
17 catch (InventoryConflictException error) { return Results.Conflict(error.Message); }
18 catch (KeyNotFoundException error) { return Results.NotFound(error.Message); }
19 catch (ArgumentException error) { return Results.BadRequest(error.Message); }
20 catch (OverflowException) { return Results.BadRequest("The stock quantity exceeds the supported integer range."); }
```

| Metode | Rute | Mapping | Handler | Hvad den gør |
|---|---|---|---|---|
| GET | `/api/inventory/{catalogItemId:int}` | :25 | :41-53 | Læs lager (AsNoTracking); 400 hvis id ≤ 0, 404 hvis ikke initialiseret, 200 `StockResponse` |
| POST | `/api/inventory` | :26 | :55-63 | Opret lager `{catalogItemId, quantity}`; 400 ved null/≤0/negativ; 201 + Location; 409 hvis findes (`StockService.cs:18-19`) |
| PUT | `/api/inventory/{catalogItemId:int}` | :27 | :65-75 | Sæt on-hand; 404 hvis mangler; 409 hvis < reserveret |
| POST | `/api/inventory/{catalogItemId:int}/adjustments` | :28 | :77-84 | Juster ±; 400 hvis 0/null; 409 hvis reserverede enheder ville forbruges; 400 ved overløb. **Ikke idempotent** (`README.md:96`) |
| DELETE | `/api/inventory/{catalogItemId:int}` | :29 | :86-91 | Slet kun hvis Quantity=0 og Reserved=0 (`StockService.cs:44-45`), 204; ellers 409 |
| POST | `/api/inventory/reservations` | :30-31 | :93-106 | Reservér alle linjer for `orderId`; 201 ved ny, 200 ved identisk gentagelse (`created`-flag, :103-105); 409 ved mangel/ændrede linjer; 404 hvis vare ikke initialiseret; 400 ved dublet-produkter (ArgumentException fra `StockReservation`-ctor) |
| GET | `/api/inventory/reservations/{orderId:int}` | :32 | :108-113 | Læs reservation + linjer; 404 hvis mangler |
| POST | `/api/inventory/reservations/{orderId:int}/confirm` | :33 | :115-117 | Bekræft (idempotent); 404/409 |
| POST | `/api/inventory/reservations/{orderId:int}/release` | :34 | :119-121 | Frigiv (idempotent); 404 hvis mangler |

- Alle ruter annoteres med 400/404/409 (`:36-38`).
- HTTP-stien kalder service-metoder med `checkoutId = null` → HTTP kan **ikke** ændre checkout-reservationer: `FindReservationForUpdateAsync` kaster `CheckoutBindingMismatch` hvis `reservation.CheckoutId != checkoutId` (`StockService.cs:187-192`); README: "HTTP reservation writes apply to reservations without a checkout ID." (`README.md:125`).
- Response-mapping: `StockResponse(CatalogItemId, Quantity, ReservedQuantity, AvailableQuantity)` (:123-124); `ReservationResponse(OrderId, Status, Items)` (:126-131) — CheckoutId og afvisningsdetaljer returneres ikke via HTTP.
- Swagger-UI ud over disse i Development (`Program.cs:39-40`).
- Gateway: `"Match": { "Path": "/api/inventory/{**remainder}" }`, ClusterId `inventory-service`, Timeout 2 min, RateLimiterPolicy `api` (`src/ApiGateway/appsettings.json:96-107`); feature-flag `UseInventoryService` false som default (`src/ApiGateway/appsettings.json:7`), true i Production (`src/ApiGateway/appsettings.Production.json:7`). Dev-destination `http://localhost:57967/` (`src/ApiGateway/appsettings.Development.json:24-27`).

---

## 4. RabbitMQ i detaljer

### Kø-/exchange-navne (`src/InventoryService.api/Messages/CheckoutQueues.cs`)
```csharp
5 public const string Inventory = "inventory.requests";
6 public const string Replies = "order.checkout.replies";
7 public const string DeadLetterExchange = "eshop.checkout.dead";
8 public const string InventoryDead = "inventory.requests.dead";
```
Klassen er `internal static` (:3).

### Topologi erklæret af Inventory (`src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs`)
```csharp
26 await channel.ExchangeDeclareAsync(CheckoutQueues.DeadLetterExchange, ExchangeType.Direct,
27     durable: true, cancellationToken: stoppingToken);
28 await channel.QueueDeclareAsync(CheckoutQueues.InventoryDead, durable: true, exclusive: false,
29     autoDelete: false, cancellationToken: stoppingToken);
30 await channel.QueueBindAsync(CheckoutQueues.InventoryDead, CheckoutQueues.DeadLetterExchange,
31     CheckoutQueues.Inventory, cancellationToken: stoppingToken);
33 // Order also declares this queue. The broker policy adds dead-lettering to both declarations.
34 await channel.QueueDeclareAsync(CheckoutQueues.Inventory, durable: true, exclusive: false,
35     autoDelete: false, cancellationToken: stoppingToken);
36 await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false,
37     cancellationToken: stoppingToken);
```
| Objekt | Type | durable | exclusive | autoDelete | arguments | Linje |
|---|---|---|---|---|---|---|
| `eshop.checkout.dead` | exchange, direct | true | – | (default false) | ingen | :26-27 |
| `inventory.requests.dead` | kø | true | false | false | ingen | :28-29 |
| binding `inventory.requests.dead` ← `eshop.checkout.dead`, routing key `inventory.requests` | binding | – | – | – | – | :30-31 |
| `inventory.requests` | kø | true | false | false | **ingen** (ingen x-dead-letter-exchange, ingen TTL) | :34-35 |

- **Dead-lettering på `inventory.requests` kommer IKKE fra kø-argumenter** men fra en broker-**policy** som skal sættes manuelt: "set a RabbitMQ policy for queues matching `^inventory\.requests$` ... Set `dead-letter-exchange` to `eshop.checkout.dead` and `dead-letter-routing-key` to `inventory.requests`." (`README.md:126`). Grund: Order erklærer samme kø uden argumenter (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:49-55`, `arguments: null`), og forskellige argumenter ville give PRECONDITION_FAILED (kommentar `Consumer:33`).
- Policy-opsætning er **ikke fundet i koden** (grep `dead-letter-exchange|set_policy|definitions.json|rabbitmqctl` i hele repoet: kun README og OrderService' egen reply-kø). `docker-compose.rabbitmq.yml:1-17` indeholder kun image `rabbitmq:4.3-management-alpine`, porte, volume, healthcheck — ingen definitions/policy.
- Ingen TTL, `x-message-ttl`, `x-max-length` eller `x-queue-type` (quorum) nogen steder i Inventory (Ikke fundet; `Consumer:26-37` er hele topologien).
- Reply-køen `order.checkout.replies` erklæres **ikke** af Inventory; den erklæres af OrderService med `x-dead-letter-exchange = eshop.checkout.dead`, `x-dead-letter-routing-key = order.checkout.replies` (`src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:56-68`). README: "OrderService declares `order.checkout.replies`" (`README.md:120`).

### QoS / prefetch / autoAck
- `prefetchCount: 1, global: false` (`Consumer:36-37`) → én ubekræftet besked ad gangen pr. consumer.
- `BasicConsumeAsync(CheckoutQueues.Inventory, autoAck: false, ...)` (`Consumer:49-50`) → manuel ack.
- Consumer-type `AsyncEventingBasicConsumer` (:39).

### ALLE ack/nack/reject-steder
```csharp
40 consumer.ReceivedAsync += async (_, delivery) =>
41 {
42     if (await ProcessAsync(delivery, producer, stoppingToken))
43         await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
44     else
45         await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false,
46             cancellationToken: stoppingToken);
47 };
```
- `BasicAckAsync` — kun ét sted: `Consumer:43` (efter at reply er publiceret og bekræftet af broker).
- `BasicNackAsync(requeue: false)` — kun ét sted: `Consumer:45-46`.
- `BasicReject` — Ikke fundet (grep i `src/InventoryService.api`: 0 træf).
- Ingen nack med `requeue: true` nogen steder.

### Hvad sker ved fejl (ProcessAsync, `Consumer:54-99`)
```csharp
60 for (var attempt = 0; ; attempt++)
62     stoppingToken.ThrowIfCancellationRequested();
65     request ??= JsonSerializer.Deserialize<CheckoutMessageEnvelope>(
66         delivery.Body.Span, CheckoutMessageEnvelope.JsonOptions)
67         ?? throw new JsonException("Empty inventory request.");
69     if (reply is null)
70     {
71         await using var scope = services.CreateAsyncScope();
72         var handler = scope.ServiceProvider.GetRequiredService<InventoryCheckoutHandler>();
73         reply = await handler.HandleAsync(request, stoppingToken);
74     }
76     await producer.SendAsync(reply, stoppingToken);
77     return true;
79 catch (Exception error) when (reply is null && error is (JsonException or ArgumentException))
81     logger.LogWarning(error, "Malformed inventory request {MessageId}", ...);
83     return false;
85 catch (Exception error) when (!stoppingToken.IsCancellationRequested)
87     if (attempt == RetryDelays.Length)
89         logger.LogError(error, "Inventory request {MessageId} for checkout {CheckoutId} exhausted retries", ...);
91         return false;
94     logger.LogWarning(error, "Retrying inventory request {MessageId} for checkout {CheckoutId}", ...);
96     await Task.Delay(RetryDelays[attempt], stoppingToken);
```
| Situation | Resultat | Linje |
|---|---|---|
| Ugyldig JSON / tom body | `JsonException` → Warning-log → `false` → Nack(requeue:false) → DLQ (hvis policy) | :65-67, :79-83, :45-46 |
| Ugyldig kuvert (SchemaVersion≠1, tomme Guids, forkert ReplyTo, Payload ikke objekt) | Handler kaster `JsonException("Invalid checkout request envelope.")` → som ovenfor | `Services/InventoryCheckoutHandler.cs:14-19` |
| Ukendt beskedtype | `JsonException($"Unknown inventory request type: ...")` → Nack → DLQ | `InventoryCheckoutHandler.cs:27` |
| Forkert payload-JSON-form (fx tekst i stedet for int) | `JsonException` fra `Deserialize` → DLQ | `InventoryCheckoutHandler.cs:149-151` |
| `ArgumentException` (inkl. ArgumentOutOfRange) før reply findes | Behandles som malformed → DLQ | `Consumer:79` |
| Teknisk fejl (SQL nede, deadlock, timeout, udtømt optimistisk retry `Retryable=true`, publish-fejl) | Retry med 2 s, 5 s, 15 s → efter 3 retries (4 forsøg i alt) Error-log → Nack → DLQ | `Consumer:15-16`, `:85-97` |
| Shutdown (`stoppingToken` annulleret) | Exception propagerer ud af callback; beskeden ackes ikke og redeliveres senere | `Consumer:62`, `:85` (filter `!stoppingToken.IsCancellationRequested`) |
| Forretningsafvisning (mangel, mismatch, ugyldige linjer) | Ingen exception i consumer — handler returnerer reply-type `...Rejected` → Ack | `InventoryCheckoutHandler.cs:42-134` |

### RETRY — to niveauer
1. **Consumer-niveau (teknisk retry, in-memory)**: `RetryDelays = [2 s, 5 s, 15 s]` (`Consumer:15-16`); fast liste (ikke eksponentiel beregning, men stigende). Gælder alle exceptions undtagen malformed-før-reply (`:85`). **Reply caches**: `if (reply is null)` (`:69`) → hvis DB-arbejdet lykkedes men publish fejlede, genudføres kun publish, ikke forretningslogikken. Retries blokerer consumeren (prefetch 1) under `Task.Delay` (`:96`).
   README: "It retries technical failures after 2, 5, and 15 seconds. Malformed requests and technical failures that exhaust retries go to the dead-letter queue when the broker policy is active." (`README.md:129`). README nævner selv mangel: "Durable inbox/outbox handoffs and persisted technical retries are still required by the group checkout plan." (`README.md:131`).
2. **Service-niveau (optimistisk concurrency-retry)**: `InTransactionAsync` (`Services/StockService.cs:204-223`):
```csharp
206 const int maxAttempts = 5;
207 for (var attempt = 0; attempt < maxAttempts; attempt++)
209     cancellationToken.ThrowIfCancellationRequested();
212     await using var transaction = await repository.BeginTransactionAsync(cancellationToken);
213     var result = await action();
214     await transaction.CommitAsync(cancellationToken);
215     return result;
217 catch (InventoryConcurrencyException)
219     // Disposal rolls back and clears tracking before the next attempt.
222 throw new InventoryConflictException("Inventory changed concurrently. Please retry the operation.", retryable: true);
```
   - Kun `InventoryConcurrencyException` (stale RowVersion eller unik-nøgle-kollision 2601/2627, se §6) retries — straks, **uden backoff/delay**.
   - Efter 5 forsøg → `InventoryConflictException(retryable: true)`: HTTP → 409 (filter `InventoryEndpoints.cs:17`); checkout → handlerens `catch ... when (!error.Retryable)` matcher ikke (`InventoryCheckoutHandler.cs:85, 103, 125`) → propagerer til consumer-retry (2/5/15 s). Værste fald: 4 consumer-forsøg × 5 DB-forsøg.
   - Commit-fejl retries bevidst ikke: `// A commit failure has an uncertain outcome. Do not translate it into a retryable conflict.` (`Repositories/InventoryRepository.cs:63`). README: "Only confirmed pre-commit conflicts are retried." (`README.md:110`). (I checkout-stien fanges en usikker commit-fejl dog af consumer-retry, og idempotensen gør genkørslen sikker.)

### Publishing (`src/InventoryService.api/Producers/InventoryCheckoutReplyProducer.cs`)
```csharp
11 using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
12 timeout.CancelAfter(TimeSpan.FromSeconds(10));
13 var options = new CreateChannelOptions(
14     publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
15 await using var channel = await connection.CreateChannelAsync(options, timeout.Token);
17 var properties = new BasicProperties
18 {
19     ContentType = "application/json",
20     Type = reply.MessageType,
21     MessageId = reply.MessageId.ToString(),
22     CorrelationId = reply.CorrelationId.ToString(),
23     DeliveryMode = DeliveryModes.Persistent
24 };
26 await channel.BasicPublishAsync(
27     exchange: string.Empty,
28     routingKey: CheckoutQueues.Replies,
29     mandatory: true,
```
- Exchange: default (`string.Empty`, :27); routing key = kønavn `order.checkout.replies` (:28).
- `mandatory: true` (:29): ikke-routbar besked (fx Orders reply-kø findes ikke) returneres af broker. Med confirm-tracking kaster RabbitMQ.Client 7.2.2 `PublishReturnException` (bekræftet i pakkens XML-docs: "when basic.return is sent from the broker") → fanges af consumer-retry.
- Publisher confirms: `publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true` (:13-14) → `BasicPublishAsync` venter på broker-ack; broker-nack → `PublishException`.
- Timeout 10 s pr. publish (:11-12).
- Ny kanal pr. reply (:15) og lukkes efter (`await using`).
- BasicProperties: ContentType, Type, MessageId, CorrelationId, Persistent (:17-24). **Ingen** `ReplyTo`, `Timestamp` eller headers i reply.
- Body: hele kuverten serialiseret med web-JSON-options (camelCase) (:31).
- Ack af requesten sker først efter bekræftet publish (`Consumer:42-43`); README: "Inventory acknowledges a request after RabbitMQ confirms its reply." (`README.md:129`).

### Hvor kommer reply-køen fra?
- Den er **hårdkodet** i Inventory: `routingKey: CheckoutQueues.Replies` (`Producer:28`).
- Envelope-feltet `ReplyTo` bruges kun til **validering**: `request.ReplyTo != CheckoutQueues.Replies` → malformed (`InventoryCheckoutHandler.cs:15`). `delivery.BasicProperties.ReplyTo` læses ikke (kun `BasicProperties.MessageId` i log, `Consumer:82`).
- Order sætter både envelope-`ReplyTo` og AMQP-property `ReplyTo` til `CheckoutQueues.Replies` (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:35` og `:65`).
- Reply-kuverten har ingen ReplyTo (`InventoryCheckoutHandler.cs:30-39`).

---

## 5. Beskeder

### CheckoutMessageEnvelope (`src/InventoryService.api/Messages/CheckoutMessageEnvelope.cs`)
```csharp
7  internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
9  public Guid MessageId { get; init; }
10 public Guid CheckoutId { get; init; }
11 public Guid CorrelationId { get; init; }
12 public Guid? CausationId { get; init; }
13 public string MessageType { get; init; } = string.Empty;
14 public int SchemaVersion { get; init; } = 1;
15 public DateTimeOffset SentAtUtc { get; init; }
16 public string? ReplyTo { get; init; }
17 public JsonElement Payload { get; init; }
```
- `JsonSerializerDefaults.Web` = camelCase + case-insensitive property-navne (:7).
- `Payload` er `JsonElement` → payload deserialiseres først når typen kendes (`InventoryCheckoutHandler.cs:149-151`).
- Order har sin egen kopi (`src/OrderService.api/Messages/CheckoutMessageEnvelope.cs`) — ingen delt kontrakt-assembly.

### Indgående beskedtyper (dispatch i `InventoryCheckoutHandler.cs:21-28`)
| MessageType | Payload (privat record) | Behandling |
|---|---|---|
| `ReserveStock` | `ReserveStockPayload(int OrderId, StockLine?[]? Items)`, `StockLine(int CatalogItemId, int Quantity)` (:154-155) | `ReserveAsync` (:42-90) |
| `ConfirmStockReservation` | `OrderPayload(int OrderId)` (:153) | `ConfirmAsync` (:92-112) |
| `ReleaseStockReservation` | `OrderPayload(int OrderId)` (:153) — Order sender også `Reason` (`src/OrderService.api/Services/CheckoutProcessManager.cs:648`), som Inventory **ignorerer** | `ReleaseAsync` (:114-134) |
| `GetStockReservationStatus` | `OrderPayload(int OrderId)` | `GetStatusAsync` (:136-144) |

Order sender disse fra `src/OrderService.api/Services/CheckoutProcessManager.cs:529` (ReserveStock), `:569` (Confirm), `:645` (Release), `:175` (GetStatus).

### Udgående replies
Payload-records:
```csharp
156 private sealed record ReservationStatusPayload(int OrderId, Guid? CheckoutId, string Status);
157 private sealed record StockRejectedPayload(int OrderId, string Code, string Reason,
158     [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status = null,
159     [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StockShortage[]? Shortages = null);
```
`StockShortage(int CatalogItemId, int RequestedQuantity, int AvailableQuantity)` (`Services/InventoryConflictException.cs:12`).

| Reply-type | Payload | Hvornår / koder | Linje |
|---|---|---|---|
| `StockReserved` | ReservationStatusPayload (status "Reserved" eller "Confirmed" ved replay) | Reservation oprettet eller identisk replay | `InventoryCheckoutHandler.cs:82-83` |
| `StockReservationRejected` | StockRejectedPayload | Codes: `InvalidReservation` (orderId ≤ 0, ikke gemt: :47; ugyldige/dublerede linjer, gemt: :49-58 + `StockService.cs:66`), `InsufficientStock` / `StockNotInitialized` (gemt, med Shortages: `StockService.cs:113-115`, handler :68-76), `ReservationReleased` (:78-80), `ReservationItemsMismatch` (`StockService.cs:81-83`), `CheckoutBindingMismatch` (`StockService.cs:191-192`), fallback `ReservationConflict` (:87-88) | :47, :75-76, :79-80, :87-88 |
| `StockReservationConfirmed` | ReservationStatusPayload | Confirm OK (også gentaget) | :100-101 |
| `StockConfirmationRejected` | StockRejectedPayload | `InvalidOrderId` (:95, :147), `CheckoutBindingMismatch` / fallback `ConfirmationConflict` (fx Released/Rejected) (:103-106), `ReservationAbsent` (:108-110) | :95, :105-106, :110 |
| `StockReservationReleased` | ReservationStatusPayload | Release OK, gentaget release, eller tidlig release (tombstone) | :122-123 |
| `StockReleaseRejected` | StockRejectedPayload | `InvalidOrderId` (:117), `CheckoutBindingMismatch` / fallback `ReleaseConflict` (:125-128), `ReservationStockMissing` (:130-132) | :117, :127-128, :132 |
| `StockReservationStatusReturned` | ReservationStatusPayload; status `Absent` hvis ingen reservation | GetStatus | :142-143 |

Bemærk: Der findes **ingen** type der hedder `StockReservationStatus` — den hedder `StockReservationStatusReturned` (:142). README lister samme statusværdier: `Absent`, `Reserved`, `Confirmed`, `Rejected`, `Released` (`README.md:124`).

Reply-kuvert (`InventoryCheckoutHandler.cs:30-39`):
```csharp
32 MessageId = Guid.NewGuid(),
33 CheckoutId = request.CheckoutId,
34 CorrelationId = request.CorrelationId,
35 CausationId = request.MessageId,
36 MessageType = messageType,
37 SentAtUtc = DateTimeOffset.UtcNow,
38 Payload = JsonSerializer.SerializeToElement(payload, CheckoutMessageEnvelope.JsonOptions)
```

---

## 6. InventoryCheckoutHandler og StockService — linje for linje

### InventoryCheckoutHandler (`src/InventoryService.api/Services/InventoryCheckoutHandler.cs`)
- :9 — afhænger kun af `IStockService` (ingen RabbitMQ-typer i filen; usings :1-5) → transport-uafhængig, testbar.
- :14-19 — kuvert-validering (se §9).
- :21-28 — switch på `MessageType` → (replyType, payload).
- :30-39 — bygger reply-kuvert, kopierer CheckoutId + CorrelationId, CausationId = request.MessageId.
- **ReserveAsync :42-90**
  - :46-47 — `OrderId <= 0` → straks `StockReservationRejected/InvalidReservation` (gemmes ikke; ingen gyldig nøgle).
  - :49-58 — tom/null linjeliste, null-linje, id/antal ≤ 0 → `rejection = invalidLines`; dubletter → "Each product must be listed once...".
  - :62-66 — gyldig → `stock.ReserveForCheckoutAsync(...)`; ugyldig → `stock.RejectForCheckoutAsync(...)` (afvisningen **persisteres**, så sen replay giver samme svar).
  - :68-77 — hvis gemt status `Rejected` → reply med lagret Code/Reason + evt. `Shortages` (kun hvis alle tre Rejection*-felter har værdi).
  - :78-80 — reservation er Released → `ReservationReleased`.
  - :82-83 — ellers `StockReserved`.
  - :85-89 — ikke-retrybar `InventoryConflictException` → `StockReservationRejected` med `error.Code ?? "ReservationConflict"`.
- **ConfirmAsync :92-112** — orderId-check (:94-95); `stock.ConfirmAsync(orderId, ct, checkoutId)` (:99); konflikt → `StockConfirmationRejected` (:103-106); `KeyNotFoundException` → `ReservationAbsent` (:108-110).
- **ReleaseAsync :114-134** — orderId-check (:116-117); `ReleaseForCheckoutAsync` (:121); konflikt (:125-128); `KeyNotFoundException` → `ReservationStockMissing` (:130-132).
- **GetStatusAsync :136-144** — orderId ≤ 0 → `JsonException` (→ DLQ, ikke reply) (:138-139); ellers status eller `Absent` (:141-143). Tjekker ikke checkoutId-binding (returnerer gemt CheckoutId så Order selv kan sammenligne).

### StockService (`src/InventoryService.api/Services/StockService.cs`)
- :6 — afhænger kun af `IInventoryRepository`.
- :8-12 `GetAsync` — id > 0, AsNoTracking-læsning.
- :14-22 `CreateAsync` — i transaktion: ny `InventoryItem` (validerer), konflikt hvis findes (:18-19), `AddStock`. Samtidig dobbelt-oprettelse → PK-kollision 2627 → `InventoryConcurrencyException` → retry → finder eksisterende → 409.
- :24-30 `SetAsync`, :32-38 `AdjustAsync` — `RequireStockAsync` + `ApplyStockRule` (oversætter `InvalidOperationException` → `InventoryConflictException`, :225-229).
- :40-48 `DeleteAsync` — kun Quantity=0 og Reserved=0.
- :56-58 `ReserveAsync` (HTTP) og :60-62 `ReserveForCheckoutAsync` — begge bygger `StockReservation` og kalder privat `ReserveAsync`.
- :64-67 `RejectForCheckoutAsync` — gemmer `RecordRejection(orderId, checkoutId, "InvalidReservation", reason)` via samme sti.
- **Privat ReserveAsync :69-126 — "alle linjer i én transaktion"**:
  ```csharp
  74  var existing = await FindReservationForUpdateAsync(requested.OrderId, requested.CheckoutId, cancellationToken);
  75  if (existing is not null)
  77      if (existing.Status == ReservationStatus.Rejected || (existing.IsReleased && requested.CheckoutId.HasValue))
  78          return (existing, false);
  79      if (existing.IsReleased && existing.Items.Count == 0)
  80          throw new InventoryConflictException("This order was released before stock was reserved.");
  81      if (!existing.Matches(requested))
  82          throw new InventoryConflictException("This order already has a reservation with different items.",
  83              code: "ReservationItemsMismatch");
  84      return (existing, false);
  87  var allocations = new List<(InventoryItem Stock, int Quantity)>();
  88  foreach (var line in requested.Items.OrderBy(x => x.CatalogItemId))
  90      var stock = await repository.GetStockForUpdateAsync(line.CatalogItemId, cancellationToken);
  91      if (stock is not null && stock.AvailableQuantity >= line.Quantity)
  93          allocations.Add((stock, line.Quantity));
  98      if (await repository.GetReservationAsync(requested.OrderId, cancellationToken) is not null)
  99          throw new InventoryConcurrencyException("The order was reserved concurrently; reload its outcome.");
  ...
  113     var rejected = StockReservation.RecordRejection(requested.OrderId, checkoutId,
  114         stock is null ? "StockNotInitialized" : "InsufficientStock", reason,
  115         line.CatalogItemId, line.Quantity, available);
  116     repository.AddReservation(rejected);
  117     return (rejected, true);
  120 foreach (var (stock, quantity) in allocations)
  121     stock.Reserve(quantity);
  123 repository.AddReservation(requested);
  124 return (requested, true);
  ```
  - Fase 1 (:87-118): **tjek alle linjer først**; ved første mangel stoppes uden at reservere noget (all-or-nothing). Kun første manglende vare rapporteres (`README.md:121`: "the first short product's ...").
  - Fase 2 (:120-124): reservér alle, tilføj reservation; alt gemmes i ét `SaveChanges` + én DB-transaktion (`InTransactionAsync` → `CommitAsync`).
  - :98-99 — hvis en identisk samtidig request allerede har reserveret → retry, så den gemte udkomst returneres i stedet for falsk afvisning.
  - :104-111 — HTTP-sti (ingen checkoutId): `KeyNotFoundException` (404) / `InventoryConflictException` med `StockShortage` (409). Checkout-sti: gemt afvisning (:113-117).
  - :88 — linjer læses sorteret efter CatalogItemId. **Usikker** på formålet (ingen kommentar); typisk for konsistent låserækkefølge/deadlock-undgåelse, men under ReadCommitted tager SELECT ikke låse, så effekten er begrænset.
- **ConfirmAsync :128-138** — `FindReservationForUpdateAsync` med checkoutId; mangler → `KeyNotFoundException`; `ApplyStockRule(reservation.Confirm)`. Ændrer ikke lagermængder.
- **ReleaseAsync :146-181**:
  - :151-160 — ingen reservation: HTTP → 404; checkout → `RecordEarlyRelease` tombstone (håndterer Release-før-Reserve / out-of-order).
  - :161-162 — allerede Released → returnér (idempotent).
  - :166-170 — frigiv hver linje (sorteret) via `stock.Release`.
  - :172-177 — ved konflikt/manglende lager: tjek om en samtidig release allerede er committet → `InventoryConcurrencyException` (retry) ellers genkast.
  - :178 — `MarkReleased()`.
- **FindReservationForUpdateAsync :183-195** — checkout-binding: reservation findes men med anden CheckoutId, ELLER ingen reservation men checkoutId bruges allerede af en anden ordre (`HasReservationForAnotherOrderAsync`, `InventoryRepository.cs:27-28`) → `CheckoutBindingMismatch`.
- **RequireStockAsync :197-202** — id > 0 og tracked læsning, ellers `KeyNotFoundException`.

### Transaktioner (`IInventoryTransaction`)
- Kontrakt: `Task CommitAsync(...)`; `// Persist all pending changes atomically. Disposing without committing abandons the operation.` (`Interfaces/IInventoryTransaction.cs:3-7`).
- Implementering (`Repositories/InventoryRepository.cs:36-77`):
  - :38 — `BeginTransactionAsync(IsolationLevel.ReadCommitted, ...)`.
  - :51 — `SaveChangesAsync` (alle ændringer i ét kald).
  - :53-56 — `DbUpdateConcurrencyException` → `InventoryConcurrencyException`.
  - :57-61 — `DbUpdateException` med `SqlException { Number: 2601 or 2627 }` (unik-indeks/PK-brud) → `InventoryConcurrencyException`.
  - :63-65 — `transaction.CommitAsync`; fejl her oversættes ikke (usikkert udfald).
  - :68-76 — `DisposeAsync`: rollback via dispose + `ChangeTracker.Clear()` hvis ikke committet → samme scoped DbContext kan genbruges i næste retry.
- "For-update"-læsninger er blot tracked læsninger, **ingen** UPDLOCK/pessimistisk lås: `// For-update reads return tracked entities. RowVersion is checked when the transaction is saved.` (`Interfaces/IInventoryRepository.cs:8`; `InventoryRepository.cs:16-17, 23-25`). README: "there are no handwritten locking queries" (`README.md:106`).

### Concurrency
- `RowVersion` på `InventoryItem` og `StockReservation`: `.IsRowVersion()` (`InventoryDbContext.cs:23`, `:33`); SQL-type `rowversion`, concurrency token (`Migrations/InventoryDbContextModelSnapshot.cs:36-40`, `:98-102`).
- Flow: to samtidige reservationer på samme vare læser samme RowVersion; den anden UPDATE rammer 0 rækker → `DbUpdateConcurrencyException` → `InventoryConcurrencyException` → `InTransactionAsync` prøver igen med friske data.
- `InventoryConcurrencyException` (`Interfaces/InventoryConcurrencyException.cs:3-4`) = intern "prøv igen". `InventoryConflictException` (`Services/InventoryConflictException.cs:3-10`) = forretningskonflikt; `Retryable=true` kun når concurrency-retries er udtømt (`StockService.cs:222`).

### Idempotens — hvad sker ved dubletter?
| Besked 2. gang | Resultat | Kode |
|---|---|---|
| ReserveStock (samme order+checkout+linjer) | Gemt reservation returneres, ingen ny allokering → `StockReserved` | `StockService.cs:74-84` |
| ReserveStock (samme order, andre linjer) | `ReservationItemsMismatch` | `StockService.cs:81-83` |
| ReserveStock efter afvisning | Gemt afvisning returneres (selvom lager er fyldt op) | `StockService.cs:77-78`; `README.md:121` |
| ReserveStock efter Release (også tidlig) | `ReservationReleased` | `StockService.cs:77-78`; handler :78-80 |
| ReserveStock samtidig (race) | PK-kollision på `OrderId` (2627) eller tjek :98-99 → retry → replay | `InventoryRepository.cs:57-61` |
| Confirm 2. gang | `Confirm()` tillader Confirmed→Confirmed → `StockReservationConfirmed` | `StockReservation.cs:52` |
| Release 2. gang | `if (reservation.IsReleased) return reservation;` → `StockReservationReleased` | `StockService.cs:161-162` |
| Samme checkoutId, anden orderId | `CheckoutBindingMismatch` | `StockService.cs:187-192` |

Nøgler der bærer idempotensen:
- `Reservations` PK = `OrderId` (`InventoryDbContext.cs:31`, `ValueGeneratedNever` :32) → én reservation pr. ordre.
- Unikt **filtreret** indeks på `CheckoutId` (`InventoryDbContext.cs:34`; migration `20261112084559_AddCheckoutReservationLifecycle.cs:65-70`, `filter: "[CheckoutId] IS NOT NULL"`) → én reservation pr. checkout.
- Ingen inbox-tabel med MessageId (Ikke fundet; dedup sker på forretningsnøgler, ikke på MessageId). Hver reply får nyt `MessageId = Guid.NewGuid()` (`InventoryCheckoutHandler.cs:32`), så en replay giver en reply med ny MessageId men samme CorrelationId.

---

## 7. Database

- DbContext: `InventoryDbContext` (`Repositories/InventoryDbContext.cs:6`), DbSets `InventoryItems`, `Reservations` (:8-9).
- Database: `InventoryDb` på LocalDB (`appsettings.json:3`). **Deles ikke**: grep efter `InventoryDb|InventoryConnection|InventoryDbContext` uden for Inventory finder kun Inventory-tests (`tests/IntegrationTests/InventoryService/InventoryApiFactory.cs:40`, `InventoryConcurrencyTests.cs:125-127`). README: "dedicated `InventoryDb` database" (`README.md:35`).

### Tabeller (endelig model, `Migrations/InventoryDbContextModelSnapshot.cs`)
**InventoryItems** (:25-52)
| Kolonne | Type | Note |
|---|---|---|
| CatalogItemId | int | PK (:42), ValueGeneratedNever (`InventoryDbContext.cs:22`) |
| Quantity | int | |
| ReservedQuantity | int | |
| RowVersion | rowversion | concurrency token |
Check constraints: `CK_InventoryItems_CatalogItemId` `[CatalogItemId] > 0`; `CK_InventoryItems_Quantity` `[Quantity] >= 0`; `CK_InventoryItems_ReservedQuantity` `[ReservedQuantity] >= 0 AND [ReservedQuantity] <= [Quantity]` (`InventoryDbContext.cs:17-19`; snapshot :46-50).

**Reservations** (:75-117)
| Kolonne | Type | Note |
|---|---|---|
| OrderId | int | PK (:107) |
| CheckoutId | uniqueidentifier NULL | unikt filtreret indeks `IX_Reservations_CheckoutId` (:109-111) |
| Status | int | enum ReservationStatus |
| RejectionCode, RejectionReason | nvarchar(max) NULL | |
| RejectionProductId, RejectionRequestedQuantity, RejectionAvailableQuantity | int NULL | |
| RowVersion | rowversion | concurrency token |
Check: `CK_Reservations_OrderId` `[OrderId] > 0` (:115).

**ReservationItems** (:54-73)
| Kolonne | Type | Note |
|---|---|---|
| OrderId | int | del af PK, FK → Reservations.OrderId, cascade delete (:119-126) |
| CatalogItemId | int | del af PK |
| Quantity | int | |
Check: `[CatalogItemId] > 0`, `[Quantity] > 0` (:69-71). Ingen RowVersion (ændres aldrig efter oprettelse).
- Ingen FK fra ReservationItems.CatalogItemId → InventoryItems (Ikke fundet i model/migrations).

### Migrations (alle i `src/InventoryService.api/Repositories/Migrations/`)
| Migration | Tilføjer | Linjer |
|---|---|---|
| `20261103193913_InitialCreate` | Tabel `InventoryItems` (CatalogItemId PK, Quantity) + 2 check constraints | `..._InitialCreate.cs:13-25` |
| `20261103201706_AddReservations` | `ReservedQuantity` (default 0), tabel `Reservations` (OrderId, IsReleased bit), tabel `ReservationItems` (sammensat PK, FK cascade), check constraint ReservedQuantity | `..._AddReservations.cs:13-57` |
| `20261104073822_AddRowVersion` | `RowVersion` rowversion på `Reservations` og `InventoryItems` | `..._AddRowVersion.cs:13-27` |
| `20261109122502_AddReservationConfirmation` | `IsConfirmed` bit (default false) | `..._AddReservationConfirmation.cs:13-18` |
| `20261112084559_AddCheckoutReservationLifecycle` | `CheckoutId`, `Rejection*` (5 kolonner), `Status` int; data-migrering fra bools til Status (`CASE WHEN [IsReleased] = 1 THEN 2 WHEN [IsConfirmed] = 1 THEN 1 ELSE 0 END`, :57-60); dropper `IsConfirmed`/`IsReleased` (:62-63); unikt filtreret indeks på CheckoutId (:65-70). Down mapper Status 2 og 3 tilbage til IsReleased=1 (:118-122) | `..._AddCheckoutReservationLifecycle.cs:14-70` |
- Snapshot/Designer-filer har `ProductVersion "8.0.2"` (`InventoryDbContextModelSnapshot.cs:20`; alle Designer-filer linje 22/23).
- Seed: ingen (se §2).
- Migrering ved opstart (`Program.cs:29`).

---

## 8. Logging

| Sted | Niveau | Template | Linje |
|---|---|---|---|
| Migrationsfejl | Error | `"Inventory database migration failed"` | `Program.cs:33` |
| Malformed request | Warning | `"Malformed inventory request {MessageId}"` (MessageId fra envelope eller AMQP-property) | `Consumer:81-82` |
| Retry | Warning | `"Retrying inventory request {MessageId} for checkout {CheckoutId}"` | `Consumer:94-95` |
| Retries udtømt | Error | `"Inventory request {MessageId} for checkout {CheckoutId} exhausted retries"` | `Consumer:89-90` |
- **Struktureret**: ja, message templates med navngivne placeholders (`{MessageId}`, `{CheckoutId}`) + exception-objekt.
- **CorrelationId**: logges **ikke** i Inventory (Ikke fundet; kun MessageId/CheckoutId). Ingen `BeginScope`/logging-scope (Ikke fundet).
- Ingen success-log (ingen `LogInformation` i `src/InventoryService.api`; grep 0 træf) → man kan ikke se i loggen hvilke replies der blev sendt.
- Ingen logging i `StockService`, `InventoryCheckoutHandler`, `InventoryEndpoints`, `InventoryCheckoutReplyProducer` (ingen ILogger-afhængigheder i de filer).
- Følsomme data: domænet har ingen persondata (kun produkt-/ordre-id'er og antal). Exceptions logges fuldt (kan indeholde SQL-fejltekst). Connection string bruger Integrated Security (intet password). RabbitMQ-URI (som kan indeholde credentials) logges ikke.

---

## 9. Validering

### Indkommende beskeder
- Kuvert (`InventoryCheckoutHandler.cs:14-19`): `SchemaVersion == 1`, `MessageId`, `CheckoutId`, `CorrelationId` ≠ `Guid.Empty`, `ReplyTo == "order.checkout.replies"`, `Payload` er JSON-objekt → ellers `JsonException` → DLQ.
- MessageType skal være en af fire kendte (:21-28).
- Payload-form: `Deserialize<T>` → forkert JSON-type → `JsonException` (:149-151).
- Forretningsvalidering → afvisnings-reply (ikke DLQ): orderId > 0 (:46, :94, :116), linjer ikke-tomme, ingen null, id/antal > 0 (:50-54), ingen dubletter (:55-58). Undtagelse: `GetStockReservationStatus` med orderId ≤ 0 → `JsonException` → DLQ (:138-139).
- Domænet validerer igen (defense in depth): `ReservationItem` (:10-11), `StockReservation` ctor (:23-25), `InventoryItem` (:13, :20, :46, :56). DB check constraints som sidste værn (§7).
- `SentAtUtc` og `CausationId` valideres ikke (Ikke fundet).

### HTTP
- Request-DTO'er bruger `int?` så manglende felter kan skelnes fra 0 (`Models/Requests/*.cs`, fx `CreateStockRequest(int? CatalogItemId, int? Quantity)`).
- Eksplicit validering i handlers: `InventoryEndpoints.cs:44-47`, `:58-59`, `:68-71`, `:80-81`, `:96-98`.
- Route-constraints `{catalogItemId:int}` / `{orderId:int}` (:25-34).
- Service-lag: `ArgumentOutOfRangeException.ThrowIfNegativeOrZero` (`StockService.cs:10, 52, 130, 148, 199`) → filter → 400.
- Malformet JSON-body → 400 via ASP.NET Core minimal-API model binding (framework-adfærd; README: "Invalid inputs or malformed JSON return `400`." `README.md:83`).
- Ingen FluentValidation/DataAnnotations (Ikke fundet).

---

## 10. Fejl, risici og mangler (konkrete)

1. **Dead-lettering afhænger af manuel broker-policy.** `inventory.requests` erklæres uden DLX-argumenter (`Consumer:34-35`); policy kræves (`README.md:126`), men findes ikke i repoet (ikke i `docker-compose.rabbitmq.yml:1-17`, ingen definitions-fil). Uden policy bliver `BasicNackAsync(requeue: false)` (`Consumer:45-46`) til at beskeden **kasseres** (standard RabbitMQ-adfærd) — både malformed og beskeder med udtømte retries.
2. **Ingen outbox/inbox (dual write).** DB-commit (via `StockService`) og publish (`Consumer:76`) er to separate operationer. Afbødes af ack-efter-publish + idempotent replay, men README anerkender mangel: "Durable inbox/outbox handoffs and persisted technical retries are still required" (`README.md:131`).
3. **Retries er kun in-memory** (`Consumer:15-16, 96`) — tabes ved genstart (beskeden redeliveres dog, da den ikke er acket). Ingen automatisk redrive fra DLQ (Ikke fundet).
4. **Head-of-line blocking**: prefetch 1 (`Consumer:36-37`) + `Task.Delay` op til 2+5+15 = 22 s (`Consumer:96`) blokerer alle andre beskeder på den instans.
5. **Ingen backoff i optimistisk retry** (`StockService.cs:206-221`): 5 umiddelbare forsøg; ved høj contention på populær vare kan de alle fejle.
6. **Deadlocks/transiente SQL-fejl** (fx 1205) oversættes ikke (`InventoryRepository.cs:53-61` dækker kun concurrency + 2601/2627) og der er ingen `EnableRetryOnFailure` (`RepositoryRegistration.cs:10-12`) → HTTP 500; i checkout-stien fanges de af consumer-retry.
7. **Ingen global exception handler / ProblemDetails** for HTTP (`Program.cs:25-44`); uventede fejl → 500. 400/404/409 returnerer rå strenge (`InventoryEndpoints.cs:17-20`), ikke ProblemDetails.
8. **RabbitMQ-forbindelse ved opstart**: synkron `GetAwaiter().GetResult()` i DI-fabrik uden retry (`Program.cs:17-21`). **Usikker** på præcis host-adfærd, men ud fra koden kaster `GetRequiredService<IConnection>()` (`Consumer:23`) i `ExecuteAsync` hvis broker er nede, og med .NET's standard `BackgroundServiceExceptionBehavior.StopHost` vil appen sandsynligvis stoppe.
9. **Ingen health checks** (grep 0 træf) — gateway/App Service kan ikke spørge om DB/broker-sundhed.
10. **Ingen autentifikation/autorisation** på HTTP-API'et (`README.md:67`; intet i `Program.cs`). Lagerjustering kan kaldes af alle der når servicen direkte; kun gateway-rate-limit (`src/ApiGateway/appsettings.json:103`).
11. **Return Address er hårdkodet**: reply sendes altid til `order.checkout.replies` (`Producer:28`); `ReplyTo` valideres kun (`InventoryCheckoutHandler.cs:15`). Servicen kan derfor kun bruges af Order — tæt kobling.
12. **Inkonsistent fejlhåndtering for GetStockReservationStatus**: ugyldigt orderId → `JsonException` → DLQ (`InventoryCheckoutHandler.cs:138-139`), mens de andre typer svarer med en afvisnings-reply.
13. **`MarkReleased()` uden guard** (`StockReservation.cs:58-61`): en `Rejected` reservation kan frigives og bliver `Released` (`StockService.cs:161-178`); en efterfølgende ReserveStock-replay får så `ReservationReleased` i stedet for den oprindelige afvisningskode.
14. **Lager forbruges aldrig**: `Confirm()` ændrer kun status (`StockReservation.cs:50-56`); der er ingen "ship/fulfil"-operation der sænker både `Quantity` og `ReservedQuantity`. Bekræftede reservationer holder enhederne reserveret for evigt; `SetQuantity` kan ikke gå under reserveret (`InventoryItem.cs:21-24`) og `Delete` kræver Reserved=0 (`StockService.cs:44-45`). README: fulfillment er uden for scope (`README.md:104`).
15. **Død kode**: `InventoryConflictException.Shortage` sættes (`StockService.cs:109-110`) men læses aldrig (grep i `src` og `tests`: kun defineret i `InventoryConflictException.cs:7`). HTTP 409 returnerer kun beskeden.
16. **Release-årsag ignoreres**: Order sender `Reason` (`src/OrderService.api/Services/CheckoutProcessManager.cs:648`), Inventorys `OrderPayload` har kun OrderId (`InventoryCheckoutHandler.cs:153`).
17. **Ny kanal pr. reply** (`Producer:15`) — overhead pr. besked (fint ved lav volumen).
18. **Framework-inkonsistens**: `InventoryService.api.csproj:3` = `net10.0`, mens `Directory.Packages.props:4` sætter `net8.0` som default og EF Core-pakker er `8.0.2` (`Directory.Packages.props:36-37, 44`). `global.json:3` = `"version": "10.0.100"` — CLAUDE.md siger at global.json låser til 8.0-serien, hvilket **ikke** passer med arbejdskopien. OrderService og ApiGateway er `net8.0` (`src/OrderService.api/OrderService.api.csproj:4`, `src/ApiGateway/ApiGateway.csproj:4`) → blandede frameworks på tværs af services. README: "Inventory targets .NET 10." (`README.md:5`).
19. **Ingen Docker for Inventory**: ingen Dockerfile i `src/InventoryService.api`, ikke i `docker-compose*.yml`. CI/CD: `.github/workflows/inventory.yml` — unit tests + `dotnet publish` (:42-46), integrationstests på `windows-latest` med LocalDB (:54-62), deploy til Azure App Service `app-eshop-inventory` via publish profile-secret `AZURE_INVENTORY_PUBLISH_PROFILE` (værdi ikke i repo) (:64-78). Framework-dependent publish (`README.md:5`).
20. **Port-forskel**: launchSettings bruger 56562/56563 (`Properties/launchSettings.json:9`), gatewayen forventer `http://localhost:57967/` (`src/ApiGateway/appsettings.Development.json:26`) → skal startes med `--no-launch-profile --urls http://localhost:57967` (`README.md:32`).
21. **Migrering ved opstart** (`Program.cs:29`) kræver DDL-rettigheder i drift; **Usikker** på adfærd hvis flere instanser migrerer samtidigt.
22. Ingen TTL/udløb på requests og ingen validering af `SentAtUtc` → en meget gammel ReserveStock behandles stadig (dog afbødet af gemte afvisninger/tombstones).
23. HTTP-reservation og checkout-reservation deler nøglerummet `OrderId` (`InventoryDbContext.cs:31`): en manuel HTTP-reservation på et ordre-id som Order senere bruger giver `CheckoutBindingMismatch` (`StockService.cs:187-192`).

---

## 11. EIP-/microservice-patterns

| Pattern | Hvor | Begrundelse |
|---|---|---|
| **Request-Reply** | `Consumer:49` (forbruger `inventory.requests`), `Producer:26-32` (svarer på `order.checkout.replies`) | Hver kommando giver præcis ét svar |
| **Correlation Identifier** | `InventoryCheckoutHandler.cs:34` (`CorrelationId = request.CorrelationId`), `Producer:22` (AMQP CorrelationId) | Order matcher svar til ventende request (Order laver ny CorrelationId pr. request: `CheckoutProcessManager.cs:522`) |
| **Causation ID** (udvidelse) | `InventoryCheckoutHandler.cs:35` (`CausationId = request.MessageId`) | Sporbarhed: hvilken besked udløste svaret |
| **Return Address** (delvist) | `InventoryCheckoutHandler.cs:15` (valideres), `Producer:28` (hårdkodet) | Feltet findes, men bruges ikke dynamisk — se risiko 11 |
| **Envelope Wrapper** | `Messages/CheckoutMessageEnvelope.cs:5-18` | Metadata adskilt fra payload (`JsonElement`) |
| **Command Message + Message Type / Selector** | `InventoryCheckoutHandler.cs:21-28`; `Producer:20` (`Type`) | Én kø, flere kommandotyper, dispatch på MessageType |
| **Point-to-Point Channel** | `inventory.requests` via default exchange (`Consumer:34`; Order `CheckoutRequestProducer.cs:70-72`) | Én modtager pr. besked |
| **Service Activator** | `Consumer:71-73` kalder `InventoryCheckoutHandler` → `IStockService` | Messaging-laget aktiverer en transport-uafhængig service (samme `StockService` som HTTP) |
| **Idempotent Receiver** | `StockService.cs:74-85` (replay), `:113-117` (gemt afvisning), `:157-159` (tombstone), `:161-162` (gentaget release); `InventoryDbContext.cs:31, 34` (PK/unik indeks) | Dublerede/gentagne beskeder ændrer ikke tilstand; dedup på forretningsnøgle (OrderId/CheckoutId), ikke MessageId |
| **Transactional Client** | `InventoryRepository.cs:36-66` (DB-transaktion), `Consumer:42-46` (ack først efter bekræftet reply) | DB-ændringer atomare; beskeden fjernes først når arbejdet + svaret er sikret. Ikke én fælles DB+broker-transaktion (ingen outbox) |
| **Guaranteed Delivery** | durable køer (`Consumer:28, 34`), `DeliveryModes.Persistent` (`Producer:23`), publisher confirms (`Producer:13-14`), `mandatory: true` (`Producer:29`), `autoAck: false` (`Consumer:49`) | At-least-once mellem Inventory og Order |
| **Retry** | Consumer 2/5/15 s (`Consumer:15-16, 85-97`); optimistisk 5× (`StockService.cs:204-223`) | Teknisk retry vs. concurrency-retry, adskilt |
| **Dead Letter Channel / Invalid Message Channel** | `Consumer:26-31` (DLX + `inventory.requests.dead`), `:45-46` (nack uden requeue), `:79-83` (malformed) | Kræver broker-policy (`README.md:126`) |
| **Competing Consumers** (muliggjort) | `BasicQosAsync(prefetchCount: 1)` (`Consumer:36-37`) | Flere instanser kan dele køen sikkert pga. idempotens + optimistisk concurrency. **Usikker** om der faktisk køres flere instanser; `README.md:127` taler om "all Inventory instances" |
| **Optimistic concurrency (Optimistic Offline Lock)** | `RowVersion` + `IsRowVersion()` (`InventoryDbContext.cs:23, 33`), oversættelse (`InventoryRepository.cs:53-61`) | Ingen låse; konflikter opdages ved gem |
| **Saga-deltager / Reservation (Try-Confirm-Cancel)** | Reserve (`StockService.cs:69-126`) → Confirm (`:128-138`) / Release = kompenserende handling (`:146-181`) | Order's `CheckoutProcessManager` er orkestratoren; Inventory leverer reservér/bekræft/annullér |
| **Tombstone / håndtering af out-of-order** | `StockReservation.RecordEarlyRelease` (`StockReservation.cs:35-39`), `StockService.cs:152-159` | Release der ankommer før Reserve blokerer en sen Reserve (`README.md:123`) |
| **Database per Service** | `InventoryDb` (`appsettings.json:3`), ingen FK'er ud af servicen (`InventoryDbContext.cs:37`; `README.md:114`) | Egen DbContext og database |
| **API Gateway** (eksternt) | `src/ApiGateway/appsettings.json:96-107` | Gateway-rute + per-service circuit (`README.md:54`); **Circuit Breaker findes ikke i Inventory-koden** (Ikke fundet) |

---

## 12. Bedste kodeuddrag til eksamensslides

1. **`src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:26-50`** — topologi: DLX, DLQ, binding, durable request-kø, prefetch 1, manuel ack/nack uden requeue. Viser Dead Letter Channel + Guaranteed Delivery + Competing Consumers-forudsætning.
2. **`src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:54-99`** — retry-loop med 2/5/15 s, skelnen mellem malformed (straks DLQ) og tekniske fejl (retry), og den cachede `reply` så forretningslogik ikke genkøres når kun publish fejler.
3. **`src/InventoryService.api/Producers/InventoryCheckoutReplyProducer.cs:9-33`** — publisher confirms, Persistent, MessageId/CorrelationId/Type, mandatory, timeout. Viser Guaranteed Delivery + Correlation Identifier.
4. **`src/InventoryService.api/Services/InventoryCheckoutHandler.cs:11-40`** — kuvert-validering, dispatch på MessageType, reply-kuvert med CorrelationId/CausationId. Viser Envelope Wrapper, Command Message, Correlation Identifier, Service Activator (transport-uafhængig).
5. **`src/InventoryService.api/Services/StockService.cs:69-126`** — all-or-nothing-reservation i to faser + idempotent replay + gemt afvisning. Kerneeksemplet på Idempotent Receiver og atomar multi-linje-reservation.
6. **`src/InventoryService.api/Services/StockService.cs:204-223` + `src/InventoryService.api/Repositories/InventoryRepository.cs:47-76`** — optimistisk retry-loop og oversættelse af `DbUpdateConcurrencyException`/2601/2627 til `InventoryConcurrencyException`; bevidst ingen retry ved usikker commit; rollback + `ChangeTracker.Clear()`.
7. **`src/InventoryService.api/Entities/StockReservation.cs:35-70`** (evt. med `Entities/InventoryItem.cs:44-62`) — livscyklus: tombstone (early release), gemt afvisning, Confirm-guard, enum-tilstande. Viser rig domænemodel og saga-tilstande.
8. **`src/InventoryService.api/Repositories/InventoryDbContext.cs:13-50`** — check constraints, RowVersion, PK på OrderId og unikt indeks på CheckoutId: databasen håndhæver invarianter og idempotens. Viser Database per Service (kommentar :37).

---

## Bilag: relaterede tests (ikke gennemgået i detaljer)
- `tests/InventoryService.Tests/` — `InventoryCheckoutHandlerTests.cs` (68 linjer), `InventoryItemTests.cs` (207), `StockServiceTests.cs` (213).
- `tests/IntegrationTests/InventoryService/` — `InventoryApiFactory.cs`, `InventoryApiTests.cs`, `InventoryCheckoutMessagingTests.cs` (fx `ReserveAndConfirm_UseTheOrderReplyFormat` :17, `EarlyRelease_BlocksLateReserveButAllowsNewOrders` :66), `InventoryConcurrencyTests.cs`, `InventoryGatewayIntegrationTests.cs`, `InventoryReservationTests.cs`.
- README: "No RabbitMQ connection is needed for these tests." (`README.md:150`) → messaging-testene kalder handleren direkte, ikke en rigtig broker (**Usikker**: udledt af README, testfilerne er ikke læst i detaljer).
