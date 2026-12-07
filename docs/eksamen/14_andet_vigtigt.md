# 14 · Andet vigtigt, du ikke spurgte om

> Ting fundet under gennemgangen, som ikke står i opgavelisten, men som eksaminator kan spørge til –
> eller som er gode at bringe op selv.

## 14.1 Asynchronous Request-Reply over HTTP (202 + polling)

Start af checkout er hverken ren synkron HTTP eller ren messaging, men mønstret **Asynchronous
Request-Reply** (kendt fra Azure Architecture Center): `POST` svarer straks **202 Accepted** med en
`Location`/`StatusUrl` (`src/OrderService.api/Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs:62-71`),
og klienten poller `GET api/orders/checkouts/{id}` (`GetCheckoutStatusEndpoint.cs:52-57`; JavaScript i
`src/Web/Pages/Basket/CheckoutProcessing.cshtml:52-74`). Det er broen mellem en synkron bruger og en
asynkron saga. God pointe til spørgsmål 5 (synkron vs. asynkron).

## 14.2 `Idempotency-Key` som HTTP-header

Web genererer nøglen, når siden vises (`src/Web/Pages/Basket/Checkout.cshtml.cs:60`), og genbruger den
ved genforsøg (`:154`). Order bruger den som `CheckoutId` og afgør med `IsSameRequest`, om det er et
genforsøg eller en konflikt (`CheckoutProcess.cs:49-58`). Mønstret er det samme som betalings-API'er
(fx Stripe) bruger, og det er klientsiden af en Idempotent Receiver.

## 14.3 Tombstone mod "sen reservation"

Hvis `ReleaseStockReservation` kommer før `ReserveStock` (fx fordi Order annullerede, før reservationen
nåede frem), gemmer Inventory en tom reservation med status `Released`
(`src/InventoryService.api/Services/StockService.cs:152-159`, `Entities/StockReservation.cs:35-39`). En
senere `ReserveStock` for samme ordre afvises med `ReservationReleased`
(`InventoryCheckoutHandler.cs:78-80`). Det løser et klassisk problem med beskeder, der kommer i forkert
rækkefølge – uden en Resequencer. Testet i `tests/IntegrationTests/InventoryService/InventoryCheckoutMessagingTests.cs:66`.

## 14.4 Optimistisk concurrency (RowVersion) – to steder

- Order: `CheckoutProcess.RowVersion` (`Data/Config/CheckoutProcessConfiguration.cs:22`) beskytter mod,
  at reply-consumeren og deadline-workeren ændrer samme checkout samtidig.
- Inventory: `RowVersion` på lager og reservation (`Repositories/InventoryDbContext.cs:23`, `:33`) +
  automatisk retry op til 5 gange (`StockService.cs:204-223`).

Det er **ikke** et EIP-pattern, men det er grundlaget for at kunne køre flere instanser (Competing
Consumers) uden lost updates.

## 14.5 Azure Free F1: apps sover – og en kø vækker dem ikke

Ifølge `docs/status.md` kører alle apps på **Free F1** uden Always On. En consumer (`BackgroundService`)
kører kun, mens appen er vågen, og RabbitMQ kan ikke vække en sovende App Service. Konsekvens: en
request kan ligge i `basket.requests`, indtil nogen kalder BasketService over HTTP. Det er netop her,
**Guaranteed Delivery** (durable + persistent) gør en forskel – beskeden venter – og det forklarer
gatewayens `BackendWarmup` (`src/ApiGateway/BackendWarmup.cs:13-39`), der sender én GET til hver backend,
når gatewayen starter. Godt eksempel på, at driftsmiljøet påvirker integrationsdesignet.

## 14.6 Orkestrering valgt frem for koreografi – og hvorfor

Gruppen overvejede to modeller (`docs/status.md`, afsnit 3): **model A** (Order som Process Manager,
valgt 2026-11-04) og **model B** (Basket starter, services reagerer på events). Argumenterne:

