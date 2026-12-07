# Faktanoter: testprojekter i Semesterprojekt2PBA

Alle stier er relative til repo-roden. Optællingerne er lavet med grep (`[Fact`, `[Theory`, `[InlineData`, `[TestMethod`, `[DataRow`) og kontrolleret ved læsning. "Metoder" betyder testmetoder. "Cases" betyder Facts plus én pr. InlineData/DataRow/MemberData-række (ca.-tal). Intet er kørt: der er hverken kørt `dotnet test` eller `dotnet build`.

---

## 0. Fælles opsætning (gælder flere projekter)

- **Central pakkestyring:** `Directory.Packages.props:3` `<ManagePackageVersionsCentrally>true`, og `Directory.Packages.props:4` sætter `<TargetFramework>net8.0</TargetFramework>` for alle projekter, der ikke selv sætter et. Derfor har UnitTests, IntegrationTests, FunctionalTests og PublicApiIntegrationTests ingen TargetFramework i deres egen csproj, men de bygger til net8.0.
- **Versioner af testpakker:** `Directory.Packages.props:51` NSubstitute 5.1.0, `:66` Microsoft.Extensions.TimeProvider.Testing 8.10.0, `:67` Mvc.Testing = `$(AspNetVersion)` (8.0.2, se `:5`), `:68` Microsoft.NET.Test.Sdk 17.9.0, `:69` xunit 2.7.0, `:78-79` MSTest 3.2.2, `:80` coverlet.collector 6.0.2, `:43` EF InMemory 8.0.2.
- **global.json:** `global.json:3` `"version": "10.0.100"` med `rollForward: latestFeature`. Det modsiger CLAUDE.md, som siger, at global.json låser til 8.0. Grunden er sikkert, at InventoryService er net10.0 (`src/InventoryService.api/InventoryService.api.csproj:3`). De andre services er net8.0 (`src/ApiGateway/ApiGateway.csproj:4`, `src/OrderService.api/OrderService.api.csproj:4`, `src/BasketService.api/...csproj:4`, `src/CatalogService.api/...csproj:4`).
- **Ikke fundet i koden:** Sqlite, Testcontainers, Docker eller RabbitMQ i noget testprojekt. Der er intet hit på `rabbit|IConnection|IChannel|BasicPublish|BasicConsume|Testcontainers|ConnectionFactory` i `tests/**/*.cs|*.csproj`.
- **Testprojekter for BasketService.api og CatalogService.api:** Ikke fundet i koden. Der er intet hit på `BasketService.api` eller `CatalogService.api` under `tests/`.
- **Alder (git log, første commit der tilføjer mappen):**
  - Arvet fra eShopOnWeb: `tests/UnitTests/ApplicationCore/Entities` og `tests/IntegrationTests/Repositories` (2017-10-20), `tests/FunctionalTests/Web` (2017-05-01), `tests/PublicApiIntegrationTests` (2022-01-21).
  - Skrevet af gruppen: `tests/OrderService.Tests` (2026-10-21), `tests/ApiGateway.Tests` (2026-10-27), `tests/InventoryService.Tests` og `tests/IntegrationTests/InventoryService` (2026-11-04), `tests/UnitTests/Infrastructure` (2026-11-09), `tests/UnitTests/Web/Services` (2026-11-10).

---

## 1. ApiGateway.Tests

### csproj (`tests/ApiGateway.Tests/ApiGateway.Tests.csproj`)
- Testframework: **xUnit** (`:14` xunit, `:15` xunit.runner.visualstudio, `:21` global `<Using Include="Xunit" />`).
- TargetFramework: `net8.0` (`:4`).
- Pakker: `Microsoft.AspNetCore.Mvc.Testing` (`:13`, WebApplicationFactory) og `Microsoft.Extensions.TimeProvider.Testing` (`:17`, FakeTimeProvider). Ingen NSubstitute og ingen EF.
- Projektreference: `../../src/ApiGateway/ApiGateway.csproj` (`:25`), altså YARP-gatewayen.
- `tests/ApiGateway.Tests/AssemblyInfo.cs:5` `[assembly: CollectionBehavior(DisableTestParallelization = true)]`. Kommentaren i `:1-4` forklarer, at parallelle hosts gav flaky `ObjectDisposedException` på CI.

### Testinfrastruktur: `tests/ApiGateway.Tests/Support/GatewayFactory.cs`
- `:48` `internal sealed class GatewayFactory : WebApplicationFactory<global::Program>`. Gatewayen startes in-process i TestServer.
- Feature flags styres via in-memory-konfiguration, `FeatureManagement:UseCatalogService/UseBasketService/UseOrderService/UseInventoryService`.
- **Backends fakes:** `:116-118` fjerner YARP's `IForwarderHttpClientFactory` og indsætter `StubClientFactory`. `StubHandler` (`:192`) optager hver videresendt request som `ForwardedRequest` (cluster, metode, path, query, body, Authorization, Host, X-Forwarded-*) og svarer 200 med requesten som JSON, eller kalder en test-defineret `Backend`-delegate.
- **Tid fakes:** `:111-114` erstatter `TimeProvider` med en indsprøjtet (FakeTimeProvider) når `GatewayOptions.TimeProvider` er sat.
- Warmup-backend fakes via `WarmupHandler` (`:185`). Klientens IP sættes via `PeerAddressStartupFilter` (`:151`).

### Testfiler (metoder: Fact/Theory; InlineData)

| Fil | Fact | Theory | InlineData | Hvad testes |
|---|---|---|---|---|
| BackendWarmupTests.cs | 2 | 0 | 0 | `BackendWarmup` hosted service: `Azure_startup_warms_only_routed_backends_without_waiting_for_them` (`:13`), `Local_startup_skips_backend_warmup` (`:76`) |
| CircuitBreakerConfigurationTests.cs | 0 | 2 | 11 | Validering af CircuitBreaker-options: `Invalid_settings_stop_startup_with_a_clear_error` (`:22`), `Valid_boundary_settings_start_and_bind_correctly` (`:46`) |
| CircuitBreakerFailurePolicyTests.cs | 4 | 3 | 11 | Hvad tæller som backend-fejl: 4xx åbner ikke (`:18`), udvalgte 5xx åbner (`:49`), connection failure åbner (`:79`), gateway-timeout åbner (`:102`), klient-cancel åbner ikke (`:143`), rate-limit-afvisning påvirker ikke (`:229`), slåede-fra services åbner ikke (`:278`) |
| CircuitBreakerHttpTests.cs | 0 | 4 | 13 | End-to-end gennem gatewayens HTTP-pipeline: `Repeated_backend_failures_open_the_circuit_and_stop_forwarding` (`:18`), `Catalog_routes_share_a_circuit_and_the_outage_stays_isolated` (`:74`), `Failed_posts_are_forwarded_once_without_retries_or_fallback` (`:135`), `Http_requests_use_the_selected_backend_circuit` (`:186`) |
| CircuitBreakerRecoveryTests.cs | 1 | 2 | 4 | Half-open med FakeTimeProvider: `Recovery_trial_closes_or_reopens_the_circuit` (`:13`), `Only_one_recovery_trial_is_forwarded_while_half_open` (`:64`), `Canceled_recovery_trial_does_not_restore_normal_forwarding` (`:159`) |
| ConfigurationTests.cs | 3 | 1 | 4 | Læser de rigtige `appsettings*.json` fra gateway-projektet (`:75-80`, `AddJsonFile("appsettings.json")`) og tjekker, at Development har loopback-backends, at Production har https-backends, og at alle ruter har metadata/rate-policy/timeout |
| ForwardedHeadersTests.cs | 1 | 4 | 15 | Trusted proxies / X-Forwarded-For/Proto, at anti-spoofing virker, og at kun nærmeste hop forbruges |
| GatewayCircuitBreakerRegistryTests.cs | 9 | 1 | 3 | **Ren unit test** af `GatewayCircuitBreakerRegistry` (Polly), uden host: pipeline-genbrug (`:15`), samtidig første adgang (`:25`), åbent kredsløb springer callback over (`:37`), isolation pr. cluster (`:57`), minimum throughput og failure ratio, sampling-vindue med `FakeTimeProvider` (`:172-197`) |
| InventoryGatewayTests.cs | 2 | 3 | 13 | Inventory-ruter: HTTP-kontrakten bevares for 8 operationer (`:13-42`), Production kræver inventory-adresse (`:45`), korrekt host (`:63`), outage isoleres og recovery med FakeTimeProvider (`:87-137`), 400/404/409 åbner ikke kredsløbet (`:143`) |
| ProductionPolicyTests.cs | 1 | 5 | 15 | AllowedHosts, HSTS, 503 for utilgængeligt legacy-API, forwarded host |
| ProxyOutcomeClassifierTests.cs | 1 | 5 | 33 | **Ren unit test** af `ProxyOutcomeClassifier.Classify(statusCode, ForwarderError, clientAborted)` (`:21-22`) |
| ServiceRoutingTests.cs | 1 | 8 | 53 (+16 MemberData) | Strangler-routing: `Every_service_follows_its_own_flag` (`:23`) over alle 16 flag-kombinationer (`:12-19`). Catalog falder tilbage til `monolith-api` (`:34-35`), og Basket mappes `/api/baskets` til `/basket` (`:39`, `:69`). Disabled services giver problem details (`:95`), og health besvares lokalt (`:229`) |
| StartupValidationTests.cs | 7 | 2 | 12 | Fejl ved opstart: aktiveret service uden destination (`:15`), ugyldige adresser, Catalog off kræver legacy fallback (`:76`), ukendt service-metadata (`:101`) |
| SwaggerPolicyTests.cs | 0 | 5 | 8 (+24 MemberData) | Swagger blokeres uden for Development (`:9-28` MemberData: 6 stier × 3 miljøer) |
| TimeoutTests.cs | 3 | 7 | 20 | Rute-timeout giver 504 og annullerer downstream (`:28-62`, ægte `Task.Delay(Timeout.InfiniteTimeSpan, token)` og 200 ms timeout, `:37`, `:43`). Backend-fejl bevares, connection failure giver 502, klient-cancel relabeles ikke |
| TrafficControlTests.cs | 4 | 2 | 6 | Rate limiting: delt API-kvote på tværs af ruter (`:9-23`, 429), kvote pr. forwarded klient-IP, separat login-budget, ikke-positive limits stopper opstart |

