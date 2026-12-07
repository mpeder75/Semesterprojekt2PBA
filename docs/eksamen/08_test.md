# 08 · Test

> Grundlag: gennemgang af alle 8 testprojekter (arbejdsnoter `_arbejdsnoter/tests.md`). Tallene er
> **talt i koden** (antal `[Fact]`/`[Theory]`/`[TestMethod]` og `InlineData`-rækker) – testene er ikke
> kørt under gennemgangen, fordi `dotnet test` kræver LocalDB og ville skrive build-output i repoet.

## 8.1 Hvilke tests findes?

| Projekt | Framework / TFM | Type | Metoder (≈ cases) | Hvad dækkes | Køres i CI? |
|---|---|---|---|---|---|
| `tests/OrderService.Tests` | xUnit, net8.0, NSubstitute | **Unit** | 59 (≈ 74) | Checkout-sagaen (alle 9 tilstande og alle 13 reply-typer i 12 case-grene), kompensation, deadline/afstemning, idempotent `StartCheckout`, Order-endpoints, specifications | Ja: `order.yml:28` (kun ved push) og `dotnet.yml:34` |
| `tests/InventoryService.Tests` | xUnit, **net10.0**, NSubstitute | **Unit** | 34 (≈ 54) | `InventoryItem`-invarianter, `StockService` (transaktion, retry maks. 5), `InventoryCheckoutHandler` (validering, correlation) | Ja: `inventory.yml:43`, `dotnet.yml:34` |
| `tests/IntegrationTests/InventoryService` | xUnit, **net10.0**, `WebApplicationFactory` | **Integration** mod **rigtig SQL Server/LocalDB** | 35 (≈ 61) | HTTP-kontrakt, persistens over genstart, idempotens, concurrency (RowVersion, parallelle requests), rollback, migrationer, checkout-handler uden broker, gateway → Inventory | Ja: `inventory.yml:62`, `dotnet.yml:34` |
| `tests/ApiGateway.Tests` | xUnit, net8.0, `WebApplicationFactory`, `FakeTimeProvider` | Primært **in-process integration** (stubbet YARP-transport) + 2 rene unit-klasser | 93 (≈ 300) | Strangler-routing for alle 16 flag-kombinationer, circuit breaker (open, half-open, isolation), timeout (504), rate limiting, forwarded headers, startup-validering, Swagger-politik | Ja: `gateway.yml:55`, `dotnet.yml:34` |
| `tests/UnitTests` | xUnit, net8.0 | **Unit** | ≈ 59–60 (≈ 71), heraf 23 nye | Arvet monolit-logik + **nye** tests af `CheckoutApiClient`, `BasketApiClient`, `OrderApiClient` med egne `HttpMessageHandler`-fakes | Ja: `dotnet.yml:34` |
| `tests/FunctionalTests` | xUnit, net8.0, EF InMemory | **Funktionel/E2E** inden for monolitten | 12 aktive | Forside, login, kurv, monolittens gamle checkout, "my orders"-redirect | Ja: `dotnet.yml:34` |
| `tests/IntegrationTests` (rod) | xUnit, net8.0, EF InMemory | "Integration" mod InMemory | 3 | Monolittens repository på delt `CatalogContext` | Ja: `dotnet.yml:34` |
| `tests/PublicApiIntegrationTests` | **MSTest**, net8.0 | In-process integration | 10 (≈ 15) | Monolittens PublicApi: auth, katalog-CRUD | Ja: `dotnet.yml:34` |
| **BasketService.api** | – | – | **0** | **Ikke fundet i koden** | `basket.yml` har intet test-trin |
| **CatalogService.api** | – | – | **0** | **Ikke fundet i koden** | `catalog.yml` har intet test-trin |
| **I alt** | | | **≈ 306 metoder / ≈ 590 cases** | | |

## 8.2 De vigtigste tests – hvad de viser

### 8.2.1 Sagaen (OrderService.Tests)

`tests/OrderService.Tests/Services/CheckoutProcessManagerTests.cs` er projektets vigtigste testfil
(36 metoder, 44 cases). Opsætningen:

- `IRepository<CheckoutProcess>`, `IRepository<Order>` og `ICheckoutRequestProducer` er NSubstitute-fakes (`:22-24`).
- Order-repositoriet er en **stub med hukommelse**: den oprettede ordre fanges og får id 7 (`:35-39`).
- Produceren er en **spy**: `_producer.ReceivedCalls()` oversættes til `record Sent(Queue, MessageType, CheckoutId, CorrelationId, Payload)` (`:45-55`), så testen kan asserte på **rækkefølgen af sendte beskeder**.
- Replies bygges som rigtige `CheckoutMessageEnvelope`-objekter med camelCase-payload (`:116-125`) og bruger automatisk `checkout.ExpectedCorrelationId` (`:113-114`).

