# 02 · Hver service for sig

> Hver service har samme opbygning: **ansvar og bounded context → HTTP-endpoints → beskeder ind og ud →
> database → vigtigste klasser → særlige bemærkninger**. Alle linjenumre henviser til arbejdskopien.
>
> Læsevejledning: OrderService står først, fordi den er "dirigenten" i checkout-flowet (Process
> Manager). Basket, Catalog og Inventory er "musikerne", der svarer på Orders requests. Gateway og
> monolit står til sidst.

---

## 2.1 OrderService (`src/OrderService.api`)

### 2.1.1 Ansvar og bounded context

OrderService ejer to ting:

1. **Ordren** (`Order` med `OrderItem`, `Address`, `CatalogItemOrdered`, `OrderStatus`) – den
   historiske registrering af, hvad en køber har bestilt, til hvilken pris og hvorhen.
2. **Checkout-processen** (`CheckoutProcess` med `CheckoutLine` og `CheckoutState`) – den
   langvarige forretningstransaktion (saga), der koordinerer Basket, Catalog og Inventory, indtil
   ordren er bekræftet eller afvist.

Bounded context: "Ordering". Ordet *Order* betyder her en bekræftet (eller afvist) handel med et
prissnapshot – ikke en kurv og ikke en lagerreservation. Det ses af, at ordrelinjen gemmer navn,
billede og pris som en kopi (Value Object), ikke som en reference til kataloget:

```csharp
// src/OrderService.api/Entities/OrderAggregate/CatalogItemOrdered.cs:5-20
/// Represents a snapshot of the item that was ordered. If catalog item details change, details of
/// the item that was part of a completed order should not change.
public class CatalogItemOrdered // ValueObject
{
    public CatalogItemOrdered(int catalogItemId, string productName, string pictureUri)
    {
        Guard.Against.OutOfRange(catalogItemId, nameof(catalogItemId), 1, int.MaxValue);
        Guard.Against.NullOrEmpty(productName, nameof(productName));
        Guard.Against.NullOrEmpty(pictureUri, nameof(pictureUri));
        ...
```

**Hvorfor snapshot?** Fordi Catalog ejer prisen og kan ændre den. Hvis ordren kun gemte
`CatalogItemId`, ville en gammel ordre pludselig vise en ny pris. Snapshot er også det, der gør
database-per-service muligt: Order behøver ingen foreign key til Catalogs tabel.

### 2.1.2 Opstart og konfiguration (`Program.cs`)

| Hvad | Hvor | Forklaring |
|---|---|---|
| EF Core + SQL Server, `OrderConnection` | `Program.cs:16-20` | `EnableRetryOnFailure()` (linje 19) = EF Cores indbyggede retry ved forbigående SQL-fejl (fx Azure SQL, der vågner) |
| Repositories (Ardalis) | `Program.cs:23-24` | Generisk `EfRepository<T>` (scoped) |
| RabbitMQ-forbindelse (singleton) | `Program.cs:27-39` | URI fra `RabbitMQ:Uri`, ellers fallback `amqp://guest:guest@localhost:5672/` (linje 32-34). `ClientProvidedName = "OrderService"` (linje 35) gør forbindelsen genkendelig i RabbitMQ Management UI |
| Reply-consumer | `Program.cs:42` | `AddHostedService<OrderCheckoutReplyConsumer>()` |
| Deadline-worker | `Program.cs:45` | `AddHostedService<CheckoutDeadlineWorker>()` |
| Producer (singleton) | `Program.cs:48` | `ICheckoutRequestProducer → CheckoutRequestProducer` |
| Process Manager (scoped) | `Program.cs:51` | Ny instans pr. HTTP-request / pr. besked |
| Health check mod DB | `Program.cs:54` | `AddHealthChecks().AddDbContextCheck<OrderDbContext>()` |
| Migration + seed ved opstart | `Program.cs:58-70` → `Data/OrderContextSeed.cs:15-18` | `Database.Migrate()` køres ved opstart; seed indsætter én demo-ordre, hvis tabellen er tom (linje 20-25). Fejl prøves igen op til 10 gange **uden pause** (`OrderContextSeed.cs:27-35`), og fejler det stadig, logges det, og **appen starter alligevel** uden database (`Program.cs:66-69`) – modsat Inventory, der stopper |
| Swagger kun i Development | `Program.cs:73-77` | |

Bemærk: `ConnectionFactory` sætter ikke `AutomaticRecoveryEnabled` eller andre recovery-indstillinger
eksplicit (`Program.cs:29-36`); RabbitMQ.Client 7 har automatisk recovery slået til som standard
(**Usikker**: det er klientbibliotekets standard, ikke noget koden selv sætter).
`appsettings.json:3` peger på LocalDB; i Azure overskrives den af en App Service-indstilling (se
afsnit 7 og 9).

### 2.1.3 HTTP-endpoints

Alle endpoints er bygget med `MinimalApi.Endpoint` (`IEndpoint`), registreret via
`builder.Services.AddEndpoints()` og `app.MapEndpoints()` (`Program.cs:52` og `:80`).

| Metode og rute | Klasse | Hvad den gør |
|---|---|---|
| `POST api/orders/checkouts` (header `Idempotency-Key`) | `Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs:75-86` | Starter checkout-sagaen. Svarer **202 Accepted** + `Location`/`StatusUrl` |
| `GET api/orders/checkouts/{checkoutId}` | `Endpoints/OrderEndpoints/GetCheckoutStatusEndpoint.cs:52-57` | Status til polling: `Processing`/`Completed`/`Failed` + intern `State`, `OrderId`, `FailureReason`, `RecoveryStatus` |
| `GET api/orders/{orderId}` | `Endpoints/OrderEndpoints/OrderGetByIdEndpoint.cs:15-21` | Én ordre med linjer (`OrderDetailDto`) |
| `GET api/orders?buyerId=…` | `Endpoints/OrderEndpoints/OrderListByBuyerEndpoint.cs:15-21` | Købers ordrer (`OrderSummaryDto`) |
| `GET health` | `Endpoints/HealthEndpoints/HealthEndpoint.cs:29-33` | Kører health checks (DB); 200 eller 503 |

**Start checkout – linje for linje** (`StartCheckoutEndpoint.cs:13-60`):

```csharp
// src/OrderService.api/Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs:34-59
var existing = await checkoutRepository.FirstOrDefaultAsync(new CheckoutProcessByCheckoutIdSpec(checkoutId));

if (existing != null)
{
    // Samme nøgle og samme request er et genforsøg; samme nøgle med andet indhold er en konflikt
    return existing.IsSameRequest(request.BasketId, request.BuyerId, address)
        ? AcceptedResponse(request, existing.CheckoutId)
        : Results.Conflict("Idempotency-Key has already been used with a different request.");
}

// En anden nøgle på en kurv, der allerede har en checkout i gang, afvises
var activeOnBasket = await checkoutRepository.FirstOrDefaultAsync(new ActiveCheckoutByBasketIdSpec(request.BasketId));
if (activeOnBasket != null)
{
    return Results.Conflict("The basket already has a checkout in progress.");
}

var checkoutProcess = new CheckoutProcess(checkoutId, request.BasketId, request.BuyerId, address);
await checkoutRepository.AddAsync(checkoutProcess);

// Tag første trin i flowet (AwaitingBasket -> AwaitingCatalog)
await manager.AdvanceOrderAsync(checkoutId);

return AcceptedResponse(request, checkoutProcess.CheckoutId);
```

1. `Idempotency-Key`-headeren bindes til en **ikke-nullable** `Guid checkoutId` (linje 77). Mangler
   headeren, eller er den ikke en GUID, afviser ASP.NET Core requestet med 400 allerede ved
   parameter-binding – før `HandleAsync` kører. Tjekket i linje 16-19 fanger kun en eksplicit tom GUID
   (`00000000-…`) og bruges af unit-testene, der kalder `HandleAsync` direkte.
2. Validering af `BuyerId`, adresse og `BasketId` (linje 21-29) → 400.
3. **Idempotens på HTTP-niveau** (linje 34-42): Findes checkouten allerede, og er det samme request
   (`CheckoutProcess.IsSameRequest`, `Entities/OrderAggregate/CheckoutProcess.cs:49-58`), svares der
   202 igen uden at starte noget nyt. Er indholdet anderledes → 409.
4. Kun én aktiv checkout pr. kurv (linje 45-50, `Specifications/ActiveCheckoutByBasketIdSpec.cs:13-15`).
5. `CheckoutProcess` oprettes i tilstand `AwaitingBasket` med deadline = nu + 2 min
   (`CheckoutProcess.cs:23` og `:35-43`) og gemmes (linje 54).
6. `AdvanceOrderAsync` (linje 57) sender den første request (`PrepareBasketForCheckout`) **inden for
   HTTP-requesten** og returnerer straks.
7. 202 Accepted med `StatusUrl = /api/orders/checkouts/{id}` (linje 62-71).

Dette er mønstret **Asynchronous Request-Reply over HTTP** (202 + status-URL + polling): klienten
får straks besked om, at arbejdet er modtaget, og spørger selv efter resultatet.

Kendt svaghed (også nævnt i `docs/status.md`): to samtidige requests med samme nøgle kan begge nå
forbi linje 34 og den ene få en `DbUpdateException` fra det unikke indeks på `CheckoutId`
(`Data/Config/CheckoutProcessConfiguration.cs:21`) → HTTP 500 i stedet for 202.

