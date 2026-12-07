# 13 · Opsummering til eksamen

## 13.1 De 10 vigtigste ting, du skal kunne vise i koden

| # | Hvad | Fil:linje | Én sætning, du kan sige |
|---|---|---|---|
| 1 | **Process Manager-løkken** | `src/OrderService.api/Services/CheckoutProcessManager.cs:49-115` | "Hver tilstand har sin handler; en handler sender én request og stopper, og replyet driver sagaen videre." |
| 2 | **Correlation Identifier gemt før afsendelse** | `CheckoutProcessManager.cs:444-456` og tjekket `:201-204` | "Vi gemmer det forventede CorrelationId, før vi sender, og ignorerer alle replies med et andet id." |
| 3 | **Kompensation** ved afvist lager og timeout | `CheckoutProcessManager.cs:289-308` og `CancelAsync` `:125-154` | "Ved fejl går sagaen baglæns: frigiv lager, frigiv kurv, Failed – i omvendt rækkefølge." |
| 4 | **Guaranteed Delivery** (durable + persistent + publisher confirms) | `src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-76` | "Beskeden overlever både at modtageren er nede og at brokeren genstarter, og vi ved, at brokeren har den." |
| 5 | **Dead Letter Channel** og manuel ack/nack | `src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:30-107` | "Ack først efter succes; ved fejl nack uden requeue, så beskeden lander i den døde kø i stedet for en uendelig løkke." |
| 6 | **Deadline-worker** (Process Manager-timer) | `src/OrderService.api/Workers/CheckoutDeadlineWorker.cs:26-97` | "Hvert 10. sekund annulleres checkouts, der har ventet over 2 minutter, og lager-frigivelser afstemmes." |
| 7 | **Idempotent start af checkout** (`Idempotency-Key`, 202 Accepted) | `src/OrderService.api/Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs:34-71` | "Samme nøgle og samme indhold giver samme checkout; klienten får 202 og en status-URL." |
| 8 | **Strangler Fig** i gatewayen (catch-all + flag) | `src/ApiGateway/appsettings.json:140-145`, `src/ApiGateway/ServiceRoutingSelection.cs:9-19`, `ServiceRoutingFilter.cs:18-34` | "Alt, der ikke er skåret ud, går stadig til monolitten; et flag pr. service flytter trafikken." |
| 9 | **Circuit Breaker** pr. cluster | `src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs:28-75` + `Middleware/GatewayCircuitBreakerMiddleware.cs:27-79` | "Polly åbner kredsen ved ≥ 50 % fejl over 5 kald på 30 s og svarer 503 i 15 s – én kreds pr. backend." |
| 10 | **Idempotent receiver + retry i Inventory** | `src/InventoryService.api/Services/StockService.cs:69-126`, `:204-223`; `Consumers/InventoryCheckoutRequestConsumer.cs:54-99` | "Alle linjer reserveres i én transaktion; samme request igen giver samme svar; tekniske fejl retries efter 2, 5 og 15 s." |

Bonus, hvis der er tid: Baskets beskedpipeline (`src/BasketService.api/Messaging/Processors/BasketMessageProcessor.cs:37-61`
+ `BasketMessageDispatcher.cs:34-55`) som eksempel på Message Dispatcher og Service Activator, og
Webs strangler-kontakt (`src/Web/Pages/Basket/Checkout.cshtml.cs:78-86`).

## 13.2 Tjekliste: filer, du skal have åbne i editoren

> **Før eksamen:** `OrderCheckoutReplyConsumer.cs` og `CheckoutRequestProducer.cs` har ucommittede
> kommentarændringer. Rapportens linjenumre for de to filer gælder arbejdskopien – commit (eller behold)
> ændringerne, så linjerne passer, når du viser koden. På `main` rykker fx ack (`:90`), DLX-argumenterne
> (`:56-68`) og publisher confirms (`:42-46`) sig nogle linjer.

**OrderService (din service – kerne)**
- [ ] `src/OrderService.api/Services/CheckoutProcessManager.cs`
- [ ] `src/OrderService.api/Entities/OrderAggregate/CheckoutProcess.cs` og `CheckoutState.cs`
- [ ] `src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs`
- [ ] `src/OrderService.api/Producers/CheckoutRequestProducer.cs`
- [ ] `src/OrderService.api/Messages/CheckoutQueues.cs` og `CheckoutMessageEnvelope.cs`
- [ ] `src/OrderService.api/Workers/CheckoutDeadlineWorker.cs`
- [ ] `src/OrderService.api/Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs` og `GetCheckoutStatusEndpoint.cs`
- [ ] `src/OrderService.api/Program.cs`