Eksempler:

| Test | Linje | Viser |
|---|---|---|
| `Reply_WithWrongCorrelationId_IsIgnored` | `:205` | Correlation Identifier beskytter mod forkerte replies |
| `CatalogReply_MissingAnItem_FailsAndReleasesTheBasket` | `:314` | Kompensation: ReleasingBasket → Failed, ingen ordre oprettet |
| `StockReservationRejectedReply_RejectsOrderAndReleasesOnlyTheBasket` | `:428` | Kun kurven frigives, ikke lageret |
| `Cancel_WhileWaitingForInventory_RejectsOrderAndReleasesStockThenBasket` | `:543` | Deadline-kompensation i rigtig rækkefølge |
| `Cancel_LateReplyFromBeforeTheCancellation_IsIgnored` | `:568` | Et sent reply efter timeout ignoreres (race) |
| `FailureTrack_ReleasesStockThenBasketInThatOrderAndEndsInFailed` | `:635` | Hele fejlsporet: `ReserveStock`, `ConfirmStockReservation`, `ReleaseStockReservation`, `ReleaseBasketCheckout` – aldrig `CompleteBasketCheckout` |
| `LostReleaseReply_ContinuesWhenStatusConfirmsTheRelease` | `:678` | Afstemning via `GetStockReservationStatus`; tiden styres ved at sende "nu" som parameter (`:684-686`) |
| `HappyPath_FromCatalogReplyToCompleted_ThroughRealMessages` | `:759` | Hele happy path med envelope-objekter (ikke RabbitMQ) |

Ikke dækket: `AdvanceOrderAsync` i `AwaitingStockConfirmation` (gensend), `RecoveryStatus.Retrying`, og
`CheckoutDeadlineWorker` selv (grep i tests: ingen træf).

### 8.2.2 Inventory mod rigtig database

