# 00 · Indhold af repoet (kortlægning)

> Formål: En komplet liste over projekter, mapper og vigtige filer i repoet, så resten af rapporten
> kan tjekkes for dækning. Kolonnen **Dækket i** udfyldes i dækningstjekket til sidst (afsnit
> "Dækningstjek" nederst).
>
> Grundlag: `git ls-files` på `main` (commit `9762388`, 17. nov. 2026) + arbejdskopien. To filer har
> ucommittede ændringer i arbejdskopien (kun kommentarer og formatering):
> `src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs` og
> `src/OrderService.api/Producers/CheckoutRequestProducer.cs`. **Alle linjenumre i rapporten
> henviser til arbejdskopien.**

## 1. Overblik i tal

| Projekt | Rolle | .cs-filer | Linjer (ekskl. migrations) | TargetFramework |
|---|---|---|---|---|
| `src/OrderService.api` | Ny service: ordrer + checkout-saga (Process Manager) | 95 | 2383 | net8.0 |
| `src/BasketService.api` | Ny service: kurv | 71 | 1670 | net8.0 |
| `src/CatalogService.api` | Ny service: katalog | 79 | 1858 | net8.0 |
| `src/InventoryService.api` | **Ny** lagerservice (fandtes ikke i eShopOnWeb) | 38 | 1118 | **net10.0** |
| `src/ApiGateway` | YARP API Gateway (strangler-facade) | 14 | 775 | net8.0 |
| `src/Web` | Monolitten: MVC/Razor Pages-butik + Identity | 74 | 3414 | net8.0 (arvet) |
| `src/PublicApi` | Monolittens REST-API (admin) | 35 | 1072 | net8.0 (arvet) |
| `src/BlazorAdmin` | Admin-UI (Blazor WebAssembly) | 21 | 965 | net8.0 (arvet) |
| `src/BlazorShared` | Delte modeller til Blazor | 20 | 290 | net8.0 (arvet) |
| `src/ApplicationCore` | Monolittens domæne og forretningslogik | 40 | 792 | net8.0 (arvet) |
| `src/Infrastructure` | Monolittens data access (EF Core) + Identity | 31 | 595 | net8.0 (arvet) |
| `tests/ApiGateway.Tests` | Tests af gatewayen | 18 | 2986 | net8.0 |
| `tests/OrderService.Tests` | Tests af OrderService | 11 | 1321 | net8.0 |
| `tests/InventoryService.Tests` | Unit tests af Inventory | 3 | 488 | net10.0 |
| `tests/IntegrationTests` | Monolit-repo-tests + undermappe `InventoryService/` (eget csproj) | 9 | 1183 | net8.0 / net10.0 |
| `tests/UnitTests` | Monolittens unit tests + nye ApiClient-tests | 27 | 1463 | net8.0 (arvet) |
| `tests/FunctionalTests` | Monolittens funktionelle tests | 12 | 633 | net8.0 (arvet) |
| `tests/PublicApiIntegrationTests` | PublicApi-tests | 7 | 318 | net8.0 (arvet) |

"Arvet" betyder, at csproj-filen ikke selv angiver `TargetFramework`; den sættes centralt i
`Directory.Packages.props:4` (`<TargetFramework>net8.0</TargetFramework>`).

## 2. Rodniveau (konfiguration og build)

| Fil | Hvad | Dækket i |
|---|---|---|
| `global.json` | SDK-lås: `"version": "10.0.100"`, `rollForward: latestFeature` (NB: CLAUDE.md siger 8.0 – forældet) | |
| `Directory.Packages.props` | Central Package Management: alle NuGet-versioner (RabbitMQ.Client 7.2.2, EF Core 8.0.2, Yarp.ReverseProxy 2.3.0, Polly.Core 8.9.0, Microsoft.FeatureManagement 4.3.0, xunit 2.7.0, NSubstitute 5.1.0 …) | |
| `eShopOnWeb.sln` | Hovedløsning med alle projekter inkl. de nye services og tests | |
| `Everything.sln` | Original eShopOnWeb-løsning (kun monolit-projekter) | |
| `docker-compose.yml`, `docker-compose.override.yml`, `docker-compose.dcproj` | Original eShopOnWeb compose (Web, PublicApi, SQL Server) | |
| `docker-compose.rabbitmq.yml` | Lokal RabbitMQ-broker med management UI | |
| `.dockerignore`, `.editorconfig`, `.gitattributes`, `.gitignore` | Repo-standardfiler | |
| `azure.yaml` + `infra/` | Azure Developer CLI (azd) + Bicep fra original eShopOnWeb | |
| `CodeCoverage.runsettings` | Indstillinger for kodedækning | |
| `README.md` | Projektets README | |
| `.devcontainer/`, `.vscode/` | Dev container og VS Code-opsætning | |
| `LICENSE` | MIT-licens fra eShopOnWeb | |