### 2.1.4 Beskeder ind og ud

**Kønavne** er samlet ét sted:

```csharp
// src/OrderService.api/Messages/CheckoutQueues.cs:6-19
public static class CheckoutQueues
{
    // Requests fra Order til de andre services
    public const string Basket = "basket.requests";
    public const string Catalog = "catalog.requests";
    public const string Inventory = "inventory.requests";

    // Replies fra de andre services tilbage til Order
    public const string Replies = "order.checkout.replies";

    // Dead-letter: svar, OrderService ikke kunne behandle, havner her i stedet for at forsvinde
    public const string DeadLetterExchange = "eshop.checkout.dead";
    public const string RepliesDead = "order.checkout.replies.dead";
}
```

**Kuverten** (Envelope Wrapper / Canonical Data Model for checkout-beskeder):

```csharp
// src/OrderService.api/Messages/CheckoutMessageEnvelope.cs:5-16
public sealed record CheckoutMessageEnvelope
{
    public Guid MessageId { get; set; }
    public Guid CheckoutId { get; set; }
    public Guid CorrelationId { get; set; }
    public Guid? CausationId { get; set; }
    public string MessageType { get; set; } = string.Empty;
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset SentAtUtc { get; set; }
    public string? ReplyTo { get; set; }
    public JsonElement Payload { get; set; }
}
```

| Felt | Formål (EIP-begreb) |
|---|---|
| `MessageId` | Unik id pr. besked (kunne bruges til Idempotent Receiver – se afsnit 4.8) |
| `CheckoutId` | Hvilken saga beskeden hører til (sagaens nøgle) |
| `CorrelationId` | **Correlation Identifier**: hvilket request et reply svarer på |
| `CausationId` | Hvilken besked der forårsagede denne. Sættes **ikke** af Orders producer (`Producers/CheckoutRequestProducer.cs:28-37`) – feltet er reserveret |
| `MessageType` | **Format Indicator** / "Command name": fortæller modtageren, hvordan `Payload` skal læses |
| `SchemaVersion` | **Format Indicator** (versionsnummer), altid `1` (linje 12) |
| `SentAtUtc` | Tidsstempel |
| `ReplyTo` | **Return Address** (også sat som AMQP-property) |
| `Payload` | Selve indholdet som rå JSON (`JsonElement`), så kuverten kan læses uden at kende typen |

**Requests, Order sender** (alle via `CheckoutRequestProducer.SendAsync`):

| MessageType | Kø | Payload (fil:linje) | Sendes fra |
|---|---|---|---|
| `PrepareBasketForCheckout` | `basket.requests` | `{ basketId, buyerId }` (`Messages/Basket/PrepareBasketForCheckoutPayload.cs:5-6`) | `Services/CheckoutProcessManager.cs:450-455` |
| `GetCatalogItemsByIds` | `catalog.requests` | `{ catalogItemIds: [int] }` (`Messages/Catalog/GetCatalogItemsByIdsPayload.cs:5`) | `CheckoutProcessManager.cs:480-485` |
| `ReserveStock` | `inventory.requests` | `{ orderId, items: [{catalogItemId, quantity}] }` (`Messages/Inventory/ReserveStockPayload.cs:5-6`, `StockLineDto.cs:5-6`) | `CheckoutProcessManager.cs:527-532` |
| `ConfirmStockReservation` | `inventory.requests` | `{ orderId }` (`Messages/Inventory/ConfirmStockReservationPayload.cs:5`) | `CheckoutProcessManager.cs:567-572` |
| `CompleteBasketCheckout` | `basket.requests` | `{ basketId, buyerId, orderId }` (`Messages/Basket/CompleteBasketCheckoutPayload.cs:5-7`) | `CheckoutProcessManager.cs:606-611` |
| `ReleaseStockReservation` | `inventory.requests` | `{ orderId, reason }` (`Messages/Inventory/ReleaseStockReservationPayload.cs:5-6`) | `CheckoutProcessManager.cs:643-648` |
| `ReleaseBasketCheckout` | `basket.requests` | `{ basketId, buyerId, reason }` (`Messages/Basket/ReleaseBasketCheckoutPayload.cs:5-7`) | `CheckoutProcessManager.cs:671-676` |
| `GetStockReservationStatus` | `inventory.requests` | `{ orderId }` (`Messages/Inventory/GetStockReservationStatusPayload.cs:3`) | `CheckoutProcessManager.cs:175-176` |

**Replies, Order modtager** på `order.checkout.replies` (håndteres i `HandleReplyAsync`,
`CheckoutProcessManager.cs:192-390`):

| MessageType | Gyldig i tilstand | Payload (fil:linje) | Næste tilstand |
|---|---|---|---|
| `BasketPrepared` | `AwaitingBasket` | `{ items: [{catalogItemId, quantity}] }` (`Messages/Basket/BasketPreparedPayload.cs:5`) | `AwaitingCatalog` (`:208-223`) |
| `BasketPreparationRejected` | `AwaitingBasket` | `{ reason }` (`BasketPreparationRejectedPayload.cs:5`) | `Failed` (`:363-372`) |
| `CatalogItemsReturned` | `AwaitingCatalog` | `{ items: [{catalogItemId, name, price, pictureUri}] }` (`Messages/Catalog/CatalogItemsReturnedPayload.cs:5`, `CatalogItemDto.cs:5-8`) | `AwaitingStockReservation`, eller `ReleasingBasket` hvis en vare mangler (`:225-251`) |
| `CatalogLookupRejected` | `AwaitingCatalog` | `{ reason }` (`CatalogLookupRejectedPayload.cs:5`) | `ReleasingBasket` (`:374-384`) |
| `StockReserved` | `AwaitingStockReservation` | `{ orderId }` (`StockReservedPayload.cs:5`) | `AwaitingStockConfirmation` (`:253-265`) |
| `StockReservationRejected` | `AwaitingStockReservation` | `{ reason, code? }` (`StockReservationRejectedPayload.cs:5-6`) | `ReleasingStock` (hvis `code` er `CheckoutBindingMismatch`/`ReservationItemsMismatch`) ellers `ReleasingBasket` (`:289-308`) |
| `StockReservationConfirmed` | `AwaitingStockConfirmation` | `{}` (`StockReservationConfirmedPayload.cs:3`) | Ordre → `Confirmed`; checkout → `OrderConfirmedCleanupPending` (`:267-287`) |
| `StockConfirmationRejected` | `AwaitingStockConfirmation` | `{ reason }` | `ReleasingStock` (`:310-326`) |
| `BasketCheckoutCompleted` | `OrderConfirmedCleanupPending` | `{}` | `Completed` (`:328-338`) |
| `StockReservationReleased` / `StockReservationStatusReturned` | `ReleasingStock` | `{ orderId, checkoutId?, status? }` (`StockReservationStatusPayload.cs:5-7`) | `ReleasingBasket` eller ny release eller `NeedsAttention` (`:340-343` → `:392-419`) |
| `StockReleaseRejected` | `ReleasingStock` | `{ orderId, code, reason }` (`StockReleaseRejectedPayload.cs:3`) | Bliver i `ReleasingStock`, `RecoveryStatus = NeedsAttention` (`:345-349`) |
| `BasketCheckoutReleased` | `ReleasingBasket` | `{}` | `Failed` (`:351-361`) |

Alle andre kombinationer (forkert tilstand, ukendt type) rammer `default: return;` (`:387-388`) og
beskeden **ackes og ignoreres** (se 3.3).

### 2.1.5 Database

- **Egen database**: `OrderService.api.OrderDb` på LocalDB (`appsettings.json:3`), i Azure
  `eshop-order-service` (ifølge `docs/status.md`, ikke i koden). Deles ikke med andre services –
  ingen anden service har `OrderConnection` eller `OrderDbContext`.
- `OrderDbContext` (`Data/OrderDbContext.cs:10-12`): `Orders`, `OrderItems`, `CheckoutProcesses`
  (+ `CheckoutLine` som afhængig tabel).

| Tabel | Oprettet af migration | Vigtige kolonner/indeks |
|---|---|---|
| `Orders` | `20261006121702_InitialCreate.cs:15` | `BuyerId` (max 256), `ShipToAddress_*` (owned type), `OrderDate`; **`Status`** og **`CheckoutId`** + unikt indeks `IX_Orders_CheckoutId` (tilføjet i `20261106095530_AddOrderStatusAndCheckoutId.cs:15-28`; unikt via `Data/Config/OrderConfiguration.cs:19`) |
| `OrderItems` | `InitialCreate.cs:34` | `ItemOrdered_*` (snapshot), `UnitPrice decimal(18,2)` (`OrderItemConfiguration.cs:20-22`) |
| `CheckoutProcesses` | `20261106102227_AddCheckoutProcess.cs:15` | `CheckoutId` (unikt, `CheckoutProcessConfiguration.cs:21`), `State`, `BasketId`, `BuyerId`, adresse, `FailureReason` (max 500), `ExpectedCorrelationId`, `DeadlineAt`, `RecoveryStatus`, `StockRecoveryDueAt`, **`RowVersion`** (optimistisk concurrency, `CheckoutProcessConfiguration.cs:22`) |
| `CheckoutLine` | `20261107082457_AddCheckoutLines.cs:14` | `CatalogItemId`, `Quantity`, snapshot `ProductName`/`UnitPrice`/`PictureUri` (`20261107084417_AddCheckoutLineSnapshot.cs`) |