- **Total:** 39 Fact + 54 Theory = **93 metoder**, ca. **300 cases** (39 + 221 InlineData + 40 MemberData).
- **Fakes:** egne fakes (StubHandler via IForwarderHttpClientFactory, WarmupHandler, FakeTimeProvider). Ingen NSubstitute. Ingen rigtige backends.
- **Klassifikation:**
  - Hovedsagelig in-process integration/komponent-tests: gatewayens fulde ASP.NET-pipeline (YARP, rate limiter, circuit breaker, timeouts) kører i TestServer via WebApplicationFactory, og kun netværkskaldet til backend er stubbet.
  - `GatewayCircuitBreakerRegistryTests` og `ProxyOutcomeClassifierTests` er rene unit tests.
  - `ConfigurationTests` er konfigurations-tests mod de rigtige JSON-filer.
- RabbitMQ: ikke relevant for gatewayen (ingen messaging).

---

## 2. FunctionalTests (arvet monolit-test)

### csproj (`tests/FunctionalTests/FunctionalTests.csproj`)
- **xUnit** (`:19-20`). TargetFramework net8.0 via `Directory.Packages.props:4`.
- Pakker: `Microsoft.AspNetCore.Mvc.Testing` (`:17`), `Microsoft.EntityFrameworkCore.InMemory` (`:21`).
- Referencer: `src/ApplicationCore` (`:26`), `src/PublicApi` (`:27`), `src/Web` (`:28`), altså monolitten.

### Fixtures
- `tests/FunctionalTests/Web/WebTestFixture.cs:15` `TestApplication : WebApplicationFactory<IBasketViewModelService>` (Web-monolitten). `:26-34` fjerner `DbContextOptions<CatalogContext>` og `<AppIdentityDbContext>`, og `:39-40` / `:47-48` erstatter dem med `UseInMemoryDatabase("InMemoryDbForTesting")` og `UseInMemoryDatabase("Identity")`. Miljø: `"Development"` (`:17`).
- `tests/FunctionalTests/PublicApi/ApiTestFixture.cs:12` `TestApiApplication : WebApplicationFactory<AuthenticateEndpoint>` med in-memory DB (`:26-27`, `:34-35`). Den bruges ikke aktivt, se næste punkt.

### Testfiler
| Fil | Tests | Hvad |
|---|---|---|
| `PublicApi/AuthEndpoints/AuthenticateEndpoint.cs` | **0** | Hele filen er udkommenteret (`:1-43`, fx `//[Collection("Sequential")]` `:12`). grep tæller `[Theory` på `:24`, men den er kommenteret ud |
| `Web/Controllers/AccountControllerSignIn.cs` | 5 Fact | Login-side GET (`:22`), regex for antiforgery-token (`:32`, ren unit test inde i functional-projektet, se TODO `:34`), token i formular (`:46`), login-POST redirecter til `/` (`:57`), opdater telefonnummer (`:77`) |
| `Web/Controllers/CatalogControllerIndex.cs` | 1 Fact | Forsiden viser ".NET Bot Black Sweatshirt" (`:18-27`) |
| `Web/Controllers/OrderControllerIndex.cs` | 1 Fact | `/order/my-orders` redirecter anonym bruger til login (`:23-30`) |
| `Web/Pages/Basket/BasketPageCheckout.cs` | 1 Fact | Checkout uden login redirecter til login (`:20-49`) |
| `Web/Pages/Basket/CheckoutTest.cs` | 1 Fact | `SucessfullyPay` (`:20`): læg i kurv, login, POST `/basket/checkout`, forvent `/Basket/Success` og "Thanks for your Order!" (`:65-66`) |
| `Web/Pages/Basket/IndexTest.cs` | 2 Fact | Opdater antal til 49 og tjek total 416.50 (`:21-58`). Antal 0 giver "Basket is empty" (`:61-97`) |
| `Web/Pages/HomePageOnGet.cs` | 1 Fact | Dublet af CatalogControllerIndex (samme assert `:25`) |

- **Total:** 12 aktive Facts.
- Alle klasser er `[Collection("Sequential")]` med `IClassFixture<TestApplication>`.
- **Fakes:** ingen mocks. Rigtig Web-app med EF InMemory i stedet for SQL Server. HTML parses med regex (`Web/WebPageHelpers.cs:11`, `:17`).
- **Klassifikation:** functional/end-to-end *inden for monolitten*: hele Razor/MVC-pipelinen, Identity, antiforgery og cookies køres in-process. Det er ikke end-to-end på tværs af microservices.
- **Hvilken checkout testes?** Monolittens egen. `src/Web/Configuration/CheckoutServiceSettings.cs:14` `public bool UseOrderService { get; set; }` har ingen initializer (default false), og ingen `UseOrderService` blev fundet i `src/Web/appsettings*.json`. `src/Web/Pages/Basket/Checkout.cshtml.cs:78` forgrener på `_checkoutSettings.UseOrderService`, og `:84` logger "using the monolith's own checkout". `CheckoutTest.SucessfullyPay` dækker altså **ikke** den nye OrderService/RabbitMQ-checkout.

---

## 3. IntegrationTests (arvet monolit-projekt)

### csproj (`tests/IntegrationTests/IntegrationTests.csproj`)
- **xUnit** (`:17-18`). net8.0 via Directory.Packages.props.
- Pakker: EF InMemory (`:9`), Mvc.Testing (`:10`, bruges ikke i de tre filer), NSubstitute (`:12`, bruges ikke i de tre filer).
- Referencer: `src/Infrastructure` (`:25`) og `tests/UnitTests` (`:26`, for builders).
- `:30` `<Compile Remove="InventoryService/**/*.cs" />`. Undermappen InventoryService er et **separat** projekt og kompileres ikke her.

### Testfiler
| Fil | Tests | Hvad |
|---|---|---|
| `Repositories/BasketRepositoryTests/SetQuantities.cs` | 1 Fact | `RemoveEmptyQuantities` (`:29`): `BasketService.SetQuantities` med `EfRepository<Basket>` på InMemory (`:21-25`) |
| `Repositories/OrderRepositoryTests/GetById.cs` | 1 Fact | `GetsExistingOrder` (`:29`): `EfRepository<Order>.GetByIdAsync` |
| `Repositories/OrderRepositoryTests/GetByIdWithItemsAsync.cs` | 1 Fact | `GetOrderAndItemsByOrderIdWhenMultipleOrdersPresent` (`:29`) med `OrderWithItemsByIdSpec` |

- **Klassifikation:** "integration" mod EF Core InMemory (`UseInMemoryDatabase("TestCatalog")`). Det er ikke en rigtig relationel DB, så FK, transaktioner og SQL-oversættelse testes ikke. Kommentaren i `GetById.cs:40` siger selv: "Using InMemoryDatabase OrderItems is available. Will be null if using SQL DB."
- Tester monolittens delte `CatalogContext`, hvor Basket og Order ligger i samme DbContext (`SetQuantities.cs:24`, `GetById.cs:24`).

---

## 4. IntegrationTests/InventoryService (separat csproj)

### csproj (`tests/IntegrationTests/InventoryService/InventoryService.IntegrationTests.csproj`)
- **xUnit** (`:10-11`). TargetFramework **net10.0** (`:3`).
- Pakker: `Microsoft.AspNetCore.Mvc.Testing` med `VersionOverride="10.0.12"` (`:8`). Ingen NSubstitute og ingen EF InMemory.
- Referencer: `src/InventoryService.api` (`:14`) og `src/ApiGateway` med `Aliases="GatewayApi"` (`:15`). Aliasset skyldes, at begge projekter har en `Program`-klasse.

### Hvordan startes Inventory? (`InventoryApiFactory.cs`)
- `:18` `InventoryApiFactory : WebApplicationFactory<Program>, IAsyncLifetime`, så den rigtige InventoryService kører in-process.
- **Rigtig SQL Server:** `:20` unikt DB-navn `InventoryTests_{Guid}`. `:25-27` connection string fra env `INVENTORY_TEST_SQL` eller default `Server=(localdb)\MSSQLLocalDB;...`. `:40` injiceres som `ConnectionStrings:InventoryConnection`.
- Schema oprettes af appens egen migration ved opstart: `src/InventoryService.api/Program.cs:29` `await app.Services.MigrateInventoryDatabaseAsync();`.
- `:52-58` `InitializeAsync` åbner forbindelse til master, så suiten "fail clearly" i stedet for at blive sprunget over.
- `:60-78` `DisposeAsync` dropper databasen (`SET SINGLE_USER ... DROP DATABASE`).
- **RabbitMQ-consumeren fjernes:** `:43-49` fjerner `IHostedService` af typen `InventoryCheckoutRequestConsumer`, med kommentaren `:45` "These tests use isolated SQL databases and call the handler directly." Der er altså **ingen RabbitMQ** i testen.

### Testfiler
**InventoryApiTests.cs** (6 Fact, 4 Theory, 15 InlineData). HTTP-kontrakt for lager:
`InitializeReadAndUpdateStock_UsesTheHttpContract` (`:27`), `SetQuantity_AcceptsNonNegativeIntegerLimits` (`:46`), `GetUninitializedStock_ReturnsNotFound` (`:57`), `InvalidProductId_ReturnsBadRequest` (`:67`), `InvalidBody_ReturnsBadRequestAndDoesNotInitializeStock` (`:86`), `InvalidUpdate_PreservesTheStoredQuantity` (`:97`), `RepeatingPut_UpdatesOneStockRecord` (`:109`), `StockSurvivesApplicationRestart` (`:120`, ny host via `_factory.WithWebHostBuilder(_ => { })` `:125`), `ConcurrentCreation_CreatesOneRecordAndRejectsDuplicates` (`:132`, 8 parallelle POST via `Task.WhenAll` `:134-135`), `DatabaseConstraints_RejectInvalidStock` (`:146`, rå SQL INSERT forventer `SqlException.Number == 547`, CHECK-constraint `:152-158`).

