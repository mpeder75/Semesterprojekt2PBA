# 10 · Observability

## 10.1 ELK – findes det?

**Nej. ELK (Elasticsearch, Logstash, Kibana) er ikke sat op nogen steder i repoet.** Der er søgt
(case-insensitivt, hele repoet ekskl. `bin/obj/wwwroot/lib`) efter `Serilog`, `Elastic`,
`Elasticsearch`, `Kibana`, `Logstash`, `OpenTelemetry`, `ApplicationInsights`, `Seq`, `Prometheus`,
`Grafana`:

- `README.md:34` – kun kravteksten (ELK/Prometheus nævnt som eksempel på overvågning).
- `infra/core/host/appservice.bicep` – en parameter, der *kan* sætte `APPLICATIONINSIGHTS_CONNECTION_STRING`,
  men `infra/main.bicep` sender den ikke, og der er ingen App Insights-pakke i nogen csproj.
- `Elastic` i `appservice.bicep` er `minimumElasticInstanceCount` (skalering), ikke Elasticsearch.
- Ingen Serilog-, OpenTelemetry- eller Elastic-pakker i `Directory.Packages.props`.
- Ingen Elasticsearch/Kibana-container i nogen `docker-compose*.yml`.

Hvis du har sagt "ELK til logging", skal det rettes til eksamen: **logging er lokal konsol-logging
pr. service** (standard `Microsoft.Extensions.Logging`), i Azure synlig via App Service-logs
(`docs/status.md`: "Diagnose and solve problems → Application Event Logs", "Log stream kræver App
Service logs"). Central logging (ELK) er et oplagt forbedringspunkt (afsnit 11).

## 10.2 Logging

| Service | Provider/opsætning | Struktureret? | Korrelation i logs |
|---|---|---|---|
| OrderService | Standard; `Default: Information` (`src/OrderService.api/appsettings.json:5-9`) | **Ja** (message templates) | `{CheckoutId}`, `{MessageType}` (`Consumers/OrderCheckoutReplyConsumer.cs:87`); `{MessageId}`, `{CorrelationId}`, `{DeliveryTag}` ved fejl (`:94-95`); `{CheckoutId}` i workeren (`Workers/CheckoutDeadlineWorker.cs:65`, `:90`, `:94`). **Ingen logs i `CheckoutProcessManager`** (ingen `ILogger`, `:33-39`) |
| BasketService | Standard | Ja, undtagen én string-interpolation (`Services/BasketService.cs:62`) | `{MessageId}`, `{CorrelationId}` kun ved fejl (`BasketRabbitMqRequestConsumer.cs:73-74`); `{BasketId}` i Prepare-handleren. `CheckoutId` logges aldrig |
| CatalogService | Standard | Ja | `{MessageId}`, `{CorrelationId}` kun ved fejl (`CatalogRabbitMQRequestConsumer.cs:72-73`) |
| InventoryService | Standard | Ja | `{MessageId}`, `{CheckoutId}` ved retry/fejl (`InventoryCheckoutRequestConsumer.cs:81-95`) |
| ApiGateway | Standard | Ja | `{ClusterId}`, `{TraceId}` (`Middleware/GatewayCircuitBreakerMiddleware.cs:87-93`); tilstandsskift i kredsen (`Resilience/GatewayCircuitBreakerRegistry.cs:53-74`); `traceId` returneres i 503-svaret (`GatewayCircuitBreakerMiddleware.cs:77`) |
| Web | Console (`src/Web/Program.cs:23`) | Ja i ny kode (`{CheckoutId}`, `{BasketId}`, `{StatusCode}`) | `{CheckoutId}` i `CheckoutApiClient.cs:56-57`, `:64`, `:69` |

### Correlation id på tværs af services og beskeder

- **På beskeder: ja.** `CorrelationId` og `CheckoutId` rejser med hver besked (kuvert + AMQP-property,
  `CheckoutRequestProducer.cs:31-32`, `:64`) og kopieres i replies (`InventoryCheckoutHandler.cs:33-35`,
  `BasketReplyEnvelope.cs:19-30`). `CausationId` peger på den udløsende besked.
- **I logs: delvist.** `CheckoutId` er den røde tråd, man kan søge efter i alle services' logs – men
  det logges ikke konsekvent (fx ikke i Basket/Catalog ved succes), og der bruges ingen
  `ILogger.BeginScope(...)`, så EF- og framework-logs kan ikke kobles til en besked.
- **Over HTTP: nej.** Web sender ingen correlation-/trace-header til Order/Basket (eneste ekstra header
  er `Idempotency-Key`, `CheckoutApiClient.cs:34`). ASP.NET Cores `traceparent` (W3C) sendes automatisk
  af `HttpClient`, men ingen service udnytter det (ingen tracing-SDK).

## 10.3 Health checks

| Komponent | Endpoint | Type | Kode |
|---|---|---|---|
| OrderService | `GET /health` | **Deep** (DB via `AddDbContextCheck<OrderDbContext>`); 200/503 | `src/OrderService.api/Program.cs:54`; `Endpoints/HealthEndpoints/HealthEndpoint.cs:12-33` |
| ApiGateway | `GET /health/gateway` | **Shallow liveness** – `{ status = "Running" }`, kalder ingen backends | `src/ApiGateway/Program.cs:101` |
| Web | `/health` (alle), `home_page_health_check`, `api_health_check` | **Deep**: `ApiHealthCheck` henter `{ApiBase}catalog-items` gennem gatewayen og leder efter ".NET Bot Black Sweatshirt"; `HomePageHealthCheck` henter forsiden | `src/Web/HealthChecks/ApiHealthCheck.cs:19-33`; `HomePageHealthCheck.cs:18-34`; `src/Web/Program.cs:89-92` |
| Basket, Catalog, Inventory | – | **Ikke fundet i koden** | grep `HealthCheck` |
| RabbitMQ | – | **Ingen service tjekker broker-forbindelsen** | – |
| RabbitMQ-container lokalt | Docker healthcheck `rabbitmq-diagnostics -q ping` | Container-niveau | `docker-compose.rabbitmq.yml:10-14` |

- **Liveness vs. readiness:** Ingen opdeling (ingen `Predicate`/tags, ingen `/health/live` og
  `/health/ready`).
- **Azure:** `healthCheckPath` findes som parameter i den ubrugte Bicep (`infra/core/host/appservice.bicep`),
  men App Service Health Check er ikke konfigureret i repoet.
- Gatewayen har ingen YARP active/passive health checks; i stedet fungerer **circuit breakeren som
  passiv health-detektion** (åbner ved 5xx/timeouts).

## 10.4 Metrics og tracing

**Ikke fundet i koden.** Ingen OpenTelemetry, ingen Prometheus-endpoint, ingen Application Insights,
ingen `ActivitySource`/`Meter`. Det eneste "metrics-lignende" er:

- Gatewayens logning af kreds-tilstande (`GatewayCircuitBreakerRegistry.cs:53-74`).
- `RecoveryStatus` (`None`/`Retrying`/`NeedsAttention`) på `CheckoutProcess`, som eksponeres i
  statusendpointet (`GetCheckoutStatusEndpoint.cs:31`) – en form for **forretnings-observability**:
  man kan se, hvilke checkouts der kræver manuel opmærksomhed.
- RabbitMQ Management UI (port 15672 lokalt) viser kølængder, consumers og beskeder i DLQ'erne.

## 10.5 Hvad ville jeg tilføje (prioriteret)?

1. **Central struktureret logging** (Serilog → Elasticsearch/Kibana eller Azure Application Insights)
   med `CheckoutId` som fast felt i et log-scope (`BeginScope`) i alle consumers.
2. **Distribueret tracing** med OpenTelemetry; propagér `traceparent` i AMQP-headers, så ét
   checkout kan følges fra Web → Order → RabbitMQ → Basket/Catalog/Inventory.
3. **Health checks i alle services** inkl. RabbitMQ-forbindelse, opdelt i liveness/readiness.
4. **Metrics/alarmer** på DLQ-længde og antal checkouts i `NeedsAttention` eller "hængende"
   tilstande (`ReleasingBasket`, `OrderConfirmedCleanupPending`, se 3.3).