Migrationsrækkefølgen fortæller udviklingen af sagaen: `AddCheckoutFailureReason` →
`AddCheckoutExpectedCorrelationId` → `AddCheckoutDeadline` → `AddStockReleaseRecovery`
(`Migrations/`).

`OrderStatus` (`Entities/OrderAggregate/OrderStatus.cs:3-9`): `Confirmed = 0` med vilje, så
eksisterende ordrer (før status fandtes) automatisk blev `Confirmed`; derefter `PendingInventory`,
`Rejected`, `Cancelled`. En ordre oprettet med `checkoutId` starter som `PendingInventory`, uden som
`Confirmed` (`Order.cs:20-27`). `Cancel()` (`Order.cs:72-75`) kaldes ikke nogen steder (grep:
**Ikke fundet i koden** som kald).

### 2.1.6 De vigtigste klasser

| Klasse | Rolle | Pattern |
|---|---|---|
| `Services/CheckoutProcessManager.cs` | Tilstandsmaskinen for checkout. `AdvanceOrderAsync` (`:49-115`) kører handlers i en løkke; `HandleReplyAsync` (`:192-390`) flytter tilstand ved replies; `CancelAsync` (`:125-154`) annullerer ved timeout; `ReconcileStockReleaseAsync` (`:156-177`) spørger Inventory, hvis frigivelse er uafklaret | **Process Manager**, orkestreret **Saga** |
| `Entities/OrderAggregate/CheckoutProcess.cs` | Sagaens gemte tilstand (Process Instance): `State`, `ExpectedCorrelationId`, `DeadlineAt`, `RecoveryStatus`, `Lines` | Process Manager-tilstand |
| `Consumers/OrderCheckoutReplyConsumer.cs` | `BackgroundService`, der lytter på `order.checkout.replies`, deklarerer DLX, ack/nack | **Event-Driven Consumer**, **Dead Letter Channel** |
| `Producers/CheckoutRequestProducer.cs` | Pakker payload i kuvert og publicerer persistent med publisher confirms | **Messaging Gateway**, **Envelope Wrapper**, **Guaranteed Delivery** |
| `Workers/CheckoutDeadlineWorker.cs` | Hvert 10. sekund: annullér udløbne checkouts og afstem lagerfrigivelser | **Timeout** (Process Manager-timer), **Polling Consumer** af egen DB |
| `Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs` | Starter sagaen, idempotent via `Idempotency-Key` | **Idempotent Receiver** (HTTP) |

**Process Manager-løkken** (det vigtigste uddrag i hele projektet):

```csharp
// src/OrderService.api/Services/CheckoutProcessManager.cs:49-74 (forkortet)
public async Task AdvanceOrderAsync(Guid checkoutId)
{
    var checkout = await _repository.FirstOrDefaultAsync(new CheckoutProcessByCheckoutIdSpec(checkoutId));
    if (checkout is null) { return; }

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
            ...
            default:
                return;
        }
    }
}
```

Hver `Handle…Async` sender (højst) én request og returnerer `false` ("vent på reply"). Løkken
fortsætter kun, når en handler returnerer `true` – `FailAsync` (`:685-691`) returnerer `true`, men den
kaldes ikke som returværdi fra en handler i den nuværende kode, så i praksis sender
`AdvanceOrderAsync` **højst én request pr. kald** og stopper. "Højst", fordi nogle handlers returnerer
`false` uden at sende noget: `HandleAwaitingStockConfirmationAsync` og
`HandleOrderConfirmedCleanupPendingAsync`, hvis ordren mangler (`:547-550`, `:587-590`), og
`HandleReleasingStockAsync`, der ved en bekræftet/manglende ordre kun markerer `NeedsAttention` (`:622-626`).

**Correlation-tjekket** – sagaens beskyttelse mod gamle og dobbelte replies:

```csharp
// src/OrderService.api/Services/CheckoutProcessManager.cs:192-208
public async Task HandleReplyAsync(CheckoutMessageEnvelope envelope)
{
    var checkout = await _repository.FirstOrDefaultAsync(new CheckoutProcessByCheckoutIdSpec(envelope.CheckoutId));
    if (checkout is null) { return; }

    if (checkout.ExpectedCorrelationId != envelope.CorrelationId) { return; }

    switch (envelope.MessageType)
    {
        case "BasketPrepared" when checkout.State == CheckoutState.AwaitingBasket:
```

Før hver request genereres et nyt `CorrelationId`, som **gemmes på checkouten før beskeden sendes**:

```csharp
// src/OrderService.api/Services/CheckoutProcessManager.cs:444-456
private async Task SendPrepareBasketAsync(CheckoutProcess checkout)
{
    var correlationId = Guid.NewGuid();
    checkout.ExpectReply(correlationId);
    await _repository.UpdateAsync(checkout);

    await _producer.SendAsync(
        CheckoutQueues.Basket,
        "PrepareBasketForCheckout",
        checkout.CheckoutId,
        correlationId,
        new PrepareBasketForCheckoutPayload { BasketId = checkout.BasketId, BuyerId = checkout.BuyerId });
}
```

Kommentaren i koden (`:440-443`) forklarer rækkefølgen: "Gemmer først CorrelationId på checkouten
og sender derefter. Går noget galt midt imellem, har vi et gemt id uden besked, ikke en besked uden
id." Dvs. et reply kan aldrig komme før Order ved, at den venter på det.

Kombinationen **`ExpectedCorrelationId` + `case … when State == …`** gør reply-håndteringen
idempotent:

- **Normalt fanges en dublet af CorrelationId-tjekket** (linje 201): når et reply behandles, kalder
  Order `AdvanceOrderAsync`, som sætter og gemmer et **nyt** `ExpectedCorrelationId` for næste request
  (fx `:473-478`) – før replyet ackes (`OrderCheckoutReplyConsumer.cs:86-90`). En dublet bærer derfor
  et gammelt id. Det samme gælder et forsinket reply til et gammelt request.
- **Tilstandsvagten (`when State == …`) er den afgørende beskyttelse ved slut-overgangene**, hvor intet
  nyt CorrelationId sættes (`BasketCheckoutCompleted` `:336-337`, `BasketCheckoutReleased` `:359-360`,
  `BasketPreparationRejected` `:371`), og i crash-vinduet mellem at en tilstand er gemt og næste request
  er sendt (fx mellem `:220` og `:222`, se 3.3.8).

**Lokal transaktion mellem ordre og checkout**: Når lageret er bekræftet, ændres både ordren og
checkouten, men kun checkouten "opdateres" eksplicit:

```csharp
// src/OrderService.api/Services/CheckoutProcessManager.cs:275-286
var confirmedOrder = await _orderRepository.FirstOrDefaultAsync(new OrderByCheckoutIdSpec(checkout.CheckoutId));
if (confirmedOrder?.Status != OrderStatus.PendingInventory) { return; }

confirmedOrder.Confirm();

checkout.MoveTo(CheckoutState.OrderConfirmedCleanupPending);
await _repository.UpdateAsync(checkout);
```

Det virker, fordi begge repositories er scoped og deler samme `OrderDbContext`; `UpdateAsync` i
Ardalis' `RepositoryBase` kalder `SaveChangesAsync`, som gemmer **alle** sporede ændringer i én
databasetransaktion. Kommentaren i `CancelAsync` siger det samme (`:151`).

### 2.1.7 Særlige bemærkninger

- **Ingen logging i Process Manageren**: `CheckoutProcessManager` har ingen `ILogger` (konstruktør
  `:33-39`). Tilstandsskift logges ikke; kun consumeren logger "Reply received" (`OrderCheckoutReplyConsumer.cs:87`).
- **Ingen BasicQos/prefetch** i Orders consumer (grep i `src/OrderService.api`: **Ikke fundet i koden**).
- `HandleAwaitingStockReservationAsync` opretter ordren **før** `ReserveStock` sendes (`:496-515`),
  fordi Inventory bruger ordrens `Id` som reservationsnøgle (kommentar `:492-495`).
- Ordrens pris kommer fra **Catalog-replyet**, ikke fra kurven (`:244` → `:499-502`).
- `docs/status.md` nævner en tidligere kø `order.create`; den findes ikke længere i koden (grep:
  **Ikke fundet i koden**).

---

## 2.2 BasketService (`src/BasketService.api`)

### 2.2.1 Ansvar og bounded context

Basket ejer **kurven**: aggregatet `Basket` (`Entities/BasketAggregate/Basket.cs:5`) med `BuyerId`
(`:7`) og en privat liste af `BasketItem` (`:8-9`). Domæneregler: samme vare lægges sammen til én
linje (`Basket.cs:17-26`), antal skal være ≥ 0 (`BasketItem.cs:21`, `:28`, `Guard.Against.OutOfRange`),
og linjer med antal 0 fjernes (`Basket.cs:28-31`). Kurven refererer kun til katalogvarer via et tal
(`CatalogItemId`) – der er ingen foreign key til Catalog (`Migrations/20261022162919_InitialCreate.cs:34`,
kun FK til `Baskets` `:40-45`). Det er præcis det, database-per-service kræver.