**InventoryReservationTests.cs** (11 Fact, 5 Theory, 19 InlineData). Reservationer over HTTP:
`ReserveAndRelease_ArePersistentAndIdempotent` (`:54`), `ReusingOrderWithDifferentItems_ReturnsConflictWithoutChangingStock` (`:90`), `FailedMultiItemReservation_ChangesNothing` (`:103`), `ConcurrentOrders_CannotReserveTheSameLastUnit` (`:119`), `ConcurrentDuplicateReservationAndRelease_ApplyOnce` (`:130`), `ReservedStock_CannotBeRemovedBySetAdjustmentOrDelete` (`:146`), `CreateUpdateAdjustAndDelete_HaveDistinctBehavior` (`:163`), `InvalidReservations_ReturnBadRequest` (`:189`), `MissingReservation_ReturnsNotFound` (`:199`), `Confirmation_PersistsAcrossRestartAndKeepsStockAllocated` (`:207`), `ReservationAndDuplicateProtection_SurviveFreshApplicationHost` (`:239`), `DatabaseWriteFailure_RollsBackTheEntireReservationAndAllowsRetry` (`:258`, tilføjer midlertidigt en CHECK-constraint med rå SQL `:267` for at fremtvinge DB-fejl midt i en multi-linje-reservation og forventer `DbUpdateException` og fuld rollback `:271-275`), `ConcurrentStockAdjustments_CannotLoseUpdates` (`:288`), `AbandonedRepositoryTransaction_DoesNotLeakChangesIntoTheNextOperation` (`:299`), `InvalidStockCreation_ReturnsBadRequest` (`:328`), `RejectedAdjustment_PreservesStock` (`:339`).

**InventoryConcurrencyTests.cs** (3 Fact, 1 Theory, 2 InlineData). Optimistisk concurrency (RowVersion):
- `Stock_RowVersionIsGeneratedAndChangesAfterAnUpdate` (`:35`): RowVersion er 8 bytes (`:42`) og ændres efter commit (`:50`).
- `StaleStockUpdateOrDelete_IsRejectedWithoutLosingCommittedStock(bool delete)` (`:57`): to DI-scopes (`:60-65`) henter samme række, den første committer (`:67-71`), og den andens commit kaster `InventoryConcurrencyException` (`:77`). Den committede værdi 12 bevares (`:82`).
- `Reservation_RowVersionProtectsAgainstStaleReleaseWrites` (`:86`): stale reservation efter release via HTTP fejler med `InventoryConcurrencyException` (`:109`).
- `Migrations_PreserveExistingStockAndReservations` (`:119`): ny isoleret DB, migrerer til `20261103201706_AddReservations` (`:129`), seeder gammelt schema med rå SQL (`:136-140`), migrerer til nyeste (`:144`) og tjekker, at data og RowVersion er bevaret (`:146-158`).
- **Hvordan concurrency testes:** (a) parallelle HTTP-kald med `Task.WhenAll` (InventoryApiTests `:134`, InventoryReservationTests `:122`, `:134`, `:139`, `:291`), og (b) deterministisk "stale read" med to repository-scopes og manuel transaktionsrækkefølge (InventoryConcurrencyTests `:60-78`). Alt kører mod rigtig SQL Server (LocalDB).

**InventoryCheckoutMessagingTests.cs** (4 Fact). Messaging-logikken uden broker:
- `:12` bruger `IClassFixture<InventoryApiFactory>` (rigtig SQL).
- `SendAsync`-hjælperen (`:121-139`) bygger envelopen som et **anonymt objekt med camelCase-feltnavne** (`messageId, checkoutId, correlationId, messageType, schemaVersion = 1, sentAtUtc, replyTo = "order.checkout.replies", payload`, `:125-129`), serialiserer med `JsonSerializerDefaults.Web` (`:14`) og deserialiserer til Inventorys `CheckoutMessageEnvelope` (`:130`). Derefter kaldes **`InventoryCheckoutHandler.HandleAsync` direkte** fra DI (`:132-133`). Der er ingen RabbitMQ.
- Correlation tjekkes på hvert reply: `reply.CheckoutId == checkoutId` (`:134`), `reply.CorrelationId == correlationId` (`:135`), `reply.CausationId == messageId` (`:136`) og nyt `MessageId` (`:137`).
- Tests:
  - `ReserveAndConfirm_UseTheOrderReplyFormat` (`:17`): `StockReserved` med `orderId`, derefter `StockReservationConfirmed` med `status = "Confirmed"`.
  - `StockRejection_ReportsTheShortProductAndRollsBackTheAllocation` (`:33`): `StockReservationRejected` med `reason` og `shortages[]{catalogItemId, requestedQuantity, availableQuantity}` (`:46-50`). Replay giver identisk payload (`:57-59`, idempotens).
  - `EarlyRelease_BlocksLateReserveButAllowsNewOrders` (`:66`): release før reserve. Sen reserve afvises uden `shortages` (`:76-77`).
  - `ReleaseRequiresMatchingCheckoutAndCanBeVerifiedByStatus` (`:86`): status `Absent` med `checkoutId: null` (`:93-94`). Forkert checkout eller ordre giver `StockReleaseRejected` med `code = "CheckoutBindingMismatch"` (`:104-109`).
- **Klassifikation:** integration-test af handler, DB og JSON-shape (in-process, rigtig SQL, ingen broker). Feltnavnene i payloaden er hårdkodet i testen. Den refererer ikke til OrderService' DTO'er, så det er en **implicit/manuel** kontrakt og ikke en egentlig contract test.

**InventoryGatewayIntegrationTests.cs** (1 Fact):
- `Gateway_ForwardsStockAndReservationRequestsWithoutCredentials` (`:26`).
- Gatewayen startes som en **anden** WebApplicationFactory (`:75` `WebApplicationFactory<GatewayApi::Program>`). YARP's transport erstattes af `InventoryTransport`, som sender requests direkte ind i Inventorys TestServer (`:112-113`, `:118-121` `inventory.Server.CreateHandler()`).
- Testen dækker et helt livsforløb gennem gatewayen: create (201 + Location), get, adjust, reserve (201) og replay (200), PUT under reserveret (409), confirm, release, set 0, delete (204) og get (404) (`:34-69`).
- **Klassifikation:** in-process integration på tværs af to services (gateway og Inventory) med rigtig SQL. Det er det tætteste projektet kommer på en "end-to-end over HTTP"-test af en microservice.

- **Total for projektet:** 25 Fact + 10 Theory = **35 metoder**, ca. **61 cases**.

---

## 5. InventoryService.Tests (unit)

### csproj (`tests/InventoryService.Tests/InventoryService.Tests.csproj`)
- **xUnit** (`:12-13`, `<Using Include="Xunit" />` `:16`). TargetFramework **net10.0** (`:3`).
- Pakker: **NSubstitute** (`:11`).
- Reference: `src/InventoryService.api` (`:17`).

### Testfiler
**InventoryItemTests.cs** (11 Fact, 7 Theory, 19 InlineData). Domæneentiteten `InventoryItem`, ingen afhængigheder:
`CreateStock_PreservesProductIdAndQuantity` (`:10`), `CreateStock_RejectsInvalidProductId` (`:21`), `CreateStock_RejectsNegativeQuantity` (`:27`), `SetQuantity_ReplacesStockWithoutChangingProduct` (`:36`), `SetQuantity_RejectsNegativeQuantityAndPreservesStock` (`:47`), `AdjustQuantity_ChangesStock` (`:62`), `AdjustQuantity_RejectsZeroChangeAndPreservesStock` (`:72`), `AdjustQuantity_RejectsInsufficientStockAndPreservesStock` (`:85`), `AdjustQuantity_RejectsOverflowAndPreservesStock` (`:95`), `Reserve_AllocatesAvailableStockWithoutReducingOnHand` (`:105`), `Reserve_AllAvailableStock_LeavesZeroAvailable` (`:117`), `Reserve_CannotAllocateAlreadyReservedUnits` (`:126`), `Reserve_RejectsNonPositiveQuantity` (`:140`), `Release_ReturnsUnitsToAvailabilityWithoutChangingOnHand` (`:149`), `Release_RejectsMoreThanReserved` (`:162`), `Release_RejectsNonPositiveQuantity` (`:174`), `SetQuantity_CannotReduceStockBelowReservedQuantity` (`:184`), `AdjustQuantity_CannotRemoveReservedStock` (`:196`).

**StockServiceTests.cs** (13 Fact). `StockService` med mocked repository:
- `:10-11` `Substitute.For<IInventoryRepository>()` og `Substitute.For<IInventoryTransaction>()`. `:16` `BeginTransactionAsync` returnerer transaktions-mocken.
- Tests:
  - `CheckoutReleaseWithWrongBinding_DoesNotChangeStockOrCommit` (`:21`, `Code == "CheckoutBindingMismatch"` `:29`, `DidNotReceive().CommitAsync` `:32`)
  - `Reserve_AllocatesAllLinesAndSavesOneReservation` (`:36`)
  - `IdenticalReplayOfReleasedOrder_DoesNotAllocateAgain` (`:55`)
  - `ChangedOrderPayload_IsRejectedWithoutCommitting` (`:72`)
  - `InsufficientStock_DoesNotSaveAReservationOrCommit` (`:85`)
  - `Release_ReturnsEveryLineToAvailabilityAndKeepsOnHand` (`:98`)
  - `RepeatedRelease_DoesNotLoadOrReleaseStockAgain` (`:119`)
  - `SettingBelowReservedStock_IsRejectedWithoutCommitting` (`:131`)
  - `KnownConcurrencyFailure_ReloadsAndAppliesTheAdjustmentOnce` (`:144`): første commit kaster `InventoryConcurrencyException` (`:151`), og retry-transaktionen committer (`:158`)
  - `UncertainCommitFailure_IsNotAutomaticallyRetried` (`:162`)
  - `RepeatedConcurrencyFailures_StopWithBusinessConflict` (`:174`): `Received(5).BeginTransactionAsync` (`:181`), altså maks. 5 forsøg
  - `ConcurrentIdenticalOrder_RechecksReservationBeforeRejectingInsufficientStock` (`:185`)
  - `ConcurrentRelease_RechecksReservationBeforeReleasingAlreadyReturnedUnits` (`:202`)