## 3. CI/CD – `.github/workflows/`

| Fil | Service | Dækket i |
|---|---|---|
| `.github/workflows/dotnet.yml` | Monolitten (Web) | |
| `.github/workflows/order.yml` | OrderService | |
| `.github/workflows/basket.yml` | BasketService | |
| `.github/workflows/catalog.yml` | CatalogService | |
| `.github/workflows/inventory.yml` | InventoryService | |
| `.github/workflows/gateway.yml` | ApiGateway | |

## 4. Infrastruktur – `infra/`

| Fil | Hvad | Dækket i |
|---|---|---|
| `infra/main.bicep`, `infra/main.parameters.json`, `infra/abbreviations.json` | Bicep-skabelon (fra original eShopOnWeb) | |
| `infra/core/host/appservice.bicep`, `appserviceplan.bicep` | App Service + plan | |
| `infra/core/database/sqlserver/sqlserver.bicep` | Azure SQL | |
| `infra/core/security/keyvault.bicep`, `keyvault-access.bicep` | Key Vault | |

## 5. Dokumentation – `docs/`

| Fil | Hvad | Dækket i |
|---|---|---|
| `docs/adr/0001-gateway-circuit-breaker.md` | Architecture Decision Record om gatewayens circuit breaker | |
| `docs/CheckoutFlowAndTriggers.docx`, `docs/CheckoutImplementationPlan.docx` | Gruppens checkout-plan (Word) | |
| `docs/CreateOrder.drawio`, `docs/er-diagram.md`, `docs/images/ER_diagram.png` | Diagrammer (ikke alle committet) | |
| `docs/status.md` | Lokal statusfil (i `.gitignore`) | |
| `src/ApiGateway/README.md`, `src/InventoryService.api/README.md`, `src/PublicApi/README.md`, `tests/ApiGateway.Tests/README.md` | README'er pr. projekt | |

## 6. OrderService – `src/OrderService.api/`

| Mappe / fil | Indhold | Dækket i |
|---|---|---|
| `Program.cs` | DI, RabbitMQ-forbindelse, hosted services, migration ved opstart | |
| `Services/CheckoutProcessManager.cs` | **Process Manager** for checkout-sagaen | |
| `Consumers/OrderCheckoutReplyConsumer.cs` | Lytter på `order.checkout.replies`, DLX-opsætning, ack/nack | |
| `Producers/CheckoutRequestProducer.cs` | Sender requests i kuvert, publisher confirms, persistent | |
| `Workers/CheckoutDeadlineWorker.cs` | Timeout/deadline og afstemning af lagerfrigivelse | |
| `Messages/CheckoutMessageEnvelope.cs`, `Messages/CheckoutQueues.cs` | Kuvert og kønavne | |
| `Messages/Basket/*` (8), `Messages/Catalog/*` (4), `Messages/Inventory/*` (11) | Payload-DTO'er (requests og replies) | |
| `Entities/OrderAggregate/*` | `Order`, `OrderItem`, `Address`, `CatalogItemOrdered`, `OrderStatus`, `CheckoutProcess`, `CheckoutLine`, `CheckoutState` | |
| `Endpoints/OrderEndpoints/*` | `StartCheckoutEndpoint`, `GetCheckoutStatusEndpoint`, `OrderGetByIdEndpoint`, `OrderListByBuyerEndpoint` + DTO'er | |
| `Endpoints/HealthEndpoints/HealthEndpoint.cs` | Health endpoint | |
| `Data/OrderDbContext.cs`, `Data/Config/*`, `Data/EfRepository.cs`, `Data/OrderContextSeed.cs` | EF Core, konfiguration, repository, seed | |
| `Specifications/*` (7) | Ardalis-specifications (forespørgsler) | |
| `Interfaces/*` | `ICheckoutRequestProducer`, repositories | |
| `Migrations/*` (9 migrations) | Fra `InitialCreate` til `AddStockReleaseRecovery` | |
| `appsettings.json`, `OrderService.api.csproj` | Konfiguration, pakker | |