I checkout-sagaen er Basket **deltager**: den svarer på `PrepareBasketForCheckout`,
`CompleteBasketCheckout` og `ReleaseBasketCheckout` fra Order. Kurven bærer en pris (`UnitPrice`),
men den sendes **ikke** videre: `BasketPreparedDTO` har kun `CatalogItemId` og `Quantity`
(`Entities/DTOs/BasketPreparedDTO.cs:6-7`). Prisen til ordren kommer fra Catalog – en bevidst
beslutning, fordi prisen i kurven er sat af klienten (`Requests/AddBasketItemRequest.cs:5`) og ikke
kan stoles på.

### 2.2.2 Opstart (`Program.cs`)

| Hvad | Hvor |
|---|---|
| `BasketConnection` → LocalDB `BasketService.api.BasketDb`, `EnableRetryOnFailure()` | `Program.cs:31-35`, `appsettings.json:3` |
| RabbitMQ-forbindelse (singleton, fallback til lokal guest-URI, `ClientProvidedName = "BasketService"`) | `Program.cs:37-49` |
| Pipeline-klasser: registry (singleton), handlers og adaptere (scoped), dispatcher (singleton), processor (scoped) | `Program.cs:58-94` |
| To consumers som hosted services | `Program.cs:87-88` |
| Reply-producer (singleton) | `Program.cs:89` |
| Migration ved opstart (`MigrateAsync`, 10 forsøg uden pause; ingen data-seed) | `Program.cs:102-116`, `Data/BasketContextSeed.cs:7-28` |
| Health checks | **Ikke fundet i koden** (grep `HealthCheck` i `src/BasketService.api`) |
| Autentificering | **Ikke fundet** – kun `app.UseAuthorization()` uden `AddAuthentication` (`Program.cs:127`) |

### 2.2.3 HTTP-endpoints (`Endpoints/BasketEndpoints.cs`, gruppe `/basket`, `:11-12`)

| Metode | Rute | Linjer | Hvad |
|---|---|---|---|
| POST | `/basket/{username}/items` | map `:14-15`, impl `:31-48` | Læg vare i kurv (opretter kurv, hvis køberen ikke har en). Returnerer hele `Basket`-entiteten |
| DELETE | `/basket/{basketId:int}` | `:18-19`, `:50-57` | Slet kurv, 204/404 |
| PUT | `/basket/{basketId:int}/items/quantities` | `:22-23`, `:59-81` | Sæt antal pr. linje-id; 0 fjerner linjen |
| POST | `/basket/transfer` | `:25-26`, `:83-92` | Flyt anonym kurv til indlogget bruger |

Der er **ingen GET** – kurven kan kun læses via beskeden `GetBasketByIdMessage`. Web bruger POST og
PUT som "bro" ved checkout (3.2.2 trin 4).

### 2.2.4 Beskeder ind og ud

| Kø | Type | Beskeder (registreret i `Messaging/Registry/BasketMessageRegistry.cs:10-25`) | Reply |
|---|---|---|---|
| `basket.messages` | Ensrettede **Command Messages** | `AddItemToBasketMessage`, `DeleteBasketMessage`, `SetBasketQuantitiesMessage`, `TransferBasketMessage` | Ingen |
| `basket.requests` | **Request-Reply** | `GetBasketByIdMessage` → `GetBasketByIdReply`; `PrepareBasketForCheckout` → `BasketPrepared` / `BasketPreparationRejected`; `CompleteBasketCheckout` → `BasketCheckoutCompleted`; `ReleaseBasketCheckout` → `BasketCheckoutReleased` | Til `ReplyTo` |

Bemærk: **ingen kode i repoet sender til `basket.messages`** (grep). Køen og dens handlers er en
klar kanal, som Web kunne bruge i stedet for HTTP, men det er ikke gjort.

Kuverten `BasketMessageEnvelope` (`Messaging/Envelopes/BasketMessageEnvelope.cs:10-19`) har de samme
felter som Orders kuvert, men `Payload` er en `string`, læst med `PayloadAsStringConverter`, så både
det gamle format (payload som JSON-tekst) og Orders format (payload som JSON-objekt) virker
(`PayloadAsStringConverter.cs:11-22`, kommentar `BasketMessageEnvelope.cs:6-9`). Reply til en
checkout-request bygges som en hel kuvert med kopieret `checkoutId` og `correlationId` og
`causationId = request.MessageId` (`Messaging/Envelopes/BasketReplyEnvelope.cs:15-39`); gamle
requests uden `CheckoutId` får kun payload (`Processors/BasketMessageProcessor.cs:51-54`).

### 2.2.5 Beskedpipelinen – den vigtigste designidé i Basket (og Catalog)

```text
Consumer → Processor → DeserializerResolver → Registry → Deserializer → Dispatcher → Adapter → Handler → IBasketService
                                                                                                  ↓
                                                                   ReplyProducer ← (ReplyEnvelope) ← Serializer
```

| Klasse | Rolle | EIP-pattern |
|---|---|---|
| `BasketRabbitMqRequestConsumer` (`Messaging/Consumers/BasketRabbitMqRequestConsumer.cs:25-95`) | Modtager, læser kuvert, gemmer `ReplyTo`/`CorrelationId` fra AMQP-properties (`:56-58`), ack/nack | **Event-Driven Consumer**, **Return Address**, **Correlation Identifier** |
| `BasketMessageProcessor` (`Processors/BasketMessageProcessor.cs:37-61`) | Orkestrerer hele request/reply-forløbet | Facade |
| `BasketMessageRegistry` (`Registry/BasketMessageRegistry.cs:27-37`) | Slår `MessageType`-strengen op → CLR-type; ukendt type kaster (`:32-35`) | **Format Indicator** (type-header), alternativ til **Datatype Channel** |
| `BasketMessageDeserializer` | JSON → typed besked | **Messaging Mapper** / **Message Translator** |
| `BasketMessageDispatcher` (`Messaging/BasketMessageDispatcher.cs:34-55`) | Finder den handler, der passer til beskedens type | **Message Dispatcher** |
| `BasketReplyHandlerAdapter<TMessage,TReply>` | Ikke-generisk facade over en generisk handler | GoF Adapter |
| Handlers (`Messaging/Handlers/*.cs`) | Pakker beskedfelter ud og kalder applikationsservicen `IBasketService` | **Service Activator** |
| `BasketRabbitMQReplyProducer` (`Producers/BasketRabbitMQReplyProducer.cs:17-48`) | Publicerer reply til `ReplyTo` | **Request-Reply** (replier) |

**Hvorfor er det smart?** Forretningslogikken (`Services/BasketService.cs`) kender intet til RabbitMQ;
handleren "aktiverer" en almindelig servicemetode, når en besked ankommer – det er definitionen på en
Service Activator. For de ensrettede `basket.messages`-handlers er det endda **samme metode**, som
HTTP-endpointet bruger (fx `AddItemToBasketMessageHandler` → `AddItemToBasket`, også kaldt fra
`Endpoints/BasketEndpoints.cs:41-45`). Checkout-metoderne (`PrepareBasket`, `CompleteBasketCheckout`)
kaldes derimod **kun** fra handlerne, og `basket.messages` bruges ikke af nogen afsender i dag.

**Felter på beskeder og HTTP-bodies** (records i `Messaging/Messages/*.cs`, `Messaging/Replies/*.cs`, `Requests/*.cs`):

| Besked / body | Felter (camelCase på tråden) |
|---|---|
| `PrepareBasketForCheckout` | `basketId`, `buyerId` |
| → `BasketPrepared` | `items: [{ catalogItemId, quantity }]` (ingen pris) |
| → `BasketPreparationRejected` | `reason` |
| `CompleteBasketCheckout` | `basketId`, `buyerId`, `orderId` (`orderId` bruges ikke, `Services/BasketService.cs:130`) |
| → `BasketCheckoutCompleted` | `dto: {}` |
| `ReleaseBasketCheckout` | `basketId`, `buyerId`, `reason` (ignoreres alle) |
| → `BasketCheckoutReleased` | `dto: {}` |
| `GetBasketByIdMessage` → `GetBasketByIdReply` | `basketId` → `basket` (hele entiteten) |
| `AddItemToBasketMessage` (`basket.messages`) | `username`, `catalogItemid`, `price`, `quantity` |
| `DeleteBasketMessage` / `SetBasketQuantitiesMessage` / `TransferBasketMessage` | `basketId` / `basketId`, `quantities` / `anonmousId` (stavefejl), `username` |
| HTTP `AddBasketItemRequest` | `catalogItemId`, `price`, `quantity` |
| HTTP `UpdateBasketQuantitiesRequest` | `quantities: { "<linje-id>": antal }` |
| HTTP `TransferBasketRequest` | `anonymousId`, `username` |

Reply-properties sætter `ContentType`, `Type`, `CorrelationId` og `Persistent`, men ikke `MessageId`
(`Producers/BasketRabbitMQReplyProducer.cs:30-36`).

### 2.2.6 Checkout-handlers

| Besked | Kode | Hvad sker der | Idempotent? |
|---|---|---|---|
| `PrepareBasketForCheckout` | `Handlers/PrepareBasketForCheckoutHandler.cs:18-38` → `Services/BasketService.cs:101-128` | Læser kurven, tjekker ejer og ikke-tom, returnerer linjer. **Ingen lås, ingen skrivning.** Alle exceptions → `BasketPreparationRejected(ex.Message)` | Ja (kun læsning) |
| `CompleteBasketCheckout` | `Handlers/CompleteBasketCheckoutHandler.cs:16-23` → `BasketService.cs:130-150` | Sletter kurven. Findes den ikke → ok (`:135-139`). Forkert køber → exception → **intet reply**, nack | Ja (tilstandsbaseret) |
| `ReleaseBasketCheckout` | `Handlers/ReleaseBasketCheckoutHandler.cs:8-16` | **No-op**: returnerer bare `BasketCheckoutReleased` | Ja (trivielt) |