**InventoryCheckoutHandlerTests.cs** (1 Fact, 2 Theory, 10 InlineData). `InventoryCheckoutHandler` med mocked `IStockService` (`:12`):
- `InvalidReservation_ReturnsCorrelatedRejectionWithoutChangingStock` (`:23`): 8 ugyldige payloads (`:15-22`), fx quantity 0/-1, orderId 0, dubletter, tom liste, `null`-element og manglende items. Den asserter `StockReservationRejected`, at CheckoutId/CorrelationId/CausationId bevares (`:32-34`), og at `ReserveForCheckoutAsync` aldrig kaldes (`:36-37`).
- `InvalidJsonShape_RemainsAMalformedMessage` (`:43`): forkert JSON-type giver `JsonException` (`:45-46`).
- `MissingCorrelation_RemainsAMalformedMessage` (`:50`): `CorrelationId = Guid.Empty` giver `JsonException` (`:52-56`).
- Envelopen bygges som C#-objekt (`:59-67`). Kun payload er rå JSON-tekst i camelCase.

- **Total:** 25 Fact + 9 Theory = **34 metoder**, ca. **54 cases**.
- **Klassifikation:** unit (NSubstitute til repository, transaktion og stock service, ingen DB).

---

## 6. OrderService.Tests (unit)

### csproj (`tests/OrderService.Tests/OrderService.Tests.csproj`)
- **xUnit** (`:13-14`, `<Using Include="Xunit" />` `:18`). TargetFramework `net8.0` (`:4`).
- Pakker: **NSubstitute** (`:12`). **Ingen** TimeProvider.Testing, ingen EF og ingen Mvc.Testing.
- Reference: `src/OrderService.api` (`:22`).

### Hjælpere
- `Builders/OrderBuilder.cs` og `Builders/AddressBuilder.cs`: testdata-builders, kopieret i stil med UnitTests' builders.
- `Helpers/EntityExtensions.cs:8-12` `WithId<T>` sætter den protected `BaseEntity.Id` via reflection. Kommentaren på `:7` siger: "EF sætter den".

### Testfiler
| Fil | Fact | Theory | InlineData | Hvad |
|---|---|---|---|---|
| `Services/CheckoutProcessManagerTests.cs` | 32 | 4 | 12 | Saga/process manager. Se afsnit 6a |
| `Endpoints/StartCheckoutEndpointTests.cs` | 5 | 0 | 0 | `StartCheckoutEndpoint.HandleAsync` og idempotency-key: samme nøgle og samme request giver `Accepted` uden ny række (`:51-61`), samme nøgle med anden kurv eller adresse giver `Conflict` (`:64`, `:76`), ny nøgle på kurv med aktiv checkout giver `Conflict` (`:89`), ny nøgle på fri kurv giver `AddAsync` og `Accepted` (`:101-111`). Repository er NSubstitute (`:14`). `CheckoutProcessManager` er rigtig, men med mocks (`:20-23`) |
| `Endpoints/OrderGetByIdEndpointTests.cs` | 3 | 0 | 0 | `NotFound` (`:18`), mapping til DTO (`:29-47`), status "Rejected" (`:50-61`). `IReadRepository<Order>` er NSubstitute (`:14`) |
| `Endpoints/OrderListByBuyerEndpointTests.cs` | 3 | 0 | 0 | Tom liste (`:18`), summary pr. ordre (`:30`), status vises (`:50`) |
| `Entities/OrderTotalTests.cs` | 4 | 0 | 0 | `Order.Total()`. Næsten 1:1-kopi af `tests/UnitTests/ApplicationCore/Entities/OrderTests/OrderTotal.cs` (samme navne `IsZeroForNewOrder`, `IsCorrectGiven1Item`, samme `_testUnitPrice = 42m`), plus `SumsAllItems` (`:42`) |
| `Specifications/CustomerOrdersSpecificationTests.cs` | 3 | 0 | 0 | Ardalis-spec evalueret in-memory med `spec.Evaluate(...)` (`:15`) |
| `Specifications/ExpiredCheckoutsSpecTests.cs` | 1 | 2 | 9 | `ExpiredCheckoutsSpec`: de 4 vente-states før bekræftelse vælges (`:19-23`). Confirmed, Completed, Releasing og Failed ignoreres (`:33-38`). Deadline ikke passeret (`:46`). Bruger `DateTimeOffset.Now` (`:27`) og ikke FakeTimeProvider |
| `Specifications/OrderWithItemsByIdSpecTests.cs` | 2 | 0 | 0 | Spec evalueret in-memory |

- **Total:** 53 Fact + 6 Theory = **59 metoder**, ca. **74 cases**.
- **Klassifikation:** unit. Ingen DB, ingen HTTP-host og ingen RabbitMQ. Endpoints testes ved direkte kald af `HandleAsync`, ikke via WebApplicationFactory.

### 6a. CheckoutProcessManagerTests.cs (grundigt)

**Opsætning og fakes**
- `:22` `Substitute.For<IRepository<CheckoutProcess>>()`, `:23` `Substitute.For<IRepository<Order>>()`, `:24` `Substitute.For<ICheckoutRequestProducer>()`, `:32` `new CheckoutProcessManager(_checkoutRepo, _orderRepo, _producer)`.
- **Order-repository som "stub med hukommelse":** `:35` `_orderRepo.AddAsync(Arg.Do<Order>(o => _savedOrder = o.WithId(TestOrderId)), ...)` fanger den oprettede ordre og giver den id 7 (`:18`). `:38-39` `FirstOrDefaultAsync(...)` returnerer `_savedOrder`. Dermed kan testen bagefter asserte på ordrens `Status`.
- **Checkout-repository:** `CheckoutIs(checkout)` (`:156-160`) lader `FirstOrDefaultAsync` returnere det givne objekt (eller null). Manageren muterer objektet in-place, så testen kan læse `checkout.State` direkte.
- **Producer som "spy":** ingen `.Returns` og ingen `Received(...)`-assertions pr. kald. I stedet læses `_producer.ReceivedCalls()` (`:48-53`) og mappes til `record Sent(string Queue, string MessageType, Guid CheckoutId, Guid CorrelationId, object Payload)` (`:45`) ud fra parametrene i `ICheckoutRequestProducer.SendAsync(queue, messageType, checkoutId, correlationId, payload, ct)` (`src/OrderService.api/Interfaces/ICheckoutRequestProducer.cs:9-15`). `SentTypes()` (`:55`) giver rækkefølgen af beskedtyper.
- **Replies:** `ReplyEnvelope(...)` (`:116-125`) bygger en `CheckoutMessageEnvelope` i C#. Payload serialiseres med `JsonSerializer.SerializeToElement(payload, payload.GetType(), JsonOptions)` (`:124`), hvor `JsonOptions = new(JsonSerializerDefaults.Web)` (`:20`, camelCase). Manageren deserialiserer med samme defaults (`src/OrderService.api/Services/CheckoutProcessManager.cs:27`, fx `:209`). Payload-JSON går altså en runde gennem camelCase, men med **Orders egne DTO'er på begge sider**. `ReplyAsync` (`:113-114`) bruger automatisk `checkout.ExpectedCorrelationId`.
- **Udgangspunkter (arrange-hjælpere):** `FreshCheckout()` i AwaitingBasket (`:58-59`), `CheckoutAfterBasketReply()` i AwaitingCatalog med 2 linjer (`:64-70`), `CheckoutAfterCatalogReply()` i AwaitingStockReservation med snapshot (`:76-85`), og de async kæder `CheckoutWaitingForReservationReply` (`:88-94`), `...ForConfirmationReply` (`:97-102`) og `...ForBasketCleanupReply` (`:105-110`). Kæderne kører den rigtige manager frem i stedet for at sætte state direkte.

**TimeProvider:** Ikke brugt. Hverken `TimeProvider` eller `FakeTimeProvider` findes i `tests/OrderService.Tests`, og csproj refererer ikke til TimeProvider.Testing. Produktionskoden bruger `DateTimeOffset.UtcNow` direkte (`src/OrderService.api/Services/CheckoutProcessManager.cs:423`, `:639`, `src/OrderService.api/Workers/CheckoutDeadlineWorker.cs:46`). Tid styres i testen ved, at `ReconcileStockReleaseAsync(Guid checkoutId, DateTimeOffset now)` (`CheckoutProcessManager.cs:156`) tager "nu" som parameter. Testen sender `dueAt.AddSeconds(-1)` og derefter `dueAt` (`CheckoutProcessManagerTests.cs:684`, `:686`).

**Alle 36 testmetoder (32 Fact + 4 Theory med 12 InlineData = 44 cases)**