## 7. BasketService – `src/BasketService.api/`

| Mappe / fil | Indhold | Dækket i |
|---|---|---|
| `Program.cs` | DI, RabbitMQ, hosted services | |
| `Endpoints/BasketEndpoints.cs` | HTTP-endpoints | |
| `Messaging/Consumers/BasketRabbitMqMessageConsumer.cs` | Kø `basket.messages` (ensrettede beskeder) | |
| `Messaging/Consumers/BasketRabbitMqRequestConsumer.cs` | Kø `basket.requests` (request/reply) | |
| `Messaging/Processors`, `Registry`, `Deserialization`, `Handlers`, `Handlers/Adapters`, `Producers`, `Serialization`, `Context` | Beskedpipeline (dispatcher, handlers, reply) | |
| `Messaging/Envelopes/*` | `BasketMessageEnvelope`, `BasketReplyEnvelope`, `PayloadAsStringConverter` | |
| `Messaging/Messages/*` (8), `Messaging/Replies/*` (5) | Beskedtyper og replies | |
| `Entities/*`, `Data/*`, `Services/BasketService.cs`, `Specifications/*`, `Requests/*` | Domæne, EF Core, forretningslogik | |
| `Interfaces/*` (16) | Abstraktioner | |
| `Migrations/*` | `InitialCreate` | |
| `appsettings.json`, `BasketService.api.http` | Konfiguration, HTTP-testfil | |

## 8. CatalogService – `src/CatalogService.api/`

| Mappe / fil | Indhold | Dækket i |
|---|---|---|
| `Program.cs` | DI, RabbitMQ, hosted services | |
| `EndPoints/CatalogItemEndpoints/*`, `CatalogBrandEndpoints/*`, `CatalogTypeEndpoints/*` | HTTP-endpoints (kopieret/tilpasset fra PublicApi) | |
| `Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs` | Kø `catalog.requests` | |
| `Messaging/*` (Processor, Registry, Deserialization, Dispatcher, Handlers, Producers, Envelopes, Replies, Serialization, Context) | Beskedpipeline | |
| `Entities/*`, `Data/*`, `Services/*`, `Specification/*`, `DTOs/*`, `MappingProfile.cs` | Domæne og data | |
| `Interfaces/*` (16), `Exceptions/*`, `Logging/*` | | |
| `Migrations/*`, `images/products/*` | Migration + produktbilleder | |
| `appsettings.json`, `CatalogService.api.http` | | |

## 9. InventoryService – `src/InventoryService.api/`

| Mappe / fil | Indhold | Dækket i |
|---|---|---|
| `Program.cs`, `README.md`, `InventoryService.api.csproj` (net10.0) | Opstart og dokumentation | |
| `Consumers/InventoryCheckoutRequestConsumer.cs` | Kø `inventory.requests` | |
| `Producers/InventoryCheckoutReplyProducer.cs` | Replies til Order | |
| `Services/InventoryCheckoutHandler.cs`, `Services/StockService.cs`, `Services/InventoryConflictException.cs` | Forretningslogik for reservationer | |
| `Messages/CheckoutMessageEnvelope.cs`, `Messages/CheckoutQueues.cs` | Kuvert og kønavne (egen kopi) | |
| `Entities/*` | `InventoryItem`, `StockReservation`, `ReservationItem` | |
| `Endpoints/InventoryEndpoints.cs`, `Models/Requests/*`, `Models/Responses/*` | HTTP-endpoints | |
| `Repositories/*` (DbContext, repository, registrering, 5 migrations) | Data | |
| `Interfaces/*` | `IInventoryRepository`, `IInventoryTransaction`, `IStockService`, `InventoryConcurrencyException` | |

## 10. ApiGateway – `src/ApiGateway/`

| Mappe / fil | Indhold | Dækket i |
|---|---|---|
| `Program.cs`, `appsettings*.json` (3) | YARP-routes og clusters pr. miljø | |
| `ServiceRouteMetadata.cs`, `ServiceRoutingFilter.cs`, `ServiceRoutingSelection.cs`, `Middleware/ServiceToggleMiddleware.cs` | Strangler-toggles (monolit vs. ny service) | |
| `Middleware/GatewayCircuitBreakerMiddleware.cs`, `Resilience/*` (4) | Circuit breaker | |
| `Middleware/ProxyTimeoutMiddleware.cs` | Timeout | |
| `Extensions/GatewayRateLimitingExtensions.cs`, `Extensions/GatewayForwardedHeadersExtensions.cs` | Rate limiting, forwarded headers | |
| `BackendWarmup.cs` | Opvarmning af backends | |
| `Dockerfile`, `README.md` | | |