Vigtig konsekvens: Kommentaren i Order (`src/OrderService.api/Services/CheckoutProcessManager.cs:189`)
siger, at kurven "allerede er låst", når Catalog afviser. Det passer ikke med Basket – `Basket` har
ingen status eller lås-felt (`Entities/BasketAggregate/Basket.cs:7-10`). Kompensationen er derfor
reelt tom. Til gengæld har Order taget et **snapshot** af linjerne ved Prepare (`CheckoutProcessManager.cs:216-217`),
så ændringer i kurven efter Prepare påvirker ikke ordren – men `CompleteBasketCheckout` sletter hele
kurven, også varer lagt i efter Prepare (`BasketService.cs:147`).

### 2.2.7 Database

`BasketContext` (`Data/BasketContext.cs:12-13`) med tabellerne `Baskets` (`id`, `BuyerId nvarchar(max)`)
og `BasketItems` (`id`, `UnitPrice decimal(18,2)`, `Quantity`, `CatalogItemId`, `BasketId` med FK
og cascade delete) (`Migrations/20261022162919_InitialCreate.cs:13-51`). Én migration. Ingen unik
constraint på `BuyerId` og intet concurrency token. Databasen deles ikke – `BasketConnection` findes
kun i Basket. Monolitten har stadig sin **egen** kurv i `CatalogDb` (se 2.6).

### 2.2.8 Særlige bemærkninger

- Ingen tests, ingen Dockerfile, ingen health checks for BasketService (`tests/`: ingen reference til
  `BasketService.api`).
- `basket.requests` og `basket.messages` har ingen DLX → nackede beskeder er tabt (4.7).
- Replies sendes uden publisher confirms og med `mandatory: false`; der står en `//TODO:` lige over
  publish (`Producers/BasketRabbitMQReplyProducer.cs:40`).
- Logging: fejl i request-consumeren logges med `{MessageId}` og `{CorrelationId}`
  (`BasketRabbitMqRequestConsumer.cs:73-74`); `CheckoutId` logges ingen steder.

---

## 2.3 CatalogService (`src/CatalogService.api`)

### 2.3.1 Ansvar og bounded context

Catalog ejer **varekataloget**: varer, mærker og typer (`Data/CatalogContext.cs:12-14`). Servicen har
to roller:

1. **HTTP-API** til admin (CRUD), kopieret næsten 1:1 fra monolittens `PublicApi` – samme ruter og
   DTO'er, så BlazorAdmin ikke kan mærke, om den rammer monolitten eller den nye service (det er
   *hele pointen* i en Strangler Fig: klienten mærker ikke skiftet).
2. **RabbitMQ-responder** i checkout: `GetCatalogItemsByIds` → `CatalogItemsReturned` med navn, pris
   og billede (`Messaging/Handlers/GetCatalogItemsByIdsHandler.cs:16-23`).

Hvad er kopieret fra monolitten? Entities, specifications, repository, mapping, seed og
endpoints er stort set identiske med `src/ApplicationCore`/`src/PublicApi` (subagent-diff, se
arbejdsnoter). Nyt er hele `Messaging/`-mappen og `Services/CatalogService.cs`. Fjernet er
`[Authorize(Roles = Administrators …)]` på skrive-endpoints (monolitten:
`src/PublicApi/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:29-30`), ExceptionMiddleware og CORS.

### 2.3.2 Opstart (`Program.cs`)

| Hvad | Hvor |
|---|---|
| `CatalogConnection` → LocalDB `OrderService.api.CatalogDb` (misvisende navn, men en separat database) | `Program.cs:35-39`, `appsettings.json:3` |
| RabbitMQ-forbindelse. **Bemærk** nøglen staves `RabbitMq:Uri` (lille q) – .NET-konfiguration er case-insensitiv, så det virker | `Program.cs:42-54` |
| Messaging-pipeline (samme opbygning som Basket) | `Program.cs:63-84` |
| Migration + seed af 5 mærker, 4 typer, 12 varer | `Program.cs:92-104`, `Data/CatalogContextSeed.cs` |
| Statiske produktbilleder på `/images` | `Program.cs:120-125` |
| Health checks, auth, CORS | **Ikke fundet i koden** |

**Vigtigste klasser**

| Klasse | Rolle | Pattern |
|---|---|---|
| `Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs` | Lytter på `catalog.requests` (prefetch 1, manuel ack, nack uden requeue), gemmer `ReplyTo`/`CorrelationId` | Event-Driven Consumer, Return Address |
| `Messaging/CatalogMessageProcessor.cs` | Deserialize → dispatch → serialize → kuvert → publish | Facade / Pipes and Filters |
| `Messaging/Registry/CatalogMessageRegistry.cs` | Type-streng → CLR-type | Format Indicator / Messaging Mapper |
| `Messaging/Dispatcher/CatalogMessageDispatcher.cs` + `Handlers/Adapters/CatalogReplyHandlerAdapter.cs` | Vælger handler ud fra type | Message Dispatcher |
| `Messaging/Handlers/GetCatalogItemsByIdsHandler.cs` | Kalder `ICatalogService.GetCatalogItemsById` | Service Activator |
| `Messaging/Envelopes/CatalogReplyEnvelope.cs` | Bygger hel reply-kuvert (kopierer `checkoutId`, `correlationId`; `causationId = request.MessageId`), som Basket | Envelope Wrapper, Correlation Identifier |
| `Messaging/Producers/CatalogRabbitMQReplyProducer.cs` | Sender reply til `ReplyTo` (persistent, uden confirms) | Request-Reply |
| `Services/CatalogService.cs` | `WHERE Id IN (…)` + sammensætning af billed-URL (`UriComposer`) | Content Filter (DTO med 4 felter) |
| `EndPoints/*` | HTTP-CRUD; bruger `IRepository<CatalogItem>` direkte (ikke `ICatalogService`) | – |

### 2.3.3 HTTP-endpoints (alle uden auth)

| Metode | Rute | Fil |
|---|---|---|
| GET | `api/catalog-brands` | `EndPoints/CatalogBrandEndpoints/CatalogBrandListEndpoint.cs:27-33` |
| GET | `api/catalog-types` | `EndPoints/CatalogTypeEndpoints/CatalogTypeListEndpoint.cs:27-33` |
| GET | `api/catalog-items/{catalogItemId}` | `EndPoints/CatalogItemEndpoints/CatalogItemGetByIdEndpoint.cs:25-31` |
| GET | `api/catalog-items?pageSize&pageIndex&…` | `CatalogItemListPagedEndpoint.cs:31-37` (indeholder `await Task.Delay(1000)`, `:42`, arvet fra eShopOnWeb) |
| POST | `api/catalog-items` | `CreateCatalogItemEndpoint.cs:27-33` |
| PUT | `api/catalog-items` | `UpdateCatalogItemEndpoint.cs:25-31` |
| DELETE | `api/catalog-items/{catalogItemId}` | `DeleteCatalogItemEndpoint.cs:18-24` |

### 2.3.4 Beskeder ind og ud

| Kø | Ind | Ud |
|---|---|---|
| `catalog.requests` (`Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:35-41`) | `GetCatalogItemsByIds { catalogItemIds: [int] }` | `CatalogItemsReturned { items: [{catalogItemId, name, price, pictureUri}] }` til `ReplyTo` (`Messaging/Producers/CatalogRabbitMQReplyProducer.cs:40-46`) |

`GetCatalogItemsByIdsHandler` springer **stille** over id'er, der ikke findes, og returnerer altid
`CatalogItemsReturned` (også med tom liste). Det er Order, der opdager den manglende vare
(`src/OrderService.api/Services/CheckoutProcessManager.cs:233-242`). `CatalogLookupRejected` findes
**ikke** i Catalog (grep: **Ikke fundet i koden**), selv om Order kan håndtere den.

`Services/CatalogService.cs` laver `WHERE Id IN (…)` via `CatalogItemsSpecification` og sammensætter
den fulde billed-URL (`UriComposer`), så Order ikke skal kende pladsholderen
`http://catalogbaseurltobereplaced`.

### 2.3.5 Database

Tre tabeller i én migration `Migrations/20261019110559_InitialCreate.cs`: `CatalogBrands` (`Id`
IDENTITY, `Brand`), `CatalogTypes` (`Id`, `Type`) og `CatalogItems` (`Id`, `Name`, `Description`,
`Price decimal(18,2)`, `PictureUri`, `CatalogTypeId`, `CatalogBrandId`) med FK'er til mærke og type
(cascade delete, `:55-66`). `CatalogContext` har kun disse tre `DbSet`'s (`Data/CatalogContext.cs:12-14`)
og ingen konfigurationsklasser (rene EF-konventioner). Seed: 5 mærker, 4 typer, 12 varer
(`Data/CatalogContextSeed.cs`). **Databasen deles ikke** – ingen anden service har
`CatalogConnection` mod `OrderService.api.CatalogDb`. Forskelle fra monolittens skema: `IDENTITY` i stedet for HiLo,
`nvarchar(max)` uden længdegrænser, tabellen hedder `CatalogItems` (monolit: `Catalog`).