**De andre services**
- [ ] `src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs`
- [ ] `src/BasketService.api/Messaging/Processors/BasketMessageProcessor.cs`
- [ ] `src/BasketService.api/Services/BasketService.cs` (Prepare/Complete, linje 101-150)
- [ ] `src/CatalogService.api/Messaging/Handlers/GetCatalogItemsByIdsHandler.cs`
- [ ] `src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs`
- [ ] `src/InventoryService.api/Services/InventoryCheckoutHandler.cs`
- [ ] `src/InventoryService.api/Services/StockService.cs`

**Gateway**
- [ ] `src/ApiGateway/Program.cs`
- [ ] `src/ApiGateway/appsettings.json` og `appsettings.Production.json`
- [ ] `src/ApiGateway/ServiceRoutingSelection.cs` og `ServiceRoutingFilter.cs`
- [ ] `src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs`
- [ ] `docs/adr/0001-gateway-circuit-breaker.md`

**Monolit-broerne**
- [ ] `src/Web/Pages/Basket/Checkout.cshtml.cs`
- [ ] `src/Web/Pages/Basket/CheckoutProcessing.cshtml` (+ `.cs`)
- [ ] `src/Web/Configuration/ConfigureWebServices.cs`
- [ ] `src/Infrastructure/Data/CatalogContext.cs` ("før"-billedet)

**Test og CI**
- [ ] `tests/OrderService.Tests/Services/CheckoutProcessManagerTests.cs`
- [ ] `tests/IntegrationTests/InventoryService/InventoryConcurrencyTests.cs`
- [ ] `tests/ApiGateway.Tests/ServiceRoutingTests.cs`
- [ ] `.github/workflows/order.yml`, `inventory.yml`, `dotnet.yml`
- [ ] `docker-compose.rabbitmq.yml`

**Klar i browseren/værktøjer**
- [ ] RabbitMQ Management UI (lokalt `http://localhost:15672`) med køerne `basket.requests`,
      `catalog.requests`, `inventory.requests`, `order.checkout.replies`, `order.checkout.replies.dead`
- [ ] Mermaid-diagrammerne fra `01_overblik.md` (arkitektur) og `03_flows.md` (sekvens + tilstande)

## 13.3 Rettelser til det, du troede, du vidste

| Påstand | Status | Rettelse |
|---|---|---|
| OrderService har en `CheckoutProcessManager`, der styrer checkout som orkestreret saga (Process Manager) | ✅ Korrekt | `src/OrderService.api/Services/CheckoutProcessManager.cs:22` |
| Request-Reply med `ReplyTo` og `CorrelationId` (fx `ExpectedCorrelationId`) | ✅ Korrekt | Men Inventory ignorerer `ReplyTo` og sender til en fast kø (`InventoryCheckoutReplyProducer.cs:28`) |
| `CheckoutRequestProducer`, `OrderCheckoutReplyConsumer`, `CheckoutMessageEnvelope` | ✅ Findes | `CheckoutMessageEnvelope` findes i **to** kopier (Order og Inventory); Basket/Catalog har egne kuverter |
| Køer `basket.requests`, `catalog.requests`, `inventory.requests`, `order.checkout.replies`; DLX `eshop.checkout.dead` | ✅ Korrekt | Der er også `basket.messages` (uden afsender), `order.checkout.replies.dead` og `inventory.requests.dead` |
| Retry findes kun i InventoryService | ⚠️ Delvist | Kun Inventory har retry af *beskedbehandling*. Men Order/Basket/Catalog har EF `EnableRetryOnFailure`, seed-retry, og Order har en periodisk afstemning (30 s) |
| Der er ingen outbox | ✅ Korrekt | grep `Outbox`: ikke fundet; README for Inventory nævner det som mangel (`README.md:131`) |
| Én instans pr. service | ✅ Korrekt (ifølge drift) | Koden er forberedt til flere (prefetch 1), undtagen Order |
| En API Gateway, der fungerer som strangler fig og content-based router | ✅ Korrekt | Content-based på path + metode, ikke på body |
| ELK til logging | ❌ **Forkert** | Der findes ingen ELK, Serilog eller OpenTelemetry i repoet (afsnit 10.1) |
| GitHub Actions med ét workflow pr. service og path filters | ✅ Næsten | `dotnet.yml` (Web) har ingen path filter; Basket/Catalog/Order har ingen PR-trigger |
| Trunk-based med beskyttet main | ✅ Delvist | PR + 1 review og ingen force push; men ingen required status checks, og branches lever i dage |
| Deploy til Azure App Service | ✅ Korrekt | Via `azure/webapps-deploy@v3` med publish profiles; ikke containere |
| (CLAUDE.md) .NET 8 SDK, ikke .NET 10 | ❌ Forældet | `global.json:3` = `10.0.100`; Inventory targeter `net10.0` |