## 11. Monolitten

| Projekt / mappe | Indhold | Dækket i |
|---|---|---|
| `src/Web/Program.cs`, `Configuration/*` (inkl. `CheckoutServiceSettings.cs`) | Opstart, DI, feature-indstillinger | |
| `src/Web/Services/BasketApiClient.cs`, `CheckoutApiClient.cs`, `OrderApiClient.cs` + `Interfaces/I*ApiClient.cs` | **Broer** fra monolitten til de nye services | |
| `src/Web/Pages/Basket/*` (Index, Checkout, CheckoutProcessing, Success) | Kurv- og checkout-sider | |
| `src/Web/Controllers/OrderController.cs`, `Features/MyOrders/*`, `Features/OrderDetails/*` | "Mine ordrer" | |
| `src/Web/HealthChecks/*` | Health checks | |
| `src/Web/ViewModels/*` (inkl. `BasketBridgeViewModels.cs`, `CheckoutViewModels.cs`) | View-modeller | |
| `src/Web/Areas/Identity/*`, `Controllers/ManageController.cs`, `UserController.cs` | Login/brugere (Identity) | |
| `src/Web/key-768c1632-….xml` | Data Protection-nøglefil (committet) | |
| `src/Web/appsettings*.json` (4), `Dockerfile` | | |
| `src/PublicApi/*` | Original admin-REST-API (JWT) | |
| `src/BlazorAdmin/*` (inkl. `Services/InventoryStockService.cs`), `src/BlazorShared/*` | Admin-UI | |
| `src/ApplicationCore/*` | Domæne (Basket, Order, Catalog, Buyer), services, specifications | |
| `src/Infrastructure/Data/*` (CatalogContext, Config, 3 migrations), `Identity/*` | `CatalogDb` + `Identity`-db | |

## 12. Tests

| Projekt | Filer | Dækket i |
|---|---|---|
| `tests/OrderService.Tests` | `Services/CheckoutProcessManagerTests.cs`, `Endpoints/*` (3), `Entities/OrderTotalTests.cs`, `Specifications/*` (3), `Builders/*`, `Helpers/*` | |
| `tests/ApiGateway.Tests` | 16 testfiler + `Support/GatewayFactory.cs` + README | |
| `tests/InventoryService.Tests` | `InventoryCheckoutHandlerTests.cs`, `InventoryItemTests.cs`, `StockServiceTests.cs` | |
| `tests/IntegrationTests/InventoryService` | `InventoryApiFactory.cs`, `InventoryApiTests.cs`, `InventoryCheckoutMessagingTests.cs`, `InventoryConcurrencyTests.cs`, `InventoryGatewayIntegrationTests.cs`, `InventoryReservationTests.cs` | |
| `tests/IntegrationTests/Repositories` | Monolittens repository-tests | |
| `tests/UnitTests` | Monolittens tests + `Web/Services/BasketApiClientTests.cs`, `CheckoutApiClientTests.cs`, `OrderApiClientTests.cs` | |
| `tests/FunctionalTests` | Monolittens funktionelle tests (Web + PublicApi) | |
| `tests/PublicApiIntegrationTests` | PublicApi-tests | |

## Dækningstjek

Kolonnen "Dækket i" i tabellerne ovenfor er samlet her for overskuelighedens skyld. ✅ = dækket med
fil:linje; ◐ = nævnt/kort beskrevet; ✗ = ikke dækket (begrundelse).