**Vigtig konsekvens for eksamen:** Kataloget findes nu **to steder** uden synkronisering. Butikken
(Web) læser stadig `Microsoft.eShopOnWeb.CatalogDb` (`src/Infrastructure/Dependencies.cs:32-33`),
mens admin (via gatewayen med `UseCatalogService = true`) skriver til CatalogServices database. Der
er ingen events (fx `PriceChanged`) fra Catalog. Det er en ærlig "overgangsfase" i en Strangler Fig –
og et godt eksempel på, hvorfor en migrering af *data* er sværere end en migrering af *kode*.

### 2.3.6 Særlige bemærkninger

- Ingen tests, ingen Dockerfile, ingen health checks.
- Skrive-endpoints er åbne (auth fjernet i commit `aa56676` "testing gateway", ifølge subagentens
  git-analyse) – se afsnit 9.
- `DuplicateException` bliver til HTTP 500 i stedet for 409, fordi PublicApis `ExceptionMiddleware`
  ikke er kopieret med.

---

## 2.4 InventoryService (`src/InventoryService.api`) – den nye lagerservice

### 2.4.1 Ansvar og bounded context

Inventory er den service, der **ikke fandtes i eShopOnWeb**. Den ejer to begreber: **lager pr.
katalogvare** (`Entities/InventoryItem.cs`) og **reservationer pr. ordre**
(`Entities/StockReservation.cs`, `Entities/ReservationItem.cs`). README: "Inventory owns stock
quantities and order reservations in its own SQL Server database"
(`src/InventoryService.api/README.md:3`), og den har "no foreign keys into either service's database"
(`README.md:114`). Projektet targeter **`net10.0`** (`InventoryService.api.csproj:3`) – de andre
services er net8.0.

Domænemodellen er rig (private settere, invarianter i metoder):

| Klasse | Invariant / regel | Kode |
|---|---|---|
| `InventoryItem` | `AvailableQuantity = Quantity − ReservedQuantity` (beregnet, ikke gemt) | `InventoryItem.cs:9`; `Repositories/InventoryDbContext.cs:24` |
| | `Reserve(q)`: `q ≤ AvailableQuantity` | `InventoryItem.cs:44-52` |
| | `Release(q)`: `q ≤ ReservedQuantity` | `InventoryItem.cs:54-62` |
| | On-hand kan ikke sættes under reserveret | `InventoryItem.cs:18-26` |
| `StockReservation` | Status: `Reserved`, `Confirmed`, `Released`, `Rejected` | `StockReservation.cs:64-70` |
| | `Confirm()` kun fra `Reserved`/`Confirmed` (idempotent) | `StockReservation.cs:50-56` |
| | `RecordEarlyRelease` = tombstone; `RecordRejection` = gemt afvisning | `StockReservation.cs:35-48` |

Reservation og frigivelse ændrer **ikke** on-hand-mængden – kun `ReservedQuantity`
(`README.md:81`). Der er ingen operation, der trækker solgte varer fra lageret ved levering (uden for
scope ifølge `docs/status.md`: "nedtælling hører til levering").

### 2.4.2 Opstart (`Program.cs`)

| Hvad | Hvor |
|---|---|
| `InventoryConnection` → LocalDB `InventoryDb`; ingen `EnableRetryOnFailure` | `Repositories/RepositoryRegistration.cs:10-13`, `appsettings.json:3` |
| `IConnection` **uden fallback** (`RabbitMQ:Uri!`) – lazy; consumeren starter kun, hvis URI er sat | `Program.cs:17-21`; `Consumers/InventoryCheckoutRequestConsumer.cs:20-21` |
| Migration ved opstart; fejler den, stopper appen (`throw;`) | `Program.cs:29-35` |
| Ingen seed – lager oprettes via `POST /api/inventory` | `README.md:35` |
| Health checks, auth | **Ikke fundet i koden**; README: "accepts … requests directly without credentials" (`README.md:67`) |

### 2.4.3 HTTP-endpoints (`Endpoints/InventoryEndpoints.cs`, gruppe `/api/inventory`, `:13`)

| Metode | Rute | Linjer | Hvad |
|---|---|---|---|
| GET | `/api/inventory/{catalogItemId}` | `:25`, `:41-53` | Læs lager |
| POST | `/api/inventory` | `:26`, `:55-63` | Opret lager (409 hvis findes) |
| PUT | `/api/inventory/{catalogItemId}` | `:27`, `:65-75` | Sæt on-hand |
| POST | `/api/inventory/{catalogItemId}/adjustments` | `:28`, `:77-84` | Justér ± (ikke idempotent) |
| DELETE | `/api/inventory/{catalogItemId}` | `:29`, `:86-91` | Slet, kun hvis 0/0 |
| POST | `/api/inventory/reservations` | `:30-31`, `:93-106` | Reservér (201 ny, 200 identisk gentagelse) |
| GET | `/api/inventory/reservations/{orderId}` | `:32`, `:108-113` | Læs reservation |
| POST | `/api/inventory/reservations/{orderId}/confirm` | `:33`, `:115-117` | Bekræft |
| POST | `/api/inventory/reservations/{orderId}/release` | `:34`, `:119-121` | Frigiv |

Et endpoint-filter oversætter exceptions til HTTP-statuskoder: `InventoryConflictException` → 409,
`KeyNotFoundException` → 404, `ArgumentException` → 400 (`InventoryEndpoints.cs:14-21`). HTTP-stien
kan **ikke** ændre en checkout-reservation (den har `checkoutId = null`, og
`FindReservationForUpdateAsync` kræver match, `Services/StockService.cs:187-192`). BlazorAdmin bruger
GET/POST/PUT/DELETE via gatewayen (`src/BlazorAdmin/Services/InventoryStockService.cs:15-42`).

### 2.4.4 Beskeder ind og ud

Kø `inventory.requests`, replies til `order.checkout.replies` (hardcodet, `Producers/InventoryCheckoutReplyProducer.cs:28`).
Kuvert: egen kopi af `CheckoutMessageEnvelope` (`Messages/CheckoutMessageEnvelope.cs:5-18`).

| Request | Payload | Replies (koder) | Kode |
|---|---|---|---|
| `ReserveStock` | `{ orderId, items: [{catalogItemId, quantity}] }` | `StockReserved` · `StockReservationRejected` (`InvalidReservation`, `InsufficientStock`, `StockNotInitialized`, `ReservationReleased`, `ReservationItemsMismatch`, `CheckoutBindingMismatch`, `ReservationConflict`) | `Services/InventoryCheckoutHandler.cs:42-90` |
| `ConfirmStockReservation` | `{ orderId }` | `StockReservationConfirmed` · `StockConfirmationRejected` | `:92-112` |
| `ReleaseStockReservation` | `{ orderId }` (Orders `reason` ignoreres) | `StockReservationReleased` · `StockReleaseRejected` | `:114-134` |
| `GetStockReservationStatus` | `{ orderId }` | `StockReservationStatusReturned { orderId, checkoutId, status }` (`Absent` hvis ingen) | `:136-144` |

Reply-payloads defineres som private records i handleren (`InventoryCheckoutHandler.cs:153-159`):

| Reply-typer | Felter |
|---|---|
| `StockReserved`, `StockReservationConfirmed`, `StockReservationReleased`, `StockReservationStatusReturned` | `{ orderId, checkoutId, status }` (`ReservationStatusPayload`, `:156`) – status `Reserved`/`Confirmed`/`Released`/`Rejected`/`Absent` |
| `StockReservationRejected`, `StockConfirmationRejected`, `StockReleaseRejected` | `{ orderId, code, reason, status?, shortages?: [{ catalogItemId, requestedQuantity, availableQuantity }] }` (`StockRejectedPayload`, `:157-159`; `StockShortage`, `Services/InventoryConflictException.cs:12`) |

Bemærk: `ReleaseAsync` frigiver også en **bekræftet** reservation – der er kun en vagt mod
`IsReleased` (`Services/StockService.cs:161-162`), ikke mod `Confirmed`. Det er det, der gør, at Order
kan kompensere efter en timeout i `AwaitingStockConfirmation` (3.3.7).

**Vigtigste klasser**

| Klasse | Rolle | Pattern |
|---|---|---|
| `Consumers/InventoryCheckoutRequestConsumer.cs` | Deklarerer DLX/DLQ og `inventory.requests`, prefetch 1, retry 2/5/15 s, ack efter bekræftet reply | Event-Driven Consumer, Retry, Dead Letter Channel (via policy) |
| `Producers/InventoryCheckoutReplyProducer.cs` | Reply til `order.checkout.replies` med confirms, persistent, `mandatory`, 10 s timeout | Guaranteed Delivery |
| `Services/InventoryCheckoutHandler.cs` | Validerer kuvert, vælger handling efter `MessageType`, bygger reply-kuvert | Format Indicator, Correlation Identifier, Message History (`CausationId`) |
| `Services/StockService.cs` | Reservér/bekræft/frigiv i én transaktion, tombstone, optimistisk retry | Idempotent Receiver, Transactional Client (DB-side) |
| `Repositories/InventoryRepository.cs` + `Interfaces/IInventoryTransaction.cs` | EF-adgang; oversætter `DbUpdateConcurrencyException` og unik-nøgle-fejl til `InventoryConcurrencyException` (`:53-61`) | Repository |
| `Repositories/InventoryDbContext.cs` | Tabeller, check constraints, `RowVersion`, unikt filtreret indeks på `CheckoutId` | – |
| `Services/InventoryConflictException.cs`, `Interfaces/InventoryConcurrencyException.cs` | Forretningskonflikt (→ reply/409) vs. "prøv igen" | – |
| `Endpoints/InventoryEndpoints.cs` | HTTP-API + exception-filter | – |
Handleren er **transport-uafhængig** (ingen RabbitMQ-typer, kun `IStockService`), så den kan
unit-testes direkte – og det gør testene (`tests/InventoryService.Tests/InventoryCheckoutHandlerTests.cs`).