*Basket: prepare*
1. `AwaitingBasket_SendsPrepareRequestToBasketAndWaits` (`:165`): Advance fra AwaitingBasket sender præcis 1 besked til `CheckoutQueues.Basket` ("basket.requests", `src/OrderService.api/Messages/CheckoutQueues.cs:9`) af typen `PrepareBasketForCheckout` med BasketId/BuyerId. State forbliver AwaitingBasket, og `ExpectedCorrelationId` = den sendte CorrelationId (`:183`).
2. `BasketPreparedReply_SavesLinesAndSendsTheCatalogRequest` (`:187`): `BasketPrepared` gemmer 2 linjer, går til AwaitingCatalog og sender `GetCatalogItemsByIds`.
3. `Reply_WithWrongCorrelationId_IsIgnored` (`:205`): forkert correlation giver ingen state-ændring, ingen linjer og ingen beskeder.
4. `Reply_ForUnknownCheckout_IsIgnored` (`:219`): checkout null giver ingen `UpdateAsync`.
5. `Reply_WithUnknownMessageType_IsIgnored` (`:230`): "SomethingElse" ignoreres, og der kommer ingen `UpdateAsync`.

*Catalog*
6. `AwaitingCatalog_SendsGetCatalogItemsRequestAndWaits` (`:247`): sender til `CheckoutQueues.Catalog` med ids [1,2].
7. `AwaitingCatalog_SendsEachItemIdOnlyOnce` (`:266`): dubletlinjer (1,1,2) giver ids [1,2].
8. `CatalogItemsReturnedReply_SavesSnapshotAndSendsTheReserveRequest` (`:280`): navn, pris og billede gemmes på linjen, state går til AwaitingStockReservation, og der sendes `ReserveStock`.
9. `CatalogReply_WithWrongCorrelationId_IsIgnored` (`:300`).
10. `CatalogReply_MissingAnItem_FailsAndReleasesTheBasket` (`:314`): Catalog kender kun vare 1. State går til ReleasingBasket, FailureReason indeholder "2", der sendes `ReleaseBasketCheckout` med Reason, og der oprettes ingen ordre (`:333`). Derefter giver `BasketCheckoutReleased` Failed.
11. `CatalogReply_LookupRejected_FailsAndReleasesTheBasket` (`:341`): `CatalogLookupRejected` giver ReleasingBasket og derefter Failed.

*Basket: afvisning*
12. `BasketReply_PreparationRejected_FailsWithoutReleasing` (`:366`): direkte til Failed uden beskeder, fordi intet er låst (`:376-380`).

*Inventory: reservation*
13. `AwaitingStockReservation_CreatesPendingOrderAndSendsReserveRequest` (`:386`): ordren oprettes **før** reservation med `OrderStatus.PendingInventory` og CheckoutId (`:394-397`). `ReserveStock` til `CheckoutQueues.Inventory` med `OrderId = 7` (`:403-406`).
14. `StockReservedReply_MovesToConfirmationAndSendsConfirmRequest` (`:413`): giver AwaitingStockConfirmation og `ConfirmStockReservation`.
15. `StockReservationRejectedReply_RejectsOrderAndReleasesOnlyTheBasket` (`:428`): ordren bliver Rejected, kun `ReleaseBasketCheckout` sendes og **ikke** `ReleaseStockReservation` (`:439-440`). Derefter Failed.
16. `StockReservedReply_WithWrongCorrelationId_IsIgnored` (`:447`).

*Inventory: bekræftelse og Basket complete*
17. `StockReservationConfirmedReply_ConfirmsOrderAndSendsCompleteBasketRequest` (`:462`): ordren bliver Confirmed, state OrderConfirmedCleanupPending, og `CompleteBasketCheckout` sendes med BasketId/BuyerId/OrderId.
18. `BasketCheckoutCompletedReply_Completes` (`:481`): giver Completed med FailureReason null.
19. `BasketCleanupRejected_OrderStaysConfirmedAndCheckoutWaitsForCleanup` (`:493`): ukendt reply `BasketCompletionRejected` (anonymt payload `new { reason = ... }` `:498`). Ordren forbliver Confirmed, og fejlsporet køres ikke.
20. `CheckoutStuckInCleanupPending_ResendsTheCompleteRequestWhenAdvancedAgain` (`:508`): Advance igen giver 2 × `CompleteBasketCheckout` (retry/genoptagelse).

*Deadline: annullering (`CancelAsync`)*
21. `Cancel_BeforeAnyStockIsReserved_ReleasesOnlyTheBasket` [Theory: AwaitingBasket, AwaitingCatalog] (`:520-540`): giver ReleasingBasket med `FailureReason == "Checkout timed out"` (`:532`), kun `ReleaseBasketCheckout`, ingen ordre, og derefter Failed.
22. `Cancel_WhileWaitingForInventory_RejectsOrderAndReleasesStockThenBasket` (`:543`): giver ReleasingStock og Rejected ordre. `ReleaseStockReservation`, så `StockReservationReleased`, så ReleasingBasket, så `BasketCheckoutReleased`, så Failed. Sekvensen asserted (`:562-564`): `ReserveStock`, `ReleaseStockReservation`, `ReleaseBasketCheckout`.
23. `Cancel_LateReplyFromBeforeTheCancellation_IsIgnored` (`:568`): efter cancel ignoreres et sent `StockReservationConfirmed` med gammel correlation (`:577-582`). Det viser, at correlation-skift beskytter mod race.
24. `Cancel_AfterConfirmationOrWhenAlreadyCleaningUp_DoesNothing` [Theory: OrderConfirmedCleanupPending, Completed, ReleasingBasket, Failed] (`:585-601`).
25. `Cancel_UnknownCheckout_DoesNothing` (`:604`).

*Fejlsporet: afvist bekræftelse / kompensation*
26. `StockConfirmationRejectedReply_RejectsOrderAndSendsReleaseStockRequest` (`:616`): giver ReleasingStock, Rejected ordre og `ReleaseStockReservation` med OrderId/Reason.
27. `FailureTrack_ReleasesStockThenBasketInThatOrderAndEndsInFailed` (`:635`): fuld kompensationsrækkefølge `ReserveStock`, `ConfirmStockReservation`, `ReleaseStockReservation`, `ReleaseBasketCheckout` (`:648-650`), og aldrig `CompleteBasketCheckout` (`:651`).
28. `ReleaseStockNotAnswered_StaysInReleasingStockAndDoesNotReleaseBasketYet` (`:655`).
29. `CheckoutStuckInReleasingStock_ResendsTheReleaseRequestWhenAdvancedAgain` (`:666`): 2 × `ReleaseStockReservation`.
30. `LostReleaseReply_ContinuesWhenStatusConfirmsTheRelease` (`:678`): efter cancel sendes der ingen statusforespørgsel før `StockRecoveryDueAt` (`:684-685`). Ved due sendes `GetStockReservationStatus` (`:686-690`). Status "Released" giver ReleasingBasket med `RecoveryStatus.None` (`:695-697`).
31. `StockStatusWithoutRelease_RetriesReleaseAndKeepsCheckoutUnresolved` [Theory: Absent, Reserved, Confirmed, Rejected] (`:700-723`): der sendes release igen (2 ×), og der frigives ingen kurv.
32. `StockReleaseRejected_QueriesStatusAndDoesNotAcceptAnotherCheckoutsRelease` (`:726`): `StockReleaseRejected` med `CheckoutBindingMismatch` giver `RecoveryStatus.NeedsAttention` (`:733`). En status "Released" med **en anden** CheckoutId accepteres ikke (`:735-740`).
33. `CheckoutStuckInReleasingBasket_SendsTheReleaseRequestWhenAdvanced` (`:744`).

*Hele kæden*
34. `HappyPath_FromCatalogReplyToCompleted_ThroughRealMessages` (`:759`): CatalogItemsReturned, StockReserved, StockReservationConfirmed og BasketCheckoutCompleted giver Completed. Ordren er Confirmed med 2 linjer og `Total() == 40m` (`:778`). Præcis sekvensen `ReserveStock`, `ConfirmStockReservation`, `CompleteBasketCheckout` (`:781-783`). Bemærk: navnet siger "ThroughRealMessages", men det er rigtige *envelope-objekter*, ikke RabbitMQ.

*Kanttilfælde*
35. `UnknownCheckout_DoesNothing` (`:789`).
36. `FinishedCheckout_DoesNotCallAnyone` [Theory: Completed, Failed] (`:799-813`).

**Dækning af state machine**
- Alle 9 `CheckoutState`-værdier (`src/OrderService.api/Entities/OrderAggregate/CheckoutState.cs:5-13`) optræder i testene.
- Alle 12 reply-cases i `HandleReplyAsync` (`CheckoutProcessManager.cs:208-374`) har mindst én test: BasketPrepared, CatalogItemsReturned, StockReserved, StockReservationConfirmed, StockReservationRejected, StockConfirmationRejected, BasketCheckoutCompleted, StockReservationReleased/StatusReturned, StockReleaseRejected, BasketCheckoutReleased, BasketPreparationRejected og CatalogLookupRejected.
- Ikke fundet: en test, der kalder `AdvanceOrderAsync` på en checkout i `AwaitingStockConfirmation` for at gensende `ConfirmStockReservation`. Grenen findes i `CheckoutProcessManager.cs:83-88`. Der er tilsvarende "stuck"-tests for CleanupPending, ReleasingStock og ReleasingBasket (`:508`, `:666`, `:744`).
- Ikke fundet: test af `CheckoutRecoveryStatus.Retrying` (grep finder kun `None` `:696` og `NeedsAttention` `:733`, `:739`).

---

## 7. PublicApiIntegrationTests (arvet monolit-test)

### csproj (`tests/PublicApiIntegrationTests/PublicApiIntegrationTests.csproj`)
- **MSTest** (`:24` MSTest.TestAdapter, `:25` MSTest.TestFramework). Det er det eneste projekt, der ikke bruger xUnit.
- net8.0 via Directory.Packages.props. Pakker: Mvc.Testing (`:22`), coverlet.collector (`:26`).
- Referencer: `src/PublicApi` (`:33`), `src/Web` (`:34`).
- `appsettings.test.json:2` `"UseOnlyInMemoryDatabase": true`, som kopieres til output (`csproj:14-15`). PublicApi indlæser filen (`src/PublicApi/Program.cs:29` `builder.Configuration.AddConfigurationFile("appsettings.test.json")`). `src/Infrastructure/Dependencies.cs:14-25` vælger så `UseInMemoryDatabase("Catalog")`. Usikkert: præcis hvilken sti `AddConfigurationFile` resolver til, når den køres via WebApplicationFactory. Det er ikke verificeret ved kørsel.