| Område / fil | Dækket i | Status |
|---|---|---|
| `global.json`, `Directory.Packages.props` | 01 §1.4, 07 §7.6, 14 §14.10 | ✅ |
| `eShopOnWeb.sln`, `Everything.sln` | 01 §1.5 | ◐ |
| `docker-compose.yml`, `.override.yml`, `.dcproj`, `.dockerignore` | 07 §7.5 | ✅ |
| `docker-compose.rabbitmq.yml` | 01 §1.4, 04 §4.11, 07 §7.5, 09 §9.1 | ✅ |
| `azure.yaml`, `infra/**` | 07 §7.4 | ✅ |
| `.devcontainer/` | 07 §7.6 | ◐ |
| `.vscode/` | – | ✗ Kun Web-opsætning fra originalen (`_arbejdsnoter/cicd.md` D.7); uden betydning for arkitekturen |
| `.editorconfig`, `.gitattributes`, `CodeCoverage.runsettings`, `LICENSE` | – | ✗ Standardfiler uden arkitekturbetydning |
| `README.md` | 14 §14.11 | ◐ |
| `.github/workflows/*.yml` (6) | 07 §7.1–7.2, 08 §8.1 | ✅ |
| `docs/adr/0001-gateway-circuit-breaker.md` | 2.5.4, 14 §14.7 | ✅ |
| `docs/*.docx` (checkout-plan) | 14 §14.6 | ◐ Ikke læst (Word); nævnt via `docs/status.md` |
| `docs/er-diagram.md`, `docs/CreateOrder.drawio` | 14 §14.8 | ◐ |
| `docs/status.md` (lokal) | brugt som kilde for drift/beslutninger, markeret "ifølge docs/status.md" | ◐ |
| **OrderService** – alle mapper | 02 §2.1, 03, 04, 05 | ✅ |
| OrderService `Migrations/` | 02 §2.1.5 | ✅ |
| **BasketService** – alle mapper | 02 §2.2, 03 §3.3, 04, 05 | ✅ |
| **CatalogService** – alle mapper | 02 §2.3, 03 §3.3.5, 04, 05 | ✅ |
| CatalogService `images/products/` | 02 §2.3.2 | ◐ |
| **InventoryService** – alle mapper inkl. README | 02 §2.4, 03 §3.3.6–3.3.7, 04, 05 | ✅ |
| **ApiGateway** – alle filer inkl. Dockerfile og README | 02 §2.5, 05, 07 §7.5, 10 | ✅ |
| `ServiceRouteMetadata.cs`, `GatewayForwardedHeadersExtensions.cs` | 02 §2.5.3, 05 [I] | ◐ (detaljer i `_arbejdsnoter/gateway.md` §1.3, §5.3) |
| Web: Program, Configuration, broer, checkout-sider, OrderController, HealthChecks | 02 §2.6, 03 §3.2 og §3.4, 10 §10.3 | ✅ |
| Web: `key-…xml` | 02 §2.6.5, 09 §9.2 | ✅ |
| Web: Areas/Identity, ManageController, UserController | 03 §3.4.5, 09 §9.3 | ◐ |
| Web: ViewModels, Views, wwwroot | – | ✗ UI uden integrationsbetydning (undtagen `CheckoutProcessing.cshtml`, dækket i 03) |
| PublicApi | 02 §2.6.4, 09 §9.3 | ✅ |
| BlazorAdmin (inkl. `InventoryStockService`) | 02 §2.6.4, 03 §3.4.3–3.4.4 | ✅ |
| BlazorShared | 02 §2.6 (indirekte via `BaseUrlConfiguration`) | ◐ |
| ApplicationCore | 02 §2.6.3, 03 §3.4.1, 14 §14.13 | ✅ |
| Infrastructure (Data, Identity) | 02 §2.6.3, 09 §9.2–9.3 | ✅ |
| `tests/OrderService.Tests` | 08 §8.2.1 | ✅ |
| `tests/ApiGateway.Tests` (+ README) | 08 §8.2.3 | ✅ |
| `tests/InventoryService.Tests` | 08 §8.1 | ✅ |
| `tests/IntegrationTests/InventoryService` | 08 §8.2.2 | ✅ |
| `tests/IntegrationTests/Repositories`, `FunctionalTests`, `PublicApiIntegrationTests` | 08 §8.1 | ◐ (arvede monolit-tests) |
| `tests/UnitTests` (inkl. nye ApiClient-tests) | 08 §8.2.4 | ✅ |

**Resultat:** Alle services, al messaging-kode, alle workflows, Docker- og infra-filer og alle
testprojekter er dækket. Ikke dækket er kun UI-filer (views, CSS, wwwroot), editor-/licensfiler og
`.vscode`, som ikke har betydning for arkitekturen eller integrationen. Manglerne fundet under tjekket
(Andet vigtigt: ADR, ER-diagram, README, docx-planen) er tilføjet i `14_andet_vigtigt.md`.