### 2.4.5 Transaktioner, concurrency og retry

- **Alle linjer i én transaktion**: `InTransactionAsync` (`Services/StockService.cs:204-223`)
  åbner en DB-transaktion (`ReadCommitted`, `Repositories/InventoryRepository.cs:38`), kører
  handlingen og committer. `ReserveAsync` tjekker først **alle** linjer (`StockService.cs:87-118`) og
  reserverer først, når alle har nok (`:120-124`) – all-or-nothing.
- **Optimistisk concurrency**: `RowVersion` på `InventoryItem` og `StockReservation`
  (`Repositories/InventoryDbContext.cs:23`, `:33`). En stale RowVersion eller et brud på unikt indeks
  (SQL-fejl 2601/2627) oversættes til `InventoryConcurrencyException` (`InventoryRepository.cs:53-61`),
  og `InTransactionAsync` prøver op til **5 gange** straks (`StockService.cs:206-220`).
- **Retry i consumeren**: 2, 5 og 15 sekunder ved tekniske fejl (`Consumers/InventoryCheckoutRequestConsumer.cs:15-16`, `:85-97`),
  og replyet caches, så kun afsendelsen gentages (`:69-74`).
- **Idempotens på forretningsnøgler**: `Reservations` har PK = `OrderId` (`InventoryDbContext.cs:31-32`)
  og unikt filtreret indeks på `CheckoutId` (`:34`). Ingen inbox med `MessageId`.

### 2.4.6 Database

`InventoryDb` med `InventoryItems` (PK `CatalogItemId`, `Quantity`, `ReservedQuantity`, `RowVersion`
+ check constraints, `InventoryDbContext.cs:17-19`), `Reservations` (PK `OrderId`, `CheckoutId`,
`Status`, afvisningsfelter, `RowVersion`) og `ReservationItems` (sammensat nøgle `(OrderId,
CatalogItemId)`, `:48`). Fem migrations fra `InitialCreate` (3. nov.) til
`AddCheckoutReservationLifecycle` (12. nov.) (`Repositories/Migrations/`). Deles ikke.

### 2.4.7 Særlige bemærkninger

- Inventory er den eneste service med **README, unit tests og integrationstests mod rigtig SQL** (se afsnit 8).
- DLX på `inventory.requests` kræver en manuel broker-policy (4.7).
- `MarkReleased()` har ingen guard, så en `Rejected` reservation kan blive `Released`
  (`StockReservation.cs:58-61`) – uden praktisk betydning, da en afvist reservation ingen linjer har.
- Ingen Dockerfile og ingen health checks.

---

## 2.5 API Gateway (`src/ApiGateway`)

### 2.5.1 Ansvar

Gatewayen er **den eneste indgang udefra** og **strangler-facaden**: den sender requests enten til
monolitten eller til de nye services. README: "forwards requests to Web, Catalog, Basket, Order and
Inventory, and retains local PublicApi routes for the monolith fallback. It contains no business
database." (`src/ApiGateway/README.md:3-5`). Teknologi: **YARP 2.3.0** (`Yarp.ReverseProxy`,
`Directory.Packages.props`), **Microsoft.FeatureManagement 4.3.0** og **Polly.Core 8.9.0**.

```csharp
// src/ApiGateway/Program.cs:36-38
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddConfigFilter<ServiceRoutingFilter>();
```

### 2.5.2 Routes (`appsettings.json:23-146`)

| Route | Match | Order | Cluster | Service-tag |
|---|---|---|---|---|
| `api-login` | `POST /api/authenticate` | -10 | `monolith-api` | – |
| `web-login` | `POST /Identity/Account/Login` | -10 | `monolith-web` | – |
| `catalog-items/-brands/-types` | `/api/catalog-*/{**remainder}` | -5 | `catalog-service` | Catalog |
| `order-api` | `/api/orders/{**remainder}` | -5 | `order-service` | Order |
| `inventory-api` | `/api/inventory/{**remainder}` | -5 | `inventory-service` | Inventory |
| `basket-api` | `/api/baskets/{**remainder}` → omskrives til `/basket/…` | -5 | `basket-service` | Basket |
| `public-api` | `/api/{**remainder}` | 0 | `monolith-api` | – |
| `public-api-swagger` | `/swagger/{**remainder}` (kun Development; ellers 404 fra `Program.cs:79-91`) | 0 | `monolith-api` | – |
| `web` | `/{**remainder}` (catch-all) | 100 | `monolith-web` | – |

**Lavere `Order` vinder.** Catch-all-routen med Order 100 er selve Strangler Fig-mekanismen: alt, der
ikke er "skåret ud", går stadig til monolitten. Den eneste path-omskrivning er Basket
(`PathRemovePrefix /api/baskets`, `PathPrefix /basket`, `appsettings.json:118-122`).

### 2.5.3 Feature-flags (strangler-kontakterne)

```csharp
// src/ApiGateway/ServiceRoutingSelection.cs:9-19 (forkortet)
new(ServiceRouteMetadata.Catalog,   "UseCatalogService",   "catalog-service",   "monolith-api"),
new(ServiceRouteMetadata.Basket,    "UseBasketService",    "basket-service",    null),
new(ServiceRouteMetadata.Order,     "UseOrderService",     "order-service",     null),
new(ServiceRouteMetadata.Inventory, "UseInventoryService", "inventory-service", null)
```

- `ServiceRoutingSelection.InitializeAsync` læser flagene **én gang ved opstart** og vælger cluster
  pr. service (`ServiceRoutingSelection.cs:56-99`).
- `ServiceRoutingFilter` (YARP `IProxyConfigFilter`) omskriver `ClusterId` på alle routes med
  `Metadata.Service` (`ServiceRoutingFilter.cs:18-34`).
- Kun Catalog har en fallback (monolittens PublicApi). Er Basket/Order/Inventory slået fra, svarer
  `ServiceToggleMiddleware` 503 "… API is disabled" (`Middleware/ServiceToggleMiddleware.cs:18-37`).
- Base: alle flag `false` (`appsettings.json:3-8`); Production: alle `true` (`appsettings.Production.json:3-8`).

### 2.5.4 Resiliens i gatewayen

| Mekanisme | Hvordan | Kode |
|---|---|---|
| **Circuit Breaker** | Polly, én kreds pr. valgt cluster; åbner ved ≥ 5 kald og ≥ 50 % fejl inden for 30 s, åben i 15 s; derefter én recovery-trial. Fejl = 500/502/503/504, forbindelsesfejl, timeouts. 4xx tæller ikke | `Resilience/GatewayCircuitBreakerRegistry.cs:28-75`, `Resilience/ProxyOutcomeClassifier.cs:7-41`, `appsettings.json:9-14` |
| Åben kreds | 503 `application/problem+json`, `code: "circuit_open"`, `Retry-After` | `Middleware/GatewayCircuitBreakerMiddleware.cs:55-78` |
| **Timeout** | 2 min pr. route; `ProxyTimeoutMiddleware` laver YARPs annullering om til **504** | `appsettings.json:27` m.fl.; `Middleware/ProxyTimeoutMiddleware.cs:21-42` |
| **Rate limiting** | Fixed window pr. klient-IP: `api` 60/min, `login` 10/min → 429 | `Extensions/GatewayRateLimitingExtensions.cs:29-53` |
| Retry | **Ikke fundet** – "Each permitted request is forwarded once" (`docs/adr/0001-gateway-circuit-breaker.md:56`) | – |
| **Bulkhead** | **Ikke fundet** (ingen concurrency limiter pr. cluster). Kredsen pr. cluster isolerer *fejl*, ikke tråde/forbindelser | grep `Bulkhead|Concurrency` i `src/ApiGateway` |
| Warmup | Én GET til hver aktiv backend ved opstart, kun i Azure (`WEBSITE_SITE_NAME` sat) – fordi Free F1-apps går i dvale | `BackendWarmup.cs:13-39`, `Program.cs:48-54` |

ADR'en `docs/adr/0001-gateway-circuit-breaker.md` begrunder valget: "uafhængig kreds pr. valgt
YARP-cluster", tilstand i hukommelsen pr. proces, og hvilke fejl der tæller (`:21-56`).

### 2.5.5 Andet