### Testfiler
- `ProgramTest.cs:10` statisk `WebApplicationFactory<Program>` (PublicApi). `:20-24` `[AssemblyInitialize]`.
- `AuthEndpoints/AuthenticateEndpointTest.cs`: 1 `[TestMethod]` med 3 `[DataRow]` (`:15-19`), login giver `Result` true/false.
- `CatalogItemEndpoints/CatalogItemGetByIdEndpointTest.cs`: 2 (`ReturnsItemGivenValidId` `:13`, `ReturnsNotFoundGivenInvalidId` `:25`).
- `CatalogItemEndpoints/CatalogItemListPagedEndpoint.cs`: 2 TestMethod (`:17`, `:29`) og 1 `[DataTestMethod]` med 4 DataRow (`:52-57`). `SuccessFullMutipleParallelCall` laver 100 parallelle GETs pr. endpoint.
- `CatalogItemEndpoints/CreateCatalogItemEndpointTest.cs`: 2 (normal bruger giver 403 `:24-33`, admin giver oprettet `:36-52`). JWT laves lokalt via `ApiTokenHelper`.
- `CatalogItemEndpoints/DeleteCatalogItemEndpointTest.cs`: 2 (`:14`, `:28`).
- **Total:** 10 metoder, **15 cases**.
- **Klassifikation:** in-process integration (WebApplicationFactory og EF InMemory) af monolittens **PublicApi**, ikke af CatalogService.api.

---

## 8. UnitTests (blandet: arvet monolit og nye Web-klienter)

### csproj (`tests/UnitTests/UnitTests.csproj`)
- **xUnit** (`:18-20`, inkl. xunit.runner.console). net8.0 via Directory.Packages.props.
- Pakker: **NSubstitute** (`:13`) og NSubstitute.Analyzers (`:14`).
- Referencer: `src/ApplicationCore` (`:24`), `src/Web` (`:25`).

### Arvede monolit-tests (eShopOnWeb, 2017–2022)
| Fil | Tests | Under test | Fakes |
|---|---|---|---|
| `ApplicationCore/Entities/BasketTests/BasketAddItem.cs` | 6 Fact | `Basket.AddItem` | ingen |
| `.../BasketRemoveEmptyItems.cs` | 1 | `Basket.RemoveEmptyItems` | ingen |
| `.../BasketTotalItems.cs` | 2 | `Basket.TotalItems` | ingen |
| `ApplicationCore/Entities/OrderTests/OrderTotal.cs` | 3 | `Order.Total()` (monolittens) | ingen |
| `ApplicationCore/Extensions/JsonExtensions.cs` | 1 Fact + 1 Theory (2 rækker, skrevet som `[ Theory, InlineData(...), ... ]` `:27-31`, så grep `\[Theory` fanger den ikke) | `ToJson`/`FromJson` | ingen |
| `ApplicationCore/Services/BasketServiceTests/AddItemToBasket.cs` | 2 | `BasketService` | `Substitute.For<IRepository<Basket>>` (`:15`), `IAppLogger` (`:16`) |
| `.../DeleteBasket.cs` | 1 | `BasketService` | NSubstitute (`:14-15`) |
| `.../TransferBasket.cs` | 4 | `BasketService.TransferBasketAsync` | NSubstitute (`:18-19`) |
| `ApplicationCore/Specifications/BasketWithItemsSpecification.cs` | 4 | spec | `Substitute.For<Basket>` (`:61-65`) |
| `.../CatalogFilterPaginatedSpecification.cs` | 2 | spec | ingen |
| `.../CatalogFilterSpecification.cs` | 1 Theory (7 rækker) | spec | ingen |
| `.../CatalogItemsSpecification.cs` | 2 | spec | `Substitute.For<CatalogItem>` (`:39-42`) |
| `.../CustomerOrdersWithItemsSpecification.cs` | 2 | spec | ingen |
| `MediatorHandlers/OrdersTests/GetMyOrders.cs` | 1 | `GetMyOrdersHandler` (Web) | `IReadRepository<Order>` NSubstitute (`:15`) |
| `MediatorHandlers/OrdersTests/GetOrderDetails.cs` | 1 | `GetOrderDetailsHandler` (Web) | NSubstitute (`:16`) |
| `Web/Extensions/CacheHelpersTests/*.cs` | 3 × 1 | `CacheHelpers` | ingen |

### Nye tests skrevet af gruppen (2026)
- `Infrastructure/Identity/IdentityTokenClaimServiceTests.cs`: 1 Theory, 2 rækker (`:16-19`). `IdentityTokenClaimService` signerer admin-claims kun for private passwords. `UserManager` og `IUserStore` er NSubstitute (`:28-29`), konfigurationen er in-memory med tilfældig nøgle (`:22-26`).
- `Web/Services/BasketApiClientTests.cs`: 9 Fact. Se afsnit 8a.
- `Web/Services/CheckoutApiClientTests.cs`: 6 Fact + 1 Theory (4 rækker).
- `Web/Services/OrderApiClientTests.cs`: 6 Fact.

- **Total UnitTests:** 56 Fact + 4 Theory = **60 metoder**, ca. **71 cases**. Heraf nye: 21 Fact + 2 Theory = 23 metoder (BasketApiClient 9, CheckoutApiClient 6+1, OrderApiClient 6, IdentityTokenClaimService 0+1).
- **Klassifikation:** unit (NSubstitute eller egne HttpMessageHandler-fakes, ingen DB, ingen host).

### 8a. `tests/UnitTests/Web/Services/*ApiClientTests.cs`
Alle tre bruger **egne fakes, der arver `HttpMessageHandler`** og sendes ind i `new HttpClient(handler) { BaseAddress = ... }`. Der er ingen NSubstitute på HttpClient.