`tests/IntegrationTests/InventoryService/InventoryApiFactory.cs` starter den rigtige Inventory i
processen med en unik database `InventoryTests_{Guid}` på LocalDB (`:20`, `:25-27`, `:40`) og dropper
den bagefter (`:60-78`). **RabbitMQ-consumeren fjernes bevidst** fra DI (`:43-49`, kommentar: "These
tests use isolated SQL databases and call the handler directly").

- `InventoryConcurrencyTests.StaleStockUpdateOrDelete_IsRejectedWithoutLosingCommittedStock` (`:57`):
  to scopes læser samme række, den første committer, den anden får `InventoryConcurrencyException` –
  **optimistisk concurrency med RowVersion** bevist mod SQL Server.
- `InventoryReservationTests.ConcurrentOrders_CannotReserveTheSameLastUnit` (`:119`): to ordrer om
  sidste enhed – én 201, én 409.
- `InventoryReservationTests.DatabaseWriteFailure_RollsBackTheEntireReservationAndAllowsRetry` (`:258`):
  fremtvinger en DB-fejl midt i en multi-linje-reservation og viser fuld rollback.
- `InventoryCheckoutMessagingTests` (`:17-109`): bygger en kuvert som **camelCase-JSON** (`:125-129`),
  deserialiserer til Inventorys `CheckoutMessageEnvelope` og kalder handleren direkte; asserter
  `CheckoutId`, `CorrelationId`, `CausationId == request.MessageId` (`:134-137`).
- `InventoryGatewayIntegrationTests.Gateway_ForwardsStockAndReservationRequestsWithoutCredentials`
  (`:26`): starter **gatewayen og Inventory** i samme test (YARP-transport koblet direkte til Inventorys
  TestServer, `:112-121`) – projektets eneste test, der krydser en servicegrænse.

### 8.2.3 Gatewayen

- `tests/ApiGateway.Tests/ServiceRoutingTests.cs:12-54`: alle 16 kombinationer af de fire flag –
  Strangler Fig i én test.
- `InventoryGatewayTests.cs:84-137`: Inventory fejler, kredsen åbner (503 `circuit_open`), de andre
  services påvirkes ikke (isolation), og efter `clock.Advance(…)` på en `FakeTimeProvider` lukker
  kredsen igen.
- `GatewayCircuitBreakerRegistryTests.cs` og `ProxyOutcomeClassifierTests.cs`: rene unit tests af
  Polly-registret og fejlklassifikationen.

### 8.2.4 Web-broerne

`tests/UnitTests/Web/Services/*ApiClientTests.cs` bruger egne `HttpMessageHandler`-fakes. Fx er
`FakeBasketService` (`BasketApiClientTests.cs:118-207`) en lille **stateful** fake, der opfører sig som
BasketService, så `RepeatingTheSameCall_DoesNotDoubleTheQuantities` (`:50`) kan bevise, at broen er
idempotent. `CheckoutApiClientTests.Start_SendsPostWithIdempotencyKeyAndJsonBody` (`:23`) tjekker
headeren `Idempotency-Key` og camelCase-felterne.

## 8.3 Hvor ligger projektet i forhold til testpyramiden?

```mermaid
flowchart TB
    E2E["E2E på tværs af services: 0<br/>(FunctionalTests = kun monolitten, 12)"]
    INT["Integration (in-process): ≈ 380 cases<br/>Gateway ≈ 300 · Inventory+SQL ≈ 61 · PublicApi 15 · InMemory 3"]
    UNIT["Unit: ≈ 200 cases<br/>Order ≈ 74 · Inventory ≈ 54 · UnitTests ≈ 71"]
    E2E --- INT --- UNIT
```

Formen er **ikke en klassisk pyramide** men nærmere en "diamant": midten (in-process integration) er
størst, fordi gatewayens tests kører en rigtig host med `WebApplicationFactory`. Toppen for det
distribuerede system mangler helt. Det er forsvarligt for gatewayen (dens adfærd *er* HTTP-pipelinen),
men for messaging betyder det, at **RabbitMQ-laget er utestet**.

## 8.4 Hvad mangler – og hvad er vigtigst at tilføje?

| Prioritet | Mangel | Hvad jeg ville tilføje | Hvorfor |
|---|---|---|---|
| 1 | Ingen **contract tests** mellem services (fire separate kuvert- og payload-klasser) | En test pr. beskedpar, der serialiserer afsenderens klasse og deserialiserer med modtagerens (eller Pact med message pacts) | En stavefejl i et feltnavn giver i dag et tomt felt uden fejl – den fejl har gruppen haft (`docs/status.md`: "Payload er string … → JsonException/nack") |
| 2 | Ingen test af **consumers/producers** og ingen rigtig **RabbitMQ** | Integrationstest med Testcontainers (RabbitMQ) af `OrderCheckoutReplyConsumer` og `CheckoutRequestProducer`: ack/nack, DLQ, publisher confirms | Topologi og fejlhåndtering (afsnit 4) er kun verificeret ved manuel test |
| 3 | Ingen **E2E-checkout** på tværs af services | Én test, der starter Order, Basket, Catalog og Inventory in-process mod én broker og kører happy path + en kompensation | Viser, at sagaen virker som helhed |
| 4 | **Basket og Catalog: 0 tests** | Unit tests af handlers (Prepare/Complete/Release, GetCatalogItemsByIds) og dispatcher | Ingen sikkerhedsnet for to services |
| 5 | **OrderService** uden DB-integration | `WebApplicationFactory` + SQL (som Inventory) for unikt indeks på `CheckoutId`, `RowVersion` og `Idempotency-Key` over HTTP | De kendte svagheder (samtidige requests med samme nøgle) er utestede |
| 6 | `CheckoutDeadlineWorker` utestet; `DateTimeOffset.UtcNow` direkte i koden | Injicér `TimeProvider` (som gatewayen gør) og test workeren | Timeouts er kernen i sagaens robusthed |

## 8.5 Teststrategi i messaging-systemer (til eksamensspørgsmål 3B)

Projektet viser i praksis tre niveauer:

1. **Logik uden transport** – handlers og Process Manager testes med fakes; transporten er skåret
   væk (Order: mocket producer; Inventory: handleren kaldes direkte). Hurtigt og deterministisk.
2. **Beskedformat (delvist)** – Inventory-testen serialiserer en camelCase-kuvert og læser den med
   Inventorys egen klasse (`InventoryCheckoutMessagingTests.cs:121-139`). Det er en *implicit* kontrakt:
   feltnavnene er hardcodet i testen, ikke delt med Order.
3. **Transport og topologi** – mangler (ingen broker i tests).

Det er den rigtige rækkefølge (billigst først), men de to øverste niveauer for messaging – contract
tests og broker-integrationstests – er de vigtigste at tilføje.