- **Beskeder: ingen** – gatewayen bruger ikke RabbitMQ. **Database: ingen** ("It contains no business
  database", `README.md:3-5`).
- **Circuit breakeren dækker kun routes med `Metadata.Service`** (Catalog, Basket, Order, Inventory).
  Monolittens routes (`web`, `web-login`, `api-login`, `public-api`, `public-api-swagger`) videresendes
  uden kreds (`Middleware/GatewayCircuitBreakerMiddleware.cs:32-36`); kun Catalogs fallback til
  `monolith-api` er beskyttet, fordi routen er tagget `Catalog`.
- Health: kun shallow `/health/gateway` → `{ status = "Running" }` (`Program.cs:101`).
- Auth/CORS: **Ikke fundet** – gatewayen videresender `Authorization`-headeren uændret
  (`README.md:329-330`). Same-origin i Production: Web og BlazorAdmin peger på gatewayens hostname.
- Andre sikkerhedskontroller: `AllowedHosts` = `localhost` lokalt og kun gatewayens Azure-hostname i
  Production (`appsettings.json:2`, `appsettings.Production.json:2`); forwarded headers stoles kun på
  fra loopback/private netværk i Azure, én hop (`Extensions/GatewayForwardedHeadersExtensions.cs:15-44`);
  HSTS i Production (`Program.cs:74-77`).
- Lokale porte: gatewayens Development-destinationer (Catalog `7101`, Basket `7102`, Order `7103`,
  Inventory `57967`, `appsettings.Development.json`) matcher **ikke** servicenes launch-profiler, så
  services skal startes med `--urls` (`src/ApiGateway/README.md`).

**Vigtigste klasser**

| Klasse | Rolle |
|---|---|
| `Program.cs` | Validering af options, DI, middleware-rækkefølge, `MapReverseProxy` |
| `ServiceRouteMetadata.cs` | Læser `Metadata["Service"]` på en route |
| `ServiceRoutingSelection.cs` | Læser flag én gang ved opstart, vælger cluster pr. service, validerer destinationer |
| `ServiceRoutingFilter.cs` | YARP-configfilter: omskriver `ClusterId` på tagged routes |
| `Middleware/ServiceToggleMiddleware.cs` | 503 "… API is disabled" for slåede-fra services |
| `Middleware/GatewayCircuitBreakerMiddleware.cs` + `Resilience/GatewayCircuitBreakerRegistry.cs` | Polly-kreds pr. cluster, 503 `circuit_open` |
| `Resilience/ProxyOutcomeClassifier.cs`, `ProxyOutcome.cs` | Hvad tæller som backend-fejl |
| `Middleware/ProxyTimeoutMiddleware.cs` | Timeout → 504 |
| `Extensions/GatewayRateLimitingExtensions.cs` | Fixed window pr. IP (429) |
| `Extensions/GatewayForwardedHeadersExtensions.cs` | Rigtig klient-IP/scheme bag Azure-proxy |
| `BackendWarmup.cs` | Vækker backends ved opstart i Azure |
- 93 testmetoder (~300 cases) i `tests/ApiGateway.Tests` (afsnit 8).
- Dockerfile findes (multi-stage, SDK 10 → `aspnet:8.0`, `src/ApiGateway/Dockerfile:1`, `:17`), men
  bruges ikke i Azure.

---

## 2.6 Monolitten (`src/Web`, `src/PublicApi`, `src/BlazorAdmin`, `src/ApplicationCore`, `src/Infrastructure`)

### 2.6.1 Hvad er tilbage, og hvad er flyttet?

| Domæne | Stadig i monolitten | Flyttet / kan køre via service | Kontakt |
|---|---|---|---|
| Identity/login | **Ja**: cookie-auth + ASP.NET Identity, `Microsoft.eShopOnWeb.Identity` (`src/Web/Program.cs:48-61`) | Nej | – |
| Katalogvisning i butikken | **Ja**: `CatalogViewModelService` → `CatalogDb` (`src/Web/Services/CatalogViewModelService.cs:21-23`) | Nej | – |
| Katalog-admin (BlazorAdmin) | Fallback: PublicApi | **CatalogService** via gateway | Gateway `UseCatalogService` |
| Kurv | **Ja**: læg i kurv, vis, antal, transfer (`src/Web/Pages/Basket/Index.cshtml.cs:28-66` → `src/ApplicationCore/Services/BasketService.cs`) | Kopieres til **BasketService** ved checkout (bro) | Web `CheckoutService:UseOrderService` |
| Checkout / opret ordre | Gammel sti: `IOrderService.CreateOrderAsync` → `CatalogDb` (`Checkout.cshtml.cs:84-86`) | **OrderService**-sagaen (`Checkout.cshtml.cs:78-82`) | Web `UseOrderService` |
| "My orders" / detaljer | MediatR-handlers → `CatalogDb` (`src/Web/Features/MyOrders/GetMyOrdersHandler.cs:18-31`) | `OrderApiClient` → OrderService (`src/Web/Controllers/OrderController.cs:41-56`, `:64-86`) | Web `UseOrderService` |
| Lager | (fandtes ikke) | **InventoryService** via BlazorAdmin → gateway (`src/BlazorAdmin/Services/InventoryStockService.cs:15`) | Gateway `UseInventoryService` |

Strangler-kontakten i Web – nøgleslide:

```csharp
// src/Web/Pages/Basket/Checkout.cshtml.cs:78-86
if (_checkoutSettings.UseOrderService)
{
    _logger.LogInformation("Checkout: starting at OrderService for basket {BasketId}", BasketModel.Id);
    return await StartCheckoutAtOrderServiceAsync();
}

_logger.LogInformation("Checkout: using the monolith's own checkout for basket {BasketId} (CheckoutService:UseOrderService is off)", BasketModel.Id);
await _orderService.CreateOrderAsync(BasketModel.Id, new Address("123 Main St.", "Kent", "OH", "United States", "44240"));
await _basketService.DeleteBasketAsync(BasketModel.Id);
```

Der findes altså **to slags kontakter**: Webs egen `CheckoutService:UseOrderService` (standard `false`,
ingen værdi i nogen `appsettings*.json` i `src/Web`) og gatewayens fire `FeatureManagement`-flag.

### 2.6.2 Broerne fra monolitten til de nye services

| Klient | Kalder | BaseAddress (standard) | Timeout | Resiliens |
|---|---|---|---|---|
| `CheckoutApiClient` | `POST api/orders/checkouts`, `GET api/orders/checkouts/{id}` | `CheckoutService:BaseUrl` (`http://localhost:5233/` = OrderService direkte) | 10 s | Ingen |
| `OrderApiClient` | `GET api/orders?buyerId=`, `GET api/orders/{id}` | samme | 10 s | Ingen |
| `BasketApiClient` | `POST basket/{buyerId}/items`, `PUT basket/{id}/items/quantities` | `CheckoutService:BasketBaseUrl` (`http://localhost:62002/` = Basket direkte) | 10 s | Ingen |
| `InventoryStockService` (BlazorAdmin) | `GET/POST/PUT/DELETE {ApiBase}inventory…` | `baseUrls:apiBase` = gatewayen | 100 s (standard) | Ingen |

Registrering: `src/Web/Configuration/ConfigureWebServices.cs:19-43`. Bemærk: `BasketApiClient`s sti
`basket/…` matcher **ikke** gatewayens `/api/baskets/…`-route, så den kan ikke gå via gatewayen uden
ændring (gateway-notes §8.3). Om Web i Azure kalder Order direkte eller via gatewayen, afhænger af
App Settings, som ikke ligger i repoet (**Usikker**).

### 2.6.3 Monolittens database – "før"-billedet

`src/Infrastructure/Data/CatalogContext.cs:14-20` har syv `DbSet`'s: `Baskets`, `CatalogItems`,
`CatalogBrands`, `CatalogTypes`, `Orders`, `OrderItems`, `BasketItems` – **tre domæner i én
DbContext og én database**. `ApplicationCore/Services/OrderService.CreateOrderAsync`
(`src/ApplicationCore/Services/OrderService.cs:30-52`) læser kurv og katalog og skriver ordren i
samme database. Der er ingen database-FK fra kurv/ordre til katalog (kun tal), så koblingen ligger i
*koden* og i den *fælles transaktion* – ikke i skemaet. Det gjorde udtrækket muligt.

### 2.6.4 PublicApi og BlazorAdmin

- PublicApi har JWT-auth (`src/PublicApi/Program.cs:52-68`) og `[Authorize(Roles = Administrators)]`
  på skrive-endpoints. I Production har gatewayens `monolith-api` **ingen destination**
  (`src/ApiGateway/appsettings.Production.json:55-57`), og ingen workflow deployer PublicApi – den
  lever kun som lokal fallback.
- BlazorAdmin (WebAssembly) kalder `{ApiBase}catalog-items…` og `{ApiBase}inventory…`
  (`src/BlazorAdmin/Services/HttpService.cs:22`, `InventoryStockService.cs:15`), dvs. gatewayen.
  Admin-siden "Manage stock" er ny (`src/BlazorAdmin/Pages/CatalogItemPage/ManageStock.razor`).

### 2.6.5 Særlige bemærkninger

- Health checks i Web: `ApiHealthCheck` kalder `{ApiBase}catalog-items` (dyb check gennem gatewayen)
  og `HomePageHealthCheck` henter forsiden (`src/Web/HealthChecks/ApiHealthCheck.cs:19-33`,
  `HomePageHealthCheck.cs:18-34`). Ingen checks for Order, Basket eller RabbitMQ.
- `src/Web/key-768c1632-….xml` er en udløbet Data Protection-nøgle i klartekst, arvet fra
  eShopOnWeb (commit `13fed89`, 2021) og ikke brugt af koden – men den ligger i repoet (afsnit 9).