**CheckoutApiClientTests.cs** (Web, som kalder OrderService' checkout-API):
- Fake: `StubHandler : HttpMessageHandler` (`:122-151`) optager metode, URI, `Idempotency-Key`-header og body (`:140-142`) og kan svare med en given status/body eller kaste (`:130-136`).
- `Start_SendsPostWithIdempotencyKeyAndJsonBody` (`:23`): POST til `http://order.test/api/orders/checkouts` (`:35`) med `Idempotency-Key` = checkoutId (`:36`). JSON-body har **camelCase**-feltnavne `basketId`, `buyerId`, `shipToAddress.street`, `shipToAddress.zipCode` (`:39-42`).
- `Start_MapsErrorStatusCodesToOutcomes` [Theory] (`:45-58`): 409 giver Conflict, 400 Rejected, 500 og 503 Unavailable.
- `Start_WhenOrderServiceCannotBeReached_LogsExceptionAndReturnsUnavailable` (`:61`): `HttpRequestException` giver Unavailable. Den asserter, at `ILogger.Log` kaldes med `LogLevel.Error` og den samme exception (`:71-74`, logger er NSubstitute `:63`).
- `GetStatus_ReadsStatusAndOrderId` (`:78`): parser JSON `{"checkoutId","state","status","failureReason","orderId"}` (`:82`).
- `GetStatus_ForProcessingCheckout_IsNotFinished` (`:94`), `GetStatus_ForUnknownCheckout_ReturnsNull` (`:105`, 404 giver null), `GetStatus_OnServerError_Throws` (`:113`).

**BasketApiClientTests.cs** (Web-broen, der kopierer monolittens kurv over i BasketService før checkout):
- Fake: `FakeBasketService : HttpMessageHandler` (`:118-207`) er en lille **stateful** fake, der "opfører sig som den rigtige" (doc-kommentar `:114-117`). POST lægger antal til (`:145-166`), PUT `quantities` sætter antal pr. række-id og fjerner rækker med 0 (`:168-182`). Svaret er JSON `{id, buyerId, items[{id, catalogItemId, quantity}]}` (`:189-190`).
- Tests: `NewBasket_ContainsExactlyTheLines_AndReturnsTheBasketId` (`:20`), `OldBasketFromAnEarlierAttempt_IsCorrectedToTheWantedLines` (`:33`), `RepeatingTheSameCall_DoesNotDoubleTheQuantities` (`:50`, idempotens), `SeveralLinesForTheSameItem_AreSummed` (`:62`), `BuyerIdWithAtSign_IsEscapedInTheAddress` (`:74`), `QuantitiesAreSetThroughTheBasketsOwnEndpoint` (`:82`, `/basket/{id}/items/quantities` `:86`), `WhenBasketServiceAnswersWithAnError_ThrowsBasketBridgeException` (`:90`), `WhenBasketServiceCannotBeReached_ThrowsBasketBridgeException` (`:99`), `NoLines_IsRejected` (`:108`).

**OrderApiClientTests.cs** (Web, der læser "Mine ordrer" fra OrderService):
- Fake: `StubOrderService : HttpMessageHandler` (`:97-...`) svarer på `/api/orders` med hårdkodet camelCase-JSON (`:14-19`) og på `/api/orders/{id}` med detalje-JSON (`:24-28`).
- Tests: `Orders_AreListedNewestFirst_WithTheirOwnAddress` (`:38`), `StatusIsShownTheWayACustomerUnderstandsIt` (`:48`, "PendingInventory" vises som "Processing" `:52`), `BuyerIdIsSentUrlEncodedToOrderService` (`:58`, `buyerId=kunde%40test.dk` `:62`), `OwnOrder_IsReturnedWithItemsAndAddress` (`:66`), `AnotherBuyersOrder_IsNotReturned_AndTheDetailIsNeverFetched` (`:80`, adgangskontrol: detaljen hentes aldrig `:86`), `WhenOrderServiceIsDown_ThrowsHttpRequestException` (`:90`).

**Vurdering:** Dette er consumer-side tests af HTTP-klienterne. JSON-formatet hos OrderService og BasketService er **hårdkodet i testene**. Der er intet, der verificerer, at OrderService/BasketService faktisk producerer eller accepterer de JSON-felter. Det er altså ikke contract tests (ingen Pact eller delt schema).

---

## 9. RabbitMQ, messaging og contract tests (punkt 4)

| Spørgsmål | Svar |
|---|---|
| Test af envelope-serialisering/JSON-feltnavne (camelCase)? | **Delvist.** `tests/IntegrationTests/InventoryService/InventoryCheckoutMessagingTests.cs:125-130`: et anonymt camelCase-envelope serialiseres med `JsonSerializerDefaults.Web` og deserialiseres til Inventorys `CheckoutMessageEnvelope`. Det tester, at Inventory kan læse camelCase-feltnavnene. `CheckoutProcessManagerTests.cs:124` serialiserer kun *payload* i camelCase, og envelopen bygges som C#-objekt. **Ingen test** serialiserer en hel envelope fra Orders producer (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:10`, `:34`) og læser den med en anden services type. |
| Tests af consumers (`OrderCheckoutReplyConsumer`, `InventoryCheckoutRequestConsumer`, `BasketRabbitMqRequestConsumer`, `BasketRabbitMqMessageConsumer`, `CatalogRabbitMQRequestConsumer`)? | **Ikke fundet i koden.** Ingen test refererer til dem. `InventoryApiFactory.cs:46-48` *fjerner* tværtimod Inventorys consumer fra DI. |
| Tests af producers (`CheckoutRequestProducer`, `InventoryCheckoutReplyProducer`, `BasketRabbitMQReplyProducer`, `CatalogRabbitMQReplyProducer`)? | **Ikke fundet i koden.** `ICheckoutRequestProducer` er kun mocket (`CheckoutProcessManagerTests.cs:24`, `StartCheckoutEndpointTests.cs:23`). |
| Reply-routing (`ReplyTo`)? | **Ikke testet som routing.** `replyTo = "order.checkout.replies"` sættes i request-envelopen (`InventoryCheckoutMessagingTests.cs:128`, `InventoryCheckoutHandlerTests.cs:65`), men ingen test asserter, at replyet publiceres til den kø. Kønavnene asserteres kun på request-siden i Order (`CheckoutQueues.Basket/Catalog/Inventory`, fx `CheckoutProcessManagerTests.cs:173`, `:255`, `:400`). |
| Correlation/causation? | **Ja, på logikniveau.** Inventory: `CheckoutId`, `CorrelationId` og `CausationId == request.MessageId` på hvert reply (`InventoryCheckoutMessagingTests.cs:134-137`, `InventoryCheckoutHandlerTests.cs:32-34`). Manglende CorrelationId afvises (`InventoryCheckoutHandlerTests.cs:50-57`). Order: forkert/gammel correlation ignoreres (`CheckoutProcessManagerTests.cs:205`, `:300`, `:447`, `:568`), og `ExpectedCorrelationId` sættes til den sendte (`:183`, `:262`, `:409`). |
| Idempotens/replay af beskeder? | Ja (Inventory): replay af reject giver identisk payload (`InventoryCheckoutMessagingTests.cs:57-59`). Dobbelt release er OK (`:71-72`). Sen reserve efter release afvises (`:75-77`). |
| Rigtig RabbitMQ i nogen test? | **Ikke fundet i koden** (ingen RabbitMQ.Client-brug og ingen Testcontainers i tests). |
| Contract tests mellem services (Orders payload vs. Basket/Catalog/Inventory DTO'er)? | **Ikke fundet i koden.** Hver service har sin egen `CheckoutMessageEnvelope` (Order: `OrderService.api.Messages`. Inventory: `InventoryService.api.Messages`, importeret i `InventoryCheckoutMessagingTests.cs:5`), og ingen test sammenligner dem. Orders Inventory-DTO'er (`src/OrderService.api/Messages/Inventory/*.cs`, fx `ReserveStockPayload.cs:5-6` `OrderId`, `Items`, og `StockLineDto.cs:5-6` `CatalogItemId`, `Quantity`) bruges ikke i Inventorys tests. Inventorys messaging-test hårdkoder feltnavnene `orderId/items/catalogItemId/quantity` (`InventoryCheckoutMessagingTests.cs:22`), som tilfældigvis matcher. Det er en implicit, manuelt vedligeholdt kontrakt. Basket- og Catalog-siden af messaging har **ingen** tests. |

---

## 10. Tests af gammel monolit-kode (punkt 5)

- **Stadig relevant, fordi strangler-mønstret holder monolitten kørende:** Web bruger stadig monolittens checkout, når `CheckoutService:UseOrderService` er false (`src/Web/Pages/Basket/Checkout.cshtml.cs:78`, `:84`), og "Mine ordrer" bruger stadig MediatR-handlerne, når flaget er false (`src/Web/Controllers/OrderController.cs:41`, `:64`). Derfor tester `UnitTests/MediatorHandlers/*`, `UnitTests/ApplicationCore/*`, `FunctionalTests/*` og `IntegrationTests/Repositories/*` stadig kode, der kører.
- **Men de dækker den "gamle vej":**
  - `FunctionalTests/Web/Pages/Basket/CheckoutTest.cs` tester monolittens egen ordreoprettelse i den delte `CatalogContext`, ikke den nye saga.
  - `IntegrationTests/Repositories/*` tester `EfRepository<Basket>`/`EfRepository<Order>` på den delte `CatalogContext` (`SetQuantities.cs:24-25`, `GetById.cs:24-25`), som er netop den kobling, database-per-service skal bryde.
  - `PublicApiIntegrationTests` tester monolittens PublicApi-katalogendpoints. Gatewayen kører Catalog til `catalog-service`, når flaget er true (`tests/ApiGateway.Tests/ServiceRoutingTests.cs:34-35`).
- **Død testkode:** `tests/FunctionalTests/PublicApi/AuthEndpoints/AuthenticateEndpoint.cs:1-43` er helt udkommenteret. `TestApiApplication` (`tests/FunctionalTests/PublicApi/ApiTestFixture.cs:12`) bruges derfor ikke af nogen aktiv test (grep finder kun den udkommenterede reference på `AuthenticateEndpoint.cs:13`).
- **Dubletter:**
  - `tests/FunctionalTests/Web/Pages/HomePageOnGet.cs:17-26` og `tests/FunctionalTests/Web/Controllers/CatalogControllerIndex.cs:18-27` er identiske.
  - `tests/OrderService.Tests/Entities/OrderTotalTests.cs` er kopieret fra `tests/UnitTests/ApplicationCore/Entities/OrderTests/OrderTotal.cs`. Det er logisk, fordi Order-domænet er kopieret ud i OrderService, men det viser duplikeret domænelogik.
  - Ligeledes har `OrderService.Tests/Builders/*` paralleller i `UnitTests/Builders/*`.
- Usikker: om de arvede FunctionalTests stadig passerer efter gruppens ændringer i Web. De er ikke kørt (jf. reglen). Det kan afgøres ved at se CI-loggen fra dotnet.yml.

---

## 11. CI (punkt 9) — `.github/workflows/*.yml`

| Workflow | Trigger | Runner | `dotnet test`-kommando | Hvilke testprojekter |
|---|---|---|---|---|
| `dotnet.yml` | push og PR til main (`:3-7`) | windows-latest (`:20`), SDK 8.0.x og 10.0.x (`:26-28`) | `:34` `dotnet test ${{ env.SOLUTION }} --no-build --configuration Release --verbosity normal` med `SOLUTION: eShopOnWeb.sln` (`:13`) | **Alle 8.** `eShopOnWeb.sln` indeholder UnitTests (`:19`), IntegrationTests (`:21`), FunctionalTests (`:23`), PublicApiIntegrationTests (`:43`), OrderService.Tests (`:51`), ApiGateway.Tests (`:55`), InventoryService.Tests (`:59`) og InventoryService.IntegrationTests (`:61`) |
| `gateway.yml` | push og PR med paths `src/ApiGateway/**`, `tests/ApiGateway.Tests/**` m.fl. (`:3-22`) | windows-latest (`:34`) | `:55` `dotnet test ${{ env.TEST_PROJECT }} --configuration Release --no-restore` med `TEST_PROJECT: tests/ApiGateway.Tests/ApiGateway.Tests.csproj` (`:29`) | ApiGateway.Tests |
| `inventory.yml` | push og PR med paths for Inventory og begge testmapper (`:3-22`) | job `build`: ubuntu-latest (`:36`). Job `integration-tests`: windows-latest (`:55`) | `:43` `dotnet test ../../tests/InventoryService.Tests/InventoryService.Tests.csproj --configuration Release` og `:62` `dotnet test ../../tests/IntegrationTests/InventoryService/InventoryService.IntegrationTests.csproj --configuration Release` (step-navn "Test with SQL Server LocalDB" `:61`). Working dir `src/InventoryService.api` (`:32`) | InventoryService.Tests og InventoryService.IntegrationTests. Deploy kræver begge (`:65` `needs: [build, integration-tests]`) |
| `order.yml` | **kun push** til main med paths `src/OrderService.api/**`, `tests/OrderService.Tests/**` (`:3-10`). Ingen pull_request-trigger | ubuntu-latest (`:19`) | `:28` `dotnet test ${{ env.TEST_PROJECT }} --configuration Release` med `TEST_PROJECT: tests/OrderService.Tests/OrderService.Tests.csproj` (`:14`) | OrderService.Tests |
| `basket.yml` | push, paths `src/BasketService.api/**` (`:3-9`) | ubuntu-latest | **Ingen `dotnet test`** (kun Publish `:23` og Deploy) | ingen |
| `catalog.yml` | push (`:3`) | ubuntu-latest | **Ingen `dotnet test`** (kun Publish `:23` og Deploy) | ingen |

- Konsekvens: alle testprojekter køres i CI via `dotnet.yml:34`, inkl. de arvede monolit-tests og Inventory-integrationstests mod LocalDB på Windows-runneren. Usikkert: om LocalDB er tilgængelig og startet på `windows-latest` uden et eksplicit setup-step. Der er intet setup-step i `dotnet.yml` eller `inventory.yml:54-62`, så workflowet forudsætter, at runner-imaget har LocalDB.
- Docker bruges ikke i nogen test-step.

---

## 12. Samlet tabel (punkt 10)

| Projekt | Framework / TFM | Type | Metoder (cases ca.) | Hvad dækkes | Køres i CI? |
|---|---|---|---|---|---|
| ApiGateway.Tests | xUnit / net8.0 | Primært in-process integration (WebApplicationFactory med stubbet YARP-transport). 2 klasser er rene unit tests | 93 (~300) | Strangler-routing pr. feature flag, circuit breaker (open/half-open/isolation), timeouts (504), rate limiting, forwarded headers, startup-validering, swagger-policy, Inventory-ruter | Ja: `gateway.yml:55` og `dotnet.yml:34` |
| FunctionalTests | xUnit / net8.0 | Functional/E2E inden for monolitten (WebApplicationFactory med EF InMemory) | 12 aktive (12). 1 fil udkommenteret | Monolit-UI: forside, login, kurv, monolittens egen checkout, my-orders redirect | Ja: `dotnet.yml:34` |
| IntegrationTests (rod) | xUnit / net8.0 | "Integration" mod EF InMemory | 3 (3) | Monolittens `EfRepository` på delt `CatalogContext` (Basket, Order) | Ja: `dotnet.yml:34` |
| InventoryService.IntegrationTests | xUnit / **net10.0** | In-process integration med **rigtig SQL Server/LocalDB**. 1 test kæder gateway og Inventory | 35 (~61) | HTTP-kontrakt for lager/reservationer, persistens over restart, idempotens, concurrency (RowVersion, parallelle requests), rollback, migrationer, checkout-handler (uden broker), gateway til Inventory | Ja: `inventory.yml:62` og `dotnet.yml:34` |
| InventoryService.Tests | xUnit / **net10.0** | Unit (NSubstitute) | 34 (~54) | `InventoryItem`-invarianter, `StockService` (transaktioner, retry ved concurrency maks. 5), `InventoryCheckoutHandler` (validering, correlation) | Ja: `inventory.yml:43` og `dotnet.yml:34` |
| OrderService.Tests | xUnit / net8.0 | Unit (NSubstitute) | 59 (~74) | Checkout-saga/process manager (alle states og alle reply-typer, kompensation, timeouts, recovery), idempotent StartCheckout, Order-endpoints, specs | Ja: `order.yml:28` (kun push) og `dotnet.yml:34` |
| PublicApiIntegrationTests | **MSTest** / net8.0 | In-process integration (WebApplicationFactory med EF InMemory) | 10 (15) | Monolittens PublicApi: auth, catalog CRUD, paging, 100 parallelle kald | Ja: `dotnet.yml:34` |
| UnitTests | xUnit / net8.0 | Unit (NSubstitute og egne HttpMessageHandler-fakes) | 60 (~71). Heraf 23 nye | Arvet: Basket/Order-entiteter, BasketService, specs, MediatR-handlere, cache-keys. Nyt: Web til OrderService/BasketService-klienter, JWT-claim-service | Ja: `dotnet.yml:34` |
| **I alt** | | | **~306 metoder / ~590 cases** | | |
| (BasketService.api) | – | – | **0** | Ikke fundet i koden | `basket.yml` har ingen test-step |
| (CatalogService.api) | – | – | **0** | Ikke fundet i koden | `catalog.yml` har ingen test-step |

---

## 13. Testpyramiden (punkt 11)

**Hvor ligger projektet?**
- **Bund (unit), bred:** OrderService.Tests (~74), InventoryService.Tests (~54), UnitTests (~71) og rene unit-klasser i ApiGateway.Tests.
- **Midte (integration, in-process), meget bred, faktisk den største enkeltblok:** ApiGateway.Tests (~300 cases via WebApplicationFactory), InventoryService.IntegrationTests (~61, rigtig SQL), PublicApiIntegrationTests (15) og IntegrationTests (3, InMemory).
- **Top (end-to-end):** kun FunctionalTests (12), og de dækker monolitten, ikke microservice-flowet. `InventoryGatewayIntegrationTests` (1 test) er den eneste test, der krydser en servicegrænse (gateway til Inventory), og den kører over HTTP in-process.
- Formen er derfor mere en "diamant/ikon" med tung midte end en klassisk pyramide, primært pga. gatewayens mange host-baserede tests. Toppen for det distribuerede system mangler.

**Største huller (i prioriteret rækkefølge)**
1. **Ingen test af den asynkrone kommunikation i sig selv.** Ingen consumer- eller producer-tests (afsnit 9) og ingen test mod rigtig RabbitMQ (ingen Testcontainers). Kø-topologi, dead-letter (`CheckoutQueues.cs:17-18`), publisher confirms (`ICheckoutRequestProducer.cs:7`), ack/nack og redelivery er utestet.
2. **Ingen contract tests.** Order, Basket, Catalog og Inventory har hver deres envelope- og payload-typer, og intet verificerer, at de matcher. Inventorys test hårdkoder feltnavne, og Basket/Catalog har slet ingen.
3. **Ingen end-to-end checkout på tværs af services** (Web til gateway til OrderService til RabbitMQ til Basket/Catalog/Inventory og tilbage). Sagaen er kun testet med mocket producer (`CheckoutProcessManagerTests.cs:24`). "HappyPath ... ThroughRealMessages" (`:759`) bruger envelope-objekter, ikke en broker.
4. **BasketService.api og CatalogService.api har 0 tests**, hverken unit, integration eller messaging, og deres CI-workflows kører ingen tests.
5. **OrderService har ingen DB-integrationstests.** EF-mapping, migrationer, `CheckoutProcess`-persistens, unikke constraints for idempotency-key og concurrency i OrderService er utestede (alle repos er NSubstitute). Det står i kontrast til Inventory, som har det.
6. **`CheckoutDeadlineWorker` er utestet** (grep: ingen hits i tests). `CancelAsync` og `ExpiredCheckoutsSpec` er testet hver for sig, men ikke workeren, der binder dem sammen. OrderService bruger `DateTimeOffset.UtcNow` direkte (`CheckoutDeadlineWorker.cs:46`, `CheckoutProcessManager.cs:423`, `:639`) i stedet for `TimeProvider`, så tid er svær at fake. Gatewayen bruger derimod `FakeTimeProvider`.
7. **Ingen HTTP-integrationstest af OrderService' endpoints** (de kaldes direkte, `StartCheckoutEndpointTests.cs:57`). Routing, model binding af `Idempotency-Key`-header og statuskoder over HTTP er derfor ikke verificeret.
8. Arvede monolit-tests tester den "gamle vej" (afsnit 10), og der er ingen test, der kører Web med `UseOrderService = true`.

---

## 14. Bedste uddrag til eksamensslides (punkt 12)

1. **Saga/kompensation i én test:** `tests/OrderService.Tests/Services/CheckoutProcessManagerTests.cs:634-652` (`FailureTrack_ReleasesStockThenBasketInThatOrderAndEndsInFailed`). Viser process-manager-mønsteret med kompenserende handlinger i fast rækkefølge: `ReserveStock`, `ConfirmStockReservation`, `ReleaseStockReservation`, `ReleaseBasketCheckout`, og at `CompleteBasketCheckout` aldrig sendes. Kan suppleres med happy path `:758-784`.
2. **Correlation beskytter mod sene svar (race):** `tests/OrderService.Tests/Services/CheckoutProcessManagerTests.cs:567-583` (`Cancel_LateReplyFromBeforeTheCancellation_IsIgnored`). Efter timeout/cancel ignoreres et sent `StockReservationConfirmed` med gammel CorrelationId. Det viser, hvorfor asynkron request/reply kræver correlation.
3. **Circuit breaker med fake ur:** `tests/ApiGateway.Tests/InventoryGatewayTests.cs:84-137` (`Inventory_outage_is_isolated_and_forwarding_recovers`). Inventory fejler og kredsløbet åbner (503 `circuit_open` med Retry-After). Catalog, Basket og Order påvirkes ikke (isolation). `clock.Advance(11s)` giver recovery. Alternativt den kortere `tests/ApiGateway.Tests/CircuitBreakerHttpTests.cs:12-69`.
4. **Strangler-routing pr. feature flag:** `tests/ApiGateway.Tests/ServiceRoutingTests.cs:12-54`. Alle 16 kombinationer af `UseCatalog/Basket/Order/InventoryService`. Catalog falder tilbage til `monolith-api`, og de andre giver "disabled" problem details. Viser Strangler Pattern i én test.
5. **Rigtig database og concurrency:** `tests/IntegrationTests/InventoryService/InventoryConcurrencyTests.cs:54-83` (`StaleStockUpdateOrDelete_IsRejectedWithoutLosingCommittedStock`). To samtidige læsninger, den første committer, og den anden får `InventoryConcurrencyException` (optimistisk concurrency med RowVersion på SQL Server). Alternativt `tests/IntegrationTests/InventoryService/InventoryReservationTests.cs:118-127` (to ordrer om sidste enhed: én 201 og én 409).
6. Bonus (messaging-kontrakt uden broker): `tests/IntegrationTests/InventoryService/InventoryCheckoutMessagingTests.cs:121-139` (`SendAsync`-hjælperen). Den viser envelope-felterne i camelCase og assertion af CheckoutId/CorrelationId/CausationId. Det er godt til at forklare envelope-designet og samtidig ærligt vise, at RabbitMQ-laget er skåret fra (`InventoryApiFactory.cs:43-49`).