| | Orkestrering (valgt) | Koreografi (fravalgt) |
|---|---|---|
| Overblik | Hele flowet ét sted (`CheckoutProcessManager`) | Spredt over services |
| Fejlhåndtering/kompensation | Central, eksplicit tilstand | Hver service skal kende fejlsporet |
| Kobling | Order kender kønavne og kontrakter for tre services | Løsere – services kender kun events |
| Single point of failure | Order | Ingen central |
| Test | Én tilstandsmaskine at teste (36 testmetoder) | Svært at teste helheden |

Gruppens plan-dokumenter ligger i `docs/CheckoutFlowAndTriggers.docx` og `docs/CheckoutImplementationPlan.docx`
(Word-filer; ikke gennemgået i denne rapport). Planen indeholdt bl.a. semantisk lås på kurven,
outbox/inbox og retries 2/5/15 s – kun det sidste er bygget (i Inventory).

## 14.7 Architecture Decision Record

`docs/adr/0001-gateway-circuit-breaker.md` dokumenterer beslutningen om circuit breaker pr. cluster
(Polly), hvad der tæller som fejl, og hvorfor der **ikke** er retries ("Each permitted request is
forwarded once", `:56`). Status står stadig som "Proposed, pending PR review" (`:3`), selv om koden er
merget. ADR'er er en god praksis at nævne til eksamen (dokumenterede designvalg).

## 14.8 ER-diagram for hele løsningen

`docs/er-diagram.md` (ikke committet endnu – står som untracked i `git status`) har et Mermaid
ER-diagram over alle services' databaser og pointerer: "Der er **ingen foreign keys på tværs af
services** — kun logiske referencer … via `CatalogItemId`, `BasketId`, `OrderId` og `CheckoutId`, som
holdes konsistente via RabbitMQ-beskeder". Det er et godt slide til database-per-service. Ligeledes
`docs/CreateOrder.drawio` (untracked).

## 14.9 Specification- og Repository-pattern (Ardalis)

Alle services (undtagen Inventory) bruger `Ardalis.Specification` (`EfRepository<T> : RepositoryBase<T>`,
fx `src/OrderService.api/Data/EfRepository.cs:6`) og specifications som
`CheckoutProcessByCheckoutIdSpec` og `ExpiredCheckoutsSpec`. `RepositoryBase.UpdateAsync` kalder
`SaveChangesAsync` – det er derfor, ordre og checkout gemmes i én transaktion (2.1.6). Inventory har
sit eget repository med eksplicit transaktion (`IInventoryTransaction`).

## 14.10 Central Package Management og SDK 10

`Directory.Packages.props` styrer alle NuGet-versioner centralt (`ManagePackageVersionsCentrally`,
`:3`), så services kan ikke "glide" til forskellige versioner af fx `RabbitMQ.Client`. `global.json`
kræver SDK 10.0.100 (`:3`), og Inventory targeter `net10.0` – resten net8.0. Det er et eksempel på
**teknologisk frihed pr. service** (én service kan opgraderes alene), men også på, at fælles build-filer
skaber kobling (alle skal have SDK 10).

## 14.11 README'en er ikke opdateret

`README.md:87-93` lister kun Web, Order og Catalog som App Services; Basket, Inventory og gatewayen
mangler, og lokal kørsel beskriver stadig monolitten (`:188-196`). Gatewayens og Inventorys egne
README'er er derimod grundige (`src/ApiGateway/README.md`, `src/InventoryService.api/README.md`).

## 14.12 Ruleset med Copilot code review

GitHub-rulesettet "PR rules" på `main` kræver 1 review og har `copilot_code_review` (review ved push)
slået til (`gh api …/rulesets`, se 7.7). To commits i PR #101 er lavet af `copilot-swe-agent[bot]`
(CI-hærdning: Windows-runner og `permissions: contents: read` i `dotnet.yml`).

## 14.13 Monolittens kerne er urørt

`src/ApplicationCore`, `src/BlazorShared`, `tests/FunctionalTests` og `tests/PublicApiIntegrationTests`
har **ingen** commits fra gruppen (12.2). Nye services refererer ikke monolittens projekter, og kode er
kopieret i stedet for delt (Catalog). Det er Strangler Fig efter bogen: byg nyt ved siden af, ændr det
gamle mindst muligt, og flyt trafikken med kontakter.
