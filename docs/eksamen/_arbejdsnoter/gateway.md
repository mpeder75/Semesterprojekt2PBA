# Faktanoter: API Gateway (src/ApiGateway) — Semesterprojekt2PBA

Kilde: working tree pr. 2026-12-01. `git status` viser ingen lokale ændringer i `src/ApiGateway` eller
`tests/ApiGateway.Tests`. Alle stier er relative til repo-roden. Linjenumre er fra Read/`cat -n`.
Der er ingen hemmelige værdier i gateway-filerne. CI-hemmeligheden refereres kun ved navn (se §5.9).

---

## 0. Filoversigt

### src/ApiGateway (21 filer, bin/obj ikke medregnet)
| Fil | Linjer | Indhold (én linje) |
|---|---:|---|
| `src/ApiGateway/ApiGateway.csproj` | 14 | Web-SDK, `net8.0`, pakker: Yarp.ReverseProxy, Microsoft.FeatureManagement, Polly.Core (:9-11). |
| `src/ApiGateway/Program.cs` | 106 | Composition root: DI-registreringer, validering, middleware-pipeline, `/health/gateway`, `MapReverseProxy`. |
| `src/ApiGateway/ServiceRouteMetadata.cs` | 24 | Konstanter `Catalog/Basket/Order/Inventory` + `GetService(route)` der læser `Metadata["Service"]`. |
| `src/ApiGateway/ServiceRoutingSelection.cs` | 124 | Læser feature-flags én gang ved opstart, vælger cluster pr. service, validerer destinationer. |
| `src/ApiGateway/ServiceRoutingFilter.cs` | 35 | YARP `IProxyConfigFilter`: omskriver `ClusterId` på routes med service-metadata. |
| `src/ApiGateway/BackendWarmup.cs` | 60 | `BackgroundService` som sender én GET til hver aktiv backend ved opstart (kun på Azure App Service). |
| `src/ApiGateway/Middleware/ServiceToggleMiddleware.cs` | 38 | Returnerer 503 Problem Details for slåede-fra services (Basket/Order/Inventory). |
| `src/ApiGateway/Middleware/GatewayCircuitBreakerMiddleware.cs` | 97 | Pakker forwarding ind i Polly-pipeline pr. cluster; 503 `circuit_open` + Retry-After. |
| `src/ApiGateway/Middleware/ProxyTimeoutMiddleware.cs` | 44 | Normaliserer YARP-annullering pga. route-timeout til 504. |
| `src/ApiGateway/Resilience/GatewayCircuitBreakerOptions.cs` | 11 | Options-klasse for sektionen `CircuitBreaker` med defaults. |
| `src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs` | 82 | Singleton `ResiliencePipelineRegistry<string>`: én Polly circuit breaker pr. cluster-id. |
| `src/ApiGateway/Resilience/ProxyOutcome.cs` | 5 | `record struct ProxyOutcome(bool IsBackendFailure, string Reason)`. |
| `src/ApiGateway/Resilience/ProxyOutcomeClassifier.cs` | 42 | Afgør om et proxy-resultat er en backend-fejl (statuskode + YARP `ForwarderError`). |
| `src/ApiGateway/Extensions/GatewayRateLimitingExtensions.cs` | 58 | Rate limiting-policies `api` og `login` (fixed window, pr. IP). |
| `src/ApiGateway/Extensions/GatewayForwardedHeadersExtensions.cs` | 49 | Behandling af X-Forwarded-For/Proto og hvilke proxies der stoles på. |
| `src/ApiGateway/appsettings.json` | 148 | Fælles: AllowedHosts, flags (alle false), CircuitBreaker, Logging, alle Routes (ingen Clusters). |
| `src/ApiGateway/appsettings.Development.json` | 36 | Kun lokale cluster-destinationer (`local`). |
| `src/ApiGateway/appsettings.Production.json` | 95 | AllowedHosts = Azure-hostname, alle flags true, Host-transform false, Azure-destinationer. |
| `src/ApiGateway/Properties/launchSettings.json` | 11 | Profil `ApiGateway`: Development, `https://localhost:50266;http://localhost:50267`. |
| `src/ApiGateway/Dockerfile` | 26 | Multi-stage: build med SDK 10.0, runtime `aspnet:8.0`, port 8080, non-root `app`. |
| `src/ApiGateway/README.md` | 560 | Udførlig dokumentation (routes, flags, CB, rate limit, timeouts, kørsel, CI, fejlfinding). |

### tests/ApiGateway.Tests (20 filer)
| Fil | Linjer | Indhold |
|---|---:|---|
| `tests/ApiGateway.Tests/ApiGateway.Tests.csproj` | 27 | xUnit, `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Extensions.TimeProvider.Testing`, ProjectReference til gatewayen. |
| `tests/ApiGateway.Tests/AssemblyInfo.cs` | 5 | `DisableTestParallelization = true` (CI-race med flere hosts). |
| `tests/ApiGateway.Tests/Support/GatewayFactory.cs` | 230 | `WebApplicationFactory<Program>` + stub-backend + falsk peer-IP + warmup-stub. |
| `tests/ApiGateway.Tests/README.md` | 111 | Testdokumentation og registrerede kørsler. |
| `BackendWarmupTests.cs` | 82 | Warmup i Azure-tilstand, og ingen warmup lokalt. |
| `CircuitBreakerConfigurationTests.cs` | 73 | Ugyldige/gyldige CB-indstillinger ved opstart. |
| `CircuitBreakerFailurePolicyTests.cs` | 342 | Hvad der tæller (og ikke tæller) som fejl, testet via HTTP. |
| `CircuitBreakerHttpTests.cs` | 216 | Åbning, afvisning uden forwarding, isolation, POST uden retry. |
| `CircuitBreakerRecoveryTests.cs` | 267 | Half-open: recovery-trial, kun én trial, annulleret trial. |
| `ConfigurationTests.cs` | 83 | Læser de rigtige appsettings-filer og tjekker invarianter. |
| `ForwardedHeadersTests.cs` | 92 | Betroede/ikke-betroede proxies og one-hop-grænse. |
| `GatewayCircuitBreakerRegistryTests.cs` | 223 | Ren unit-test af Polly-registret (tærskler, vindue, isolation). |
| `InventoryGatewayTests.cs` | 168 | Inventory-routes, Production-host, outage-isolation, 4xx tæller ikke. |
| `ProductionPolicyTests.cs` | 114 | AllowedHosts, HSTS, backend-Host-header, 503 for manglende legacy-API. |
| `ProxyOutcomeClassifierTests.cs` | 100 | Ren unit-test af klassifikatoren. |
| `ServiceRoutingTests.cs` | 259 | Alle 16 flag-kombinationer, stier, transforms, metadata-routing, health. |
| `StartupValidationTests.cs` | 160 | Fail-fast ved manglende/ugyldige destinationer, ukendt metadata, init-rækkefølge. |
| `SwaggerPolicyTests.cs` | 115 | Swagger 404 uden for Development, forwarding i Development. |
| `TimeoutTests.cs` | 315 | 504 ved route-timeout, bevarelse af backend-fejl, unit-tests af ProxyTimeoutMiddleware. |
| `TrafficControlTests.cs` | 142 | Rate-limit-budgetter, partition pr. IP, forfalskede headers, ugyldige grænser. |

---

## 1. Hvad gatewayen er og gør

- **Teknologi:** ASP.NET Core-app (`Microsoft.NET.Sdk.Web`, `net8.0`) med **YARP** som reverse proxy
  (`src/ApiGateway/ApiGateway.csproj:1,4,9`).
- **Versioner (central package management):** `Yarp.ReverseProxy` **2.3.0** (`Directory.Packages.props:62`),
  `Microsoft.FeatureManagement` **4.3.0** (`:63`), `Polly.Core` **8.9.0** (`:64`).
- **SDK:** `global.json:3-4` låser til `"version": "10.0.100"`, `"rollForward": "latestFeature"`. Bemærk: CLAUDE.md
  siger, at global.json låser til 8.0-serien. Det passer ikke med filen. Gatewayen targeter stadig net8.0.
- README-beskrivelse: "forwards requests to Web, Catalog, Basket, Order and Inventory, and retains local PublicApi
  routes for the monolith fallback. It contains no business database." (`src/ApiGateway/README.md:3-5`).
- YARP sættes op med konfiguration fra `ReverseProxy`-sektionen plus et eget config-filter:
  ```csharp
  // src/ApiGateway/Program.cs:36-38
  builder.Services.AddReverseProxy()
      .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
      .AddConfigFilter<ServiceRoutingFilter>();
  ```
- **Gatewayens egne svar** (det vil sige uden forwarding): `/health/gateway` (`Program.cs:101`), 404 for `/swagger`
  uden for Development (`Program.cs:79-91`), 429 (rate limit), 503 "disabled", 503 `circuit_open`, 504 (timeout),
  400 (forkert Host via AllowedHosts, se `tests/ApiGateway.Tests/ProductionPolicyTests.cs:22-35`).

### 1.1 Middleware-pipeline (rækkefølgen er vigtig)
```csharp
// src/ApiGateway/Program.cs:67-102
var routingSelection = app.Services.GetRequiredService<ServiceRoutingSelection>();
await routingSelection.InitializeAsync();          // :70 — skal ske FØR MapReverseProxy (kommentar :65-66)
app.UseForwardedHeaders();                         // :72
if (app.Environment.IsProduction()) app.UseHsts(); // :74-77
if (!app.Environment.IsDevelopment()) { ... /swagger -> 404 ... }   // :79-91
app.UseRouting();                                  // :93
app.UseRateLimiter();                              // :94
app.UseMiddleware<ServiceToggleMiddleware>();      // :96
app.UseMiddleware<GatewayCircuitBreakerMiddleware>(); // :97
app.UseRequestTimeouts();                          // :98
app.UseMiddleware<ProxyTimeoutMiddleware>();       // :99
app.MapGet("/health/gateway", ...);                // :101
app.MapReverseProxy();                             // :102
```
Konsekvenser af rækkefølgen (dokumenteret i `README.md:160-168` og `docs/adr/0001-gateway-circuit-breaker.md:52-53,92-95`):
- 429 og 503 "disabled" sker **før** circuit breakeren og tæller derfor ikke med i dens regnskab.
- Circuit breakeren gemmer den **oprindelige** klient-token (`context.RequestAborted`,
  `GatewayCircuitBreakerMiddleware.cs:38`), før `UseRequestTimeouts` (:98) kobler sin deadline på. Derfor kan den
  skelne mellem en klient, der afbryder, og en gateway-timeout.
- `ProxyTimeoutMiddleware` ligger **inden i** breakeren. Når breakeren klassificerer resultatet, er en timeout derfor
  allerede omskrevet til 504. Klassifikatoren bruger det: `RequestCanceled when statusCode == 504`
  (`ProxyOutcomeClassifier.cs:32-33`).

### 1.2 Strangler Fig: hvordan gatewayen er "facaden"
- **Facaden:** Alle requests går ind gennem gatewayen. Routes med lavere `Order` vinder ("Lower `Order` values take
  priority", `README.md:79`):
  - Order **-10**: login-POSTs (`appsettings.json:24-49`)
  - Order **-5**: de "kvalte" (udtrukne) service-routes: catalog-items/-brands/-types, orders, inventory, baskets
    (`appsettings.json:50-123`)
  - Order **0**: `public-api` `/api/{**remainder}` → `monolith-api` (legacy PublicApi) (`appsettings.json:124-133`)
    og `public-api-swagger` (`:134-139`)
  - Order **100**: `web` `/{**remainder}` → `monolith-web` (catch-all til monolitten) (`appsettings.json:140-145`)
- Catch-all-routen med Order 100 er selve "strangler"-mekanismen: alt der ikke er flyttet, går stadig til
  monolitten. Nye services "skærer" stier ud med højere prioritet.
- **Feature-flags** (Microsoft.FeatureManagement) styrer, om en udtrukket route går til den nye service eller ej:
  `appsettings.json:3-8` (alle `false`) og `appsettings.Production.json:3-8` (alle `true`).
  Registreres med `builder.Services.AddFeatureManagement();` (`Program.cs:33`).

### 1.3 ServiceRouteMetadata (præcist)
```csharp
// src/ApiGateway/ServiceRouteMetadata.cs:7-23
public const string Catalog = "Catalog"; ... Basket ... Order ... Inventory;
public static string? GetService(RouteConfig? route)
{
    var metadata = route?.Metadata;
    if (metadata is null || !metadata.TryGetValue("Service", out var service)) return null;
    return service;
}
```
- En route er "managed" (styret af flag og circuit breaker), hvis den har `"Metadata": { "Service": "<navn>" }`,
  f.eks. `appsettings.json:52-54`. Uden metadata giver `GetService` `null`, og routen er "untagged".
- Opslaget bliver case-insensitivt, fordi selection-ordbogen bruger `StringComparer.OrdinalIgnoreCase`
  (`ServiceRoutingSelection.cs:66-67`). Det testes i `ServiceRoutingTests.cs:161-182`.

### 1.4 ServiceRoutingSelection (præcist)
- Statisk tabel over service → flag → primær cluster → fallback-cluster:
  ```csharp
  // src/ApiGateway/ServiceRoutingSelection.cs:7-20
  new(ServiceRouteMetadata.Catalog,   "UseCatalogService",   "catalog-service",   "monolith-api"),
  new(ServiceRouteMetadata.Basket,    "UseBasketService",    "basket-service",    null),
  new(ServiceRouteMetadata.Order,     "UseOrderService",     "order-service",     null),
  new(ServiceRouteMetadata.Inventory, "UseInventoryService", "inventory-service", null)
  ```
  Kun Catalog har en fallback til monolitten (PublicApi). Basket, Order og Inventory har ingen fallback. Når de er slået
  fra, får de cluster `null`, og det betyder "disabled".
- `InitializeAsync()` (`:56-99`):
  1. Kaster en fejl, hvis metoden er kaldt før (`:58-62`).
  2. Validerer, at `monolith-web` altid har en gyldig destination (`:64`).
  3. For hver definition: `await _featureManager.IsEnabledAsync(flag)` (`:71-72`). Er flaget slået til, bruges den
     primære cluster, ellers fallback (`:74-76`). Er clusteren ikke null, valideres dens destinationer (`:78-85`).
  4. Gemmer en uforanderlig ordbog i `_clusterIds` (`:90`) og logger `"Service routing: {Service}={Destination}"`
     eller `disabled` (`:92-98`).
- `GetClusterId(service)` (`:38-51`) kaster `"Initialize service routing before mapping the reverse proxy."`, hvis
  init ikke er sket, og `"Unknown gateway service '…'"` ved et ukendt navn (`:44-48`). Det sidste betyder, at en
  forkert metadata-label får opstarten til at fejle (testet i `StartupValidationTests.cs:100-112`).
- `IsDisabled(service) => GetClusterId(service) is null` (`:53-54`).
- `ValidateDestination` (`:101-117`): Cluster-sektionen skal have mindst én destination, og **alle** adresser skal være
  absolutte `http`/`https`-URI'er. Ellers kastes `"{purpose} is enabled, but {clusterId} requires at least one
  destination with a valid HTTP or HTTPS address."`. Bemærk: der tjekkes kun konfiguration, ikke om backenden svarer
  (`README.md:133-134`).
- **Flags læses kun ved opstart.** En ændring kræver genstart ("Restart the gateway after changing flags",
  `README.md:129`). Klassen bruger `IVariantFeatureManager` (`:22`), men der er ingen dynamisk genindlæsning.

### 1.5 ServiceRoutingFilter (præcist)
```csharp
// src/ApiGateway/ServiceRoutingFilter.cs:18-34
public ValueTask<RouteConfig> ConfigureRouteAsync(RouteConfig route, ClusterConfig? cluster, CancellationToken cancel)
{
    var service = ServiceRouteMetadata.GetService(route);
    if (service is null) return ValueTask.FromResult(route);          // untagged: uændret
    var clusterId = _selection.GetClusterId(service);
    // Disabled routes remain matchable so the middleware can return 503.
    return ValueTask.FromResult(clusterId is null ? route : route with { ClusterId = clusterId });
}
```
- YARP kalder filteret, når konfigurationen indlæses. For managed routes **overskrives** `ClusterId` med det valgte
  cluster. `ClusterId` i appsettings er altså kun en standardværdi for managed routes. Testen
  `ServiceRoutingTests.cs:122-159` viser, at en route med `ClusterId: monolith-web` og `Service: Catalog` bliver sendt
  til `catalog-service` eller `monolith-api`.
- Er servicen disabled, bevares routen uændret, så den stadig kan matches, og `ServiceToggleMiddleware` kan svare 503.
- `ConfigureClusterAsync` gør intet (`:14-16`).

### 1.6 ServiceToggleMiddleware (præcist)
```csharp
// src/ApiGateway/Middleware/ServiceToggleMiddleware.cs:18-37
var route = context.GetEndpoint()?.Metadata.GetMetadata<RouteModel>()?.Config;
var service = ServiceRouteMetadata.GetService(route);
if (service is not null && _routingSelection.IsDisabled(service))
{
    await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
        title: $"{service} API is disabled",
        detail: "Enable its gateway feature flag and restart the gateway.").ExecuteAsync(context);
    return;                                   // ingen forwarding
}
await _next(context);
```
- Middlewaren kører efter `UseRouting`, så YARP-endpointet (`RouteModel`) allerede er valgt.
- Den returnerer kun 503 for Basket, Order og Inventory, fordi kun de kan være `null`. Catalog falder tilbage til
  `monolith-api`.

### 1.7 Flag-adfærd (fra kode + README-tabel `README.md:122-127`)
| Flag | false | true | Base (`appsettings.json`) | Production |
|---|---|---|---|---|
| UseCatalogService | → `monolith-api` (PublicApi) | → `catalog-service` | false (:4) | true (Prod :4) |
| UseBasketService | 503 "Basket API is disabled" | → `basket-service` | false (:5) | true (Prod :5) |
| UseOrderService | 503 "Order API is disabled" | → `order-service` | false (:6) | true (Prod :6) |
| UseInventoryService | 503 "Inventory API is disabled" | → `inventory-service` | false (:7) | true (Prod :7) |

- Development har ingen `FeatureManagement`-sektion (`appsettings.Development.json:1-36`) og arver derfor base
  (alle false). README viser, hvordan de slås til med miljøvariabler, f.eks.
  `$env:FeatureManagement__UseCatalogService = "true"` (`README.md:394`).
- Et flag der mangler, opfører sig som false (testet i `StartupValidationTests.cs:114-133`).
- Production + Catalog OFF får bevidst opstarten til at fejle, fordi `monolith-api` ikke har nogen destination i
  Production (`README.md:138-140`; test `StartupValidationTests.cs:87-98`).
- Flags påvirker kun tagged API-routes. Web-sider som `/Basket` og `/Order/MyOrders` går stadig til monolitten via
  catch-all (`README.md:142-143`; test `ServiceRoutingTests.cs:104-120`).

---

## 2. Routes og clusters pr. appsettings-fil

### 2.1 Routes (defineret i `src/ApiGateway/appsettings.json:23-146`)
| Route-id | Linjer | Match (Path / Methods) | Order | ClusterId i config | Metadata.Service | Transforms (base) | RateLimiterPolicy | Timeout |
|---|---|---|---:|---|---|---|---|---|
| `api-login` | :24-36 | `/api/authenticate`, `POST` | -10 | monolith-api | – | `RequestHeaderOriginalHost: true` | login | 00:02:00 |
| `web-login` | :37-49 | `/Identity/Account/Login`, `POST` | -10 | monolith-web | – | `RequestHeaderOriginalHost: true` | login | 00:02:00 |
| `catalog-items` | :50-60 | `/api/catalog-items/{**remainder}` | -5 | catalog-service | Catalog | `RequestHeaderOriginalHost: true` | api | 00:02:00 |
| `catalog-brands` | :61-71 | `/api/catalog-brands/{**remainder}` | -5 | catalog-service | Catalog | `RequestHeaderOriginalHost: true` | api | 00:02:00 |
| `catalog-types` | :72-82 | `/api/catalog-types/{**remainder}` | -5 | catalog-service | Catalog | `RequestHeaderOriginalHost: true` | api | 00:02:00 |
| `order-api` | :83-95 | `/api/orders/{**remainder}` | -5 | order-service | Order | `RequestHeaderOriginalHost: true` | api | 00:02:00 |
| `inventory-api` | :96-108 | `/api/inventory/{**remainder}` | -5 | inventory-service | Inventory | `RequestHeaderOriginalHost: true` | api | 00:02:00 |
| `basket-api` | :109-123 | `/api/baskets/{**remainder}` | -5 | basket-service | Basket | **`PathRemovePrefix: /api/baskets`, `PathPrefix: /basket`**, `RequestHeaderOriginalHost: true` | api | 00:02:00 |
| `public-api` | :124-133 | `/api/{**remainder}` | 0 | monolith-api | – | `RequestHeaderOriginalHost: true` | api | 00:02:00 |
| `public-api-swagger` | :134-139 | `/swagger/{**remainder}` | 0 | monolith-api | – | `RequestHeaderOriginalHost: true` | (ingen) | (ingen) |
| `web` | :140-145 | `/{**remainder}` | 100 | monolith-web | – | `RequestHeaderOriginalHost: true` | (ingen) | (ingen) |

- **Den eneste path-omskrivning** er basket-api: `/api/baskets/customer/items` → `/basket/customer/items`, og roden
  → `/basket` (`appsettings.json:118-122`; `README.md:147-149`; test `ServiceRoutingTests.cs:69-71`).
  Alle andre routes videresender stien uændret.
- `{**remainder}` kan være tom: `/api/orders`, `/api/orders/` og `/api/orders/123` rammer alle order-api
  (`README.md:96-99`; test `ServiceRoutingTests.cs:56-82`). `/api/orders-extra` rammer derimod `public-api`
  (`ServiceRoutingTests.cs:111`).
- Base-filen har **ingen Clusters** (`ConfigurationTests.cs:8-13` tester dette).

### 2.2 Overrides pr. miljø
**appsettings.Development.json** (kun clusters, "local"):
| Cluster | Adresse | Linje |
|---|---|---|
| monolith-api | `https://localhost:5099/` | :4-8 |
| monolith-web | `https://localhost:5001/` | :9-13 |
| catalog-service | `https://localhost:7101/` | :14-18 |
| basket-service | `https://localhost:7102/` | :19-23 |
| inventory-service | `http://localhost:57967/` (bemærk http) | :24-28 |
| order-service | `https://localhost:7103/` | :29-33 |

**appsettings.Production.json**:
- `AllowedHosts`: kun gatewayens Azure-hostname `eshop-yarp-gateway-…swedencentral-01.azurewebsites.net` (:2).
  Base har `"AllowedHosts": "localhost"` (`appsettings.json:2`).
- Alle fire flags er `true` (:3-8).
- Transforms-override: `RequestHeaderOriginalHost: "false"` for web-login, catalog-items/-brands/-types,
  inventory-api, order-api, basket-api og web (:10-52). Basket gentager `PathRemovePrefix`/`PathPrefix` (:41-47),
  fordi .NET-konfigurationen fletter arrays **pr. indeks**. Uden gentagelsen ville index 0 (PathRemovePrefix) blive
  overskrevet (`README.md:156` nævner, at Production bevarer Basket's path-transforms).
- `api-login`, `public-api` og `public-api-swagger` får **ikke** en Host-override. Det er uden betydning, da deres
  cluster `monolith-api` har tomme destinationer.
- Clusters (:54-93), alle med destination-navn `azure`:
| Cluster | Adresse | Linje |
|---|---|---|
| monolith-api | `"Destinations": {}` (PublicApi er ikke deployet) | :55-57 |
| monolith-web | `https://app-eshop-web-…azurewebsites.net/` | :58-64 |
| catalog-service | `https://app-eshop-catalog-…azurewebsites.net/` | :65-71 |
| basket-service | `https://app-eshop-basket-…azurewebsites.net/` | :72-78 |
| inventory-service | `https://app-eshop-inventory-…azurewebsites.net/` | :79-85 |
| order-service | `https://app-eshop-order-…azurewebsites.net/` | :86-92 |

### 2.3 Samlet tabel: hvor går en request hen i hvert miljø?
| Request | Base/"Testing" (flags false) | Development (flags false medmindre env-var) | Production (flags true) |
|---|---|---|---|
| `GET /api/catalog-items…` | monolith-api | monolith-api → `localhost:5099` (PublicApi) | catalog-service (Azure) |
| `/api/baskets/…` | 503 disabled | 503 disabled | basket-service, sti `/basket/…` |
| `/api/orders/…` | 503 disabled | 503 disabled | order-service |
| `/api/inventory/…` | 503 disabled | 503 disabled | inventory-service |
| `POST /api/authenticate` | monolith-api | localhost:5099 | **503** (ingen destination; test `ProductionPolicyTests.cs:70-82`) |
| `/api/<andet>` | monolith-api | localhost:5099 | **503** (samme grund) |
| `POST /Identity/Account/Login` | monolith-web (login-policy) | localhost:5001 | Web (Azure) |
| `/swagger/…` | 404 (ikke Development) | forwardes til monolith-api | 404 |
| `/…` alt andet | monolith-web | localhost:5001 | Web (Azure) |
| `/health/gateway` | 200 lokalt | 200 lokalt | 200 lokalt |
| Host-header til backend | original (klientens) | original | backendens hostname (`RequestHeaderOriginalHost: false`) |

Hvorfor `RequestHeaderOriginalHost: false` i Production: Azure App Service router på Host-headeren, så den udgående
Host skal være backendens hostname. YARP sender den offentlige host i `X-Forwarded-Host` (`README.md:152-156`;
test `ProductionPolicyTests.cs:84-104` og `InventoryGatewayTests.cs:62-82`).

---

## 3. Er det en Content-Based Router?

**Ja, i EIP-forstand, men kun ud fra request-metadata (path + HTTP-metode), ikke ud fra body-indhold.**
- Routing sker ud fra URL-stien: `"Match": { "Path": "/api/catalog-items/{**remainder}" }` (`appsettings.json:58`),
  `/api/orders/…` (:91), `/api/inventory/…` (:104), `/api/baskets/…` (:117), `/api/{**remainder}` (:129),
  `/{**remainder}` (:143).
- To routes matcher desuden på **HTTP-metode**: `"Methods": [ "POST" ]` for `/api/authenticate` (`appsettings.json:29-32`)
  og `/Identity/Account/Login` (`:42-45`). En GET til login-siden går derfor til catch-all `web` uden login-limit
  (test `TrafficControlTests.cs:78-81`).
- **Ingen header-, query- eller body-baseret matching:** Ingen route har `Headers` eller `QueryParameters` under
  `Match` (hele `appsettings.json:23-146`). Gatewayen læser aldrig body'en for at route.
- Desuden et lag af **konfigurationsbaseret** routing: `ServiceRoutingFilter` vælger cluster ud fra feature-flags
  (`ServiceRoutingFilter.cs:21-33`). Det er statisk pr. opstart og afhænger ikke af den enkelte requests indhold.
- Prioritet mellem overlappende stier styres med `Order` (se §1.2).
- Til eksamen: Det er en "path-based router" eller Content-Based Router på request-URL og metode. Bemærk, at
  EIP's Content-Based Router klassisk ser på beskedens indhold. Her er "indholdet" HTTP-request-linjen. Gatewayen er
  også en **Messaging Gateway/Facade** (Strangler-facade) foran monolitten.

---

## 4. Circuit Breaker

### 4.1 Polly eller egen implementering?
**Polly.Core 8.9.0 bruges** (`ApiGateway.csproj:11`, `Directory.Packages.props:64`). Selve breaker-algoritmen er
Polly's `CircuitBreakerStrategy`. Det egne er (a) ét pipeline pr. cluster, (b) klassifikation af proxy-resultater,
(c) HTTP-svaret ved åben kreds og (d) håndtering af annulleret recovery-trial.
- `using Polly; using Polly.CircuitBreaker; using Polly.Registry;` (`GatewayCircuitBreakerRegistry.cs:2-4`)
- `using Polly.CircuitBreaker;` og `catch (BrokenCircuitException …)` (`GatewayCircuitBreakerMiddleware.cs:3,55`)

### 4.2 Options og validering
```csharp
// src/ApiGateway/Resilience/GatewayCircuitBreakerOptions.cs:5-10
public const string SectionName = "CircuitBreaker";
public double FailureRatio { get; set; } = 0.5;
public int MinimumThroughput { get; set; } = 5;
public int SamplingDurationSeconds { get; set; } = 30;
public int BreakDurationSeconds { get; set; } = 15;
```
- Værdier i config: `appsettings.json:9-14` (0.5 / 5 / 30 / 15, identisk med defaults).
- Validering ved opstart (`Program.cs:9-28`): `GetRequiredSection` (sektionen skal findes, :10-11). FailureRatio skal
  være endelig, >0 og ≤1 (:12-16). MinimumThroughput ≥ 2 (:17-19). SamplingDurationSeconds og BreakDurationSeconds
  skal ligge i 1..86400 (:20-27). `.ValidateOnStart()` (:28) betyder, at gatewayen ikke starter med ugyldige værdier
  (testet i `CircuitBreakerConfigurationTests.cs:12-41`).
- `TimeProvider.System` registreres som singleton (`Program.cs:30`), så tests kan bruge `FakeTimeProvider`.

### 4.3 Registry: ét pipeline pr. cluster
```csharp
// src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs:28-51
public ResiliencePipeline<ProxyOutcome> GetPipeline(string clusterId)
{
    ArgumentException.ThrowIfNullOrWhiteSpace(clusterId);
    return _pipelines.GetOrAddPipeline<ProxyOutcome>(clusterId, builder =>
    {
        builder.TimeProvider = _timeProvider;
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions<ProxyOutcome>
        {
            FailureRatio = _options.FailureRatio,
            MinimumThroughput = _options.MinimumThroughput,
            SamplingDuration = TimeSpan.FromSeconds(_options.SamplingDurationSeconds),
            BreakDuration = TimeSpan.FromSeconds(_options.BreakDurationSeconds),
            ShouldHandle = args => ValueTask.FromResult(
                args.Outcome.Exception is null
                && (args.Outcome.Result.IsBackendFailure
                    || (args.Outcome.Result.Reason == "client_canceled"
                        && args.Context.Properties.TryGetValue(RecoveryTrialKey, out var isRecoveryTrial)
                        && isRecoveryTrial))),
```
- `ResiliencePipelineRegistry<string>` (`:13`) med nøglen = **cluster-id**. Registret er singleton
  (`Program.cs:31`), så tilstanden deles på tværs af requests, klienter og alle routes til samme cluster.
  Catalog's tre routes deler f.eks. én kreds (test `CircuitBreakerHttpTests.cs:71-128`).
- Pipelinen er typet på resultatet (`ProxyOutcome`), ikke på exceptions. Middleware-callbacket returnerer et
  `ProxyOutcome` i stedet for at kaste.
- **Hvad tæller som fejl (`ShouldHandle`, :45-51):**
  - Kun resultater uden exception (`Outcome.Exception is null`). Lokale exceptions (programmeringsfejl) tæller
    altså ikke (test `GatewayCircuitBreakerRegistryTests.cs:103-119`).
  - Resultater med `IsBackendFailure == true` (bestemt af klassifikatoren, §4.5).
  - `client_canceled` tæller **kun** hvis requesten er recovery-trial i half-open (property `RecoveryTrialKey`,
    `:10-11`, sættes i `OnHalfOpened`, `:61-63`). En klient der annullerer trial'en, beviser ikke recovery, så kredsen
    åbner igen (kommentar `:43-44`; test `CircuitBreakerRecoveryTests.cs:158-238`).
- Logning af tilstandsskift: `OnOpened` → `LogWarning("Circuit opened for {ClusterId}. Reason: {Reason}. Break: {BreakDuration}.")`
  (`:53-59`). `OnHalfOpened` → `LogInformation("Circuit half-open … allowing a recovery trial.")` (`:61-68`).
  `OnClosed` → `LogInformation("Circuit closed for {ClusterId}.")` (`:70-74`).

### 4.4 Algoritmen (Polly's advanced circuit breaker med projektets parametre)
- **Closed → Open:** Inden for et glidende vindue på `SamplingDuration` (30 s) skal der være mindst
  `MinimumThroughput` (5) afsluttede kald, og andelen af håndterede fejl skal være ≥ `FailureRatio` (0,5). Så åbner
  kredsen i `BreakDuration` (15 s) (`README.md:257-259`; ADR `:86-87`). Testverifikation:
  - Min. throughput: 3 fejl med MinimumThroughput=3 åbner, og 4. kald kaster `BrokenCircuitException`
    (`GatewayCircuitBreakerRegistryTests.cs:121-141`).
  - Ratio: 3 succes + 3 fejl, ratio 0,5 og min. 4, åbner (`:143-169`).
  - Vindue: en fejl der er ældre end vinduet (11 s > 10 s), udløber (`:171-197`).
  - Polly's interne opdeling af vinduet i buckets står ikke i repo-koden. **Usikker** på detaljer. Repo-testene
    verificerer kun adfærden ovenfor.
- **Den fejl der åbner kredsen, beholder sit originale svar.** Kaldet er allerede gennemført (test
  `CircuitBreakerHttpTests.cs:36-45`: to originale 500-svar med body "simulated backend failure").
- **Open:** Kald videresendes ikke. Polly kaster `BrokenCircuitException`, før callbacket kører
  (`GatewayCircuitBreakerRegistryTests.cs:36-51`). Middlewaren svarer 503 (§4.6).
- **Half-open:** Efter `BreakDuration` bliver næste kald recovery-trial. **Kun én trial ad gangen.** Samtidige kald
  får 503 `circuit_open` (test `CircuitBreakerRecoveryTests.cs:61-156`: 6 samtidige kald afvises, backend-kald = 3).
  Lykkes trial'en, lukkes kredsen. Ved en håndteret fejl åbner den igen i en fuld break-periode
  (`CircuitBreakerRecoveryTests.cs:10-59`: efter 59 s stadig 503, efter 61 s trial).
- **Annulleret trial** åbner igen (se ovenfor). Almindelig klient-annullering i closed-tilstand tæller ikke
  (`CircuitBreakerFailurePolicyTests.cs:142-226`).
- **Ingen retries og ingen fallback:** "Each permitted request is forwarded once" (ADR `:56`). En fejlet POST sendes
  præcis én gang (test `CircuitBreakerHttpTests.cs:130-181`).
- Tilstanden ligger i hukommelsen pr. gateway-proces. Flere instanser har hver sin kreds, og en genstart nulstiller
  (`README.md:245-246`; ADR `:39-40`).

### 4.5 ProxyOutcomeClassifier og ProxyOutcome
```csharp
// src/ApiGateway/Resilience/ProxyOutcome.cs:3-5
public readonly record struct ProxyOutcome(bool IsBackendFailure, string Reason);

// src/ApiGateway/Resilience/ProxyOutcomeClassifier.cs:7-41
if (clientAborted && forwarderError != ForwarderError.RequestBodyDestination
                  && forwarderError != ForwarderError.ResponseBodyDestination)
    return new(false, "client_canceled");
return forwarderError switch
{
    ForwarderError.Request                       => new(true,  "backend_request_failed"),
    ForwarderError.RequestTimedOut               => new(true,  "downstream_timeout"),
    ForwarderError.RequestBodyDestination
      or ForwarderError.ResponseBodyDestination  => new(true,  "backend_body_io_failed"),
    ForwarderError.RequestCanceled when statusCode == 504 => new(true, "gateway_timeout"),
    ForwarderError.None => statusCode is 500 or 502 or 503 or 504
                             ? new(true, "backend_server_error") : new(false, "not_backend_failure"),
    _ => new(false, "non_backend_forwarder_error")
};
```
| Situation | Tæller som fejl? | Reason |
|---|---|---|
| Klient afbrød (undtagen destination-body-fejl) | Nej | `client_canceled` (:13-18) |
| `ForwarderError.Request` (forbindelsesfejl → YARP 502) | Ja | `backend_request_failed` (:22-23) |
| `RequestTimedOut` | Ja | `downstream_timeout` (:25-26) |
| Request-/ResponseBody**Destination** (også selvom klienten er afbrudt) | Ja | `backend_body_io_failed` (:28-30) |
| `RequestCanceled` + status 504 (gateway-deadline normaliseret) | Ja | `gateway_timeout` (:32-33) |
| Ingen YARP-fejl + backend-status 500/502/503/504 | Ja | `backend_server_error` (:35-36) |
| Ingen YARP-fejl + alt andet (2xx, 4xx, **501**) | Nej | `not_backend_failure` (:37) |
| Andre YARP-fejl (RequestBodyClient, ResponseBodyClient, ResponseHeaders, RequestCreation, NoAvailableDestinations, *Canceled uden 504, ukendt) | Nej | `non_backend_forwarder_error` (:39) |

Test: `ProxyOutcomeClassifierTests.cs` (34 cases, §10). Begrundelse for 4xx: Forretningsfejl som 400/404/409 må ikke
åbne kredsen (`InventoryGatewayTests.cs:139-167`, `CircuitBreakerFailurePolicyTests.cs:11-43`).
Kendt begrænsning: En backend-503 kan skyldes backendens egen afhængighed, men tælles alligevel (ADR `:104-105`).

### 4.6 GatewayCircuitBreakerMiddleware (præcist)
```csharp
// src/ApiGateway/Middleware/GatewayCircuitBreakerMiddleware.cs:27-79
var route = context.GetEndpoint()?.Metadata.GetMetadata<RouteModel>()?.Config;
var service = ServiceRouteMetadata.GetService(route);
var clusterId = route?.ClusterId;                         // det VALGTE cluster (efter ServiceRoutingFilter)
if (service is null || string.IsNullOrWhiteSpace(clusterId)) { await ForwardAsync(context, clusterId); return; }
var clientCancellation = context.RequestAborted;          // original token, før UseRequestTimeouts
var forwardingStarted = false;
var pipeline = _registry.GetPipeline(clusterId);
try {
    await pipeline.ExecuteAsync(async _ => {
        forwardingStarted = true;
        var error = await ForwardAsync(context, clusterId);
        return ProxyOutcomeClassifier.Classify(context.Response.StatusCode, error,
                                               clientCancellation.IsCancellationRequested);
    }, cancellationToken: CancellationToken.None);
}
catch (BrokenCircuitException exception) when (!forwardingStarted && !context.Response.HasStarted)
{
    if (clientCancellation.IsCancellationRequested) return;
    if (exception.RetryAfter is { } delay)
        context.Response.Headers["Retry-After"] = Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds)).ToString(...);
    await Results.Problem(statusCode: 503, title: "Backend temporarily unavailable",
        detail: "This service is temporarily unavailable. Please try again later.",
        extensions: { ["code"] = "circuit_open", ["traceId"] = context.TraceIdentifier }).ExecuteAsync(context);
}
```
- **Hvem er beskyttet:** kun routes med `Metadata.Service`. Untagged routes (web, login, public-api, swagger, health)
  går udenom, også når de deler cluster med en beskyttet route (`:32-36`; `README.md:239-241`; test
  `CircuitBreakerHttpTests.cs:102-127`).
- **Kreds-nøgle = det valgte cluster:** Catalog ON giver `catalog-service`, Catalog OFF giver `monolith-api`
  (`README.md:230-236`; test `CircuitBreakerHttpTests.cs:183-207`).
- `ForwardAsync` (`:82-96`) kalder resten af pipelinen (YARP) og læser `IForwarderErrorFeature`. Ved backend-status
  ≥500 uden YARP-fejl logges `LogError("Backend {ClusterId} returned HTTP {StatusCode} for request {TraceId}")`
  (`:87-93`). Det gælder også untagged routes, da `ForwardAsync` kaldes med `clusterId` i begge grene.
- Polly får `CancellationToken.None` (`:53`), så Polly ikke selv afbryder ved klient-annullering. Annulleringen
  klassificeres i stedet.
- **Statuskoder fra breakeren:** 503 `application/problem+json` med `code: "circuit_open"`, `traceId` og evt.
  `Retry-After` i hele sekunder ≥1 (`:63-78`). Svar der allerede er startet, omskrives ikke (`:56`). Hvis klienten
  allerede er væk, skrives intet (`:58-61`).
- Eksempel-JSON: `README.md:281-290`.

---

## 5. Øvrige tværgående funktioner

### 5.1 ProxyTimeoutMiddleware og timeouts
- Timeout-værdien er pr. route, `"Timeout": "00:02:00"` (2 minutter): api-login (`appsettings.json:27`),
  web-login (:40), catalog-* (:56, :67, :78), order-api (:89), inventory-api (:102), basket-api (:115),
  public-api (:127). `public-api-swagger` og `web` har ingen timeout (:134-145). Der er ingen global default
  (`README.md:201-204`).
- Aktiveres med `builder.Services.AddRequestTimeouts()` (`Program.cs:41`) og `app.UseRequestTimeouts()` (`Program.cs:98`).
  YARP 2.x mapper route-`Timeout` til ASP.NET Core request timeouts.
- Normalisering til **504**:
  ```csharp
  // src/ApiGateway/Middleware/ProxyTimeoutMiddleware.cs:21-42
  var timeoutToken = context.Features.Get<IHttpRequestTimeoutFeature>()?.RequestTimeoutToken ?? CancellationToken.None;
  await _next(context);
  var proxyError = context.Features.Get<IForwarderErrorFeature>();
  if (timeoutToken.IsCancellationRequested
      && proxyError?.Error is ForwarderError.RequestCanceled or ForwarderError.RequestBodyCanceled
      && !context.Response.HasStarted)
  {
      context.Response.Clear();
      context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
      _logger.LogWarning("Gateway timeout for {Method} {Path}. TraceId: {TraceId}", ...);
  }
  ```
- Hvorfor middlewaren findes: Uden den giver den installerede YARP-version **400** ved en deadline-annullering, med
  den giver den **504**. Det er bevist med en test i en minimal YARP-host (`TimeoutTests.cs:133-183`;
  `README.md:213-215`).
- Klient-annullering bliver ikke til 504 (`TimeoutTests.cs:208-224`). Et startet svar omskrives ikke (`:226-243`).

### 5.2 Rate limiting
```csharp
// src/ApiGateway/Extensions/GatewayRateLimitingExtensions.cs:29-53
options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
options.AddPolicy("api", context => RateLimitPartition.GetFixedWindowLimiter(
    partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
    factory: _ => new FixedWindowRateLimiterOptions {
        PermitLimit = apiPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
options.AddPolicy("login", ... PermitLimit = loginPermitLimit ... samme form ...);
```
- **Algoritme:** Fixed window, 1 minut, ingen kø (`QueueLimit = 0`). Afvisning giver **429**.
- **Grænser:** `api` = 60 og `login` = 10 pr. minut. De læses fra `Gateway:RateLimiting:ApiPermitLimit` og
  `…:LoginPermitLimit` med defaults 60 og 10 i koden (`:11-15`). Værdierne står ikke i appsettings. Værdier ≤0 får
  opstarten til at fejle (`:17-27`; test `TrafficControlTests.cs:99-115`).
- **Partition:** klientens IP (`RemoteIpAddress`, efter ForwardedHeaders har behandlet X-Forwarded-For) eller
  `"unknown"`. Alle routes med samme policy deler budgettet pr. IP. API og login har separate budgetter
  (test `TrafficControlTests.cs:8-23, 61-83`).
- Tildeling: login-routes bruger `"RateLimiterPolicy": "login"` (`appsettings.json:28, :41`). Alle API-routes bruger
  `"api"`. `web`, `public-api-swagger` og `/health/gateway` har ingen policy (`README.md:197`).
- Begrænsninger (`README.md:187-196`): tællerne ligger pr. instans i hukommelsen, brugere bag samme offentlige IP
  deler budget, og værdierne er "retained project defaults, not load-tested".
- Middleware: `app.UseRateLimiter()` efter `UseRouting` (`Program.cs:93-94`).

### 5.3 Forwarded headers
```csharp
// src/ApiGateway/Extensions/GatewayForwardedHeadersExtensions.cs:15-44
options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
options.ForwardLimit = 1;
if (!isAzureAppService) return;
// 10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16 + IPv4-mapped IPv6 (prefix + 96) tilføjes som KnownNetworks
```
- `isAzureAppService` = miljøvariablen `WEBSITE_SITE_NAME` er sat (`Program.cs:45-46`). App Service sætter den
  automatisk.
- Uden for Azure stoles der kun på loopback (ASP.NET-default). I Azure stoles der desuden på private netværk, fordi
  App Service's front-end proxy kommer derfra.
- Kun én hop forbruges (`ForwardLimit = 1`). X-Forwarded-Host behandles **ikke**, så AllowedHosts kan ikke omgås med
  den (test `ProductionPolicyTests.cs:22-35`).
- Pipelinen: `app.UseForwardedHeaders()` er første middleware (`Program.cs:72`).
- Det betyder noget for rate limiting (rigtig klient-IP) og HSTS (rigtig https-scheme; test
  `ProductionPolicyTests.cs:58-68`).

### 5.4 BackendWarmup
```csharp
// src/ApiGateway/BackendWarmup.cs:13-39
var config = proxyConfigProvider.GetConfig();
var activeClusters = config.Routes
    .Select(route => ServiceRouteMetadata.GetService(route) is { } service
        ? routingSelection.GetClusterId(service) : route.ClusterId)
    .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
using var client = httpClientFactory.CreateClient(ClientName);
foreach (var cluster in config.Clusters) { if (!activeClusters.Contains(cluster.ClusterId) || cluster.Destinations is null) continue;
    foreach (var (destinationId, destination) in cluster.Destinations)
        warmups.Add(WarmDestinationAsync(client, cluster.ClusterId, destinationId, destination.Address, stoppingToken)); }
await Task.WhenAll(warmups);
```
- **Hvad:** Ved opstart sendes én `GET` til roden af hver destination i hvert **aktivt** cluster. Disabled services og
  clusters uden destinationer springes over (`:16-30`). Det sker parallelt (`:24-38`). Resultatet logges: Warning
  ved ≥500, ellers Information (`:47-50`). Exceptions logges som Warning og sluges (`:55-58`).
- **Kun i Azure:** registreres kun når `WEBSITE_SITE_NAME` er sat, med en navngiven HttpClient (timeout 2 min, ingen
  auto-redirect) (`Program.cs:48-54`).
- Det er en `BackgroundService`, så opstart og første request blokeres ikke (test
  `BackendWarmupTests.cs:12-73`: `/health/gateway` svarer 200, mens warmup-kaldene stadig hænger).
- Warmup går **ikke** gennem circuit breakeren (eget HttpClient), så fejl her påvirker ikke kredsene.
- **Hvorfor:** Koden har ingen kommentar om grunden. README nævner ikke BackendWarmup (kildeoversigten
  `README.md:540-556` mangler filen). Sandsynlig begrundelse (**udledt, ikke dokumenteret i koden**): Azure-planen
  er **Free F1**, hvor "apps går i dvale … ingen Always On" (`docs/status.md:133-134`). Når gatewayen vækkes, vækker
  den også backends, så brugerens første kald ikke rammer flere kolde opstarter efter hinanden (og evt. timeouts eller
  en åben kreds). Det blev tilføjet i commit `ca15b5d` "Warm up" (2026-11-17), som også tilføjede
  `BackendWarmupTests.cs`.
- Begrænsning: Det er kun en engangs-warmup ved gateway-opstart. Backends holdes ikke vågne bagefter
  (der er ingen periodisk timer i `BackendWarmup.cs`).

### 5.5 Health checks
- **Kun shallow liveness:** `app.MapGet("/health/gateway", () => Results.Ok(new { status = "Running" }));`
  (`Program.cs:101`). Der er ingen rate limit, ingen circuit breaker og intet backend-kald (test
  `ServiceRoutingTests.cs:228-238`).
- **Deep/readiness: Ikke fundet i gatewayen.** Der er ingen `AddHealthChecks` (grep efter "HealthCheck" i
  `src/ApiGateway` giver ingen træf), og ingen YARP active/passive health checks (ingen `HealthCheck`-nøgle under
  Clusters i nogen appsettings-fil). README bekræfter: "/health/gateway only confirms that the gateway answers
  requests. It does not check downstream services" (`README.md:504-506`).
- Web-monolitten har til gengæld en `ApiHealthCheck`, der kalder `ApiBase + "catalog-items"`, altså gennem gatewayen
  (`src/Web/HealthChecks/ApiHealthCheck.cs:23-27`; registreret i `src/Web/Program.cs:90-92`).

### 5.6 Logging
- Standard `Microsoft.Extensions.Logging`. Niveauer: `Default: Information`, `Microsoft.AspNetCore: Warning`
  (`appsettings.json:16-21`).
- Egne logpunkter:
  - Routing-valg ved opstart, Information (`ServiceRoutingSelection.cs:92-98`)
  - Backend 5xx, Error (`GatewayCircuitBreakerMiddleware.cs:91-92`)
  - Kreds åbnet (Warning), half-open og lukket (Information) (`GatewayCircuitBreakerRegistry.cs:55-57, 64-66, 72`)
  - Gateway timeout, Warning (`ProxyTimeoutMiddleware.cs:37-41`)
  - Warmup, Information/Warning (`BackendWarmup.cs:48-50, 57`)
- Korrelation: `context.TraceIdentifier` logges og returneres som `traceId` i circuit_open-svaret
  (`GatewayCircuitBreakerMiddleware.cs:77, 92`).
- **Ikke fundet:** Serilog, Application Insights og OpenTelemetry (grep i `src/ApiGateway` giver ingen træf).

### 5.7 Swagger-politik og HSTS
- Uden for Development giver `/swagger` og alle undersider (UI, assets, JSON) 404, **før** routing og proxy:
  ```csharp
  // src/ApiGateway/Program.cs:79-91
  if (!app.Environment.IsDevelopment())
      app.Use(async (context, next) => {
          if (context.Request.Path.StartsWithSegments("/swagger")) { context.Response.StatusCode = 404; return; }
          await next(context); });
  ```
  `StartsWithSegments` er case-insensitiv (test med `/SWAGGER/v1/swagger.json`, `SwaggerPolicyTests.cs:18`).
  `/swagger-extra` og `/swagger.json` blokeres ikke (`SwaggerPolicyTests.cs:79-89`).
- I Development forwardes `/swagger/…` til PublicApi via routen `public-api-swagger` (`appsettings.json:134-139`;
  test `SwaggerPolicyTests.cs:47-62`).
- HSTS: `MaxAge = 30 dage`, `IncludeSubDomains = false`, `Preload = false` (`Program.cs:56-61`). Kun i Production
  (`Program.cs:74-77`). Gatewayen kalder ikke `UseHttpsRedirection`. Azure "HTTPS Only" forudsættes (`README.md:315-318`).

### 5.8 Startup-validering (fail fast)
| Hvad | Hvor |
|---|---|
| `CircuitBreaker`-sektion skal findes og have gyldige værdier (`ValidateOnStart`) | `Program.cs:9-28` |
| `monolith-web` skal altid have gyldig destination | `ServiceRoutingSelection.cs:64` |
| Valgt cluster (primær eller Catalog-fallback) skal have ≥1 destination, alle absolutte http(s) | `ServiceRoutingSelection.cs:78-85, 101-117` |
| Ukendt `Metadata.Service` → exception | `ServiceRoutingSelection.cs:44-48` (via filter `ServiceRoutingFilter.cs:28`) |
| Init kun én gang og før brug | `ServiceRoutingSelection.cs:40-42, 58-62` |
| Rate limits > 0 | `GatewayRateLimitingExtensions.cs:17-27` |
| Rækkefølge: init før `MapReverseProxy` | `Program.cs:65-70` (kommentar) |

### 5.9 Docker og CI/CD
- `Dockerfile:1` `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build`. Kopierer `global.json` og
  `Directory.Packages.props` (:4), restore (:7), publish Release (:11-15).
- `Dockerfile:17` `FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final`, `ASPNETCORE_HTTP_PORTS=8080` (:20-21),
  `USER app` (non-root, :24).
- Imaget bruges **ikke** i Azure. Azure Windows App Service får den publicerede app (`README.md:456-459`). Gatewayen
  findes **ikke** i `docker-compose.yml` eller `docker-compose.override.yml` (grep efter "gateway": ingen træf).
  Compose har kun `eshopwebmvc`, `eshoppublicapi` og `sqlserver` (`docker-compose.yml:4,11,18`).
- CI: `.github/workflows/gateway.yml`. Triggere er push/PR til main med path-filter samt manual dispatch (:3-22).
  Windows-runner (:34) installerer SDK 8.0.x og 10.0.x (:40-46). Pipelinen kører restore, build, **test** og publish
  (:48-58). Deploy sker kun ved push til main eller dispatch (:67-69) med `azure/webapps-deploy@v3` til App Service
  `eshop-yarp-gateway` (:30, :79-84). Publish-profilen hentes fra en GitHub-secret, refereret ved navn i `:83`
  (værdien findes ikke i repoet).

---

## 6. Bulkhead

**Ikke fundet i koden.** Der findes ingen ressource-isolation pr. backend:
- Ingen `ConcurrencyLimiter` og ingen bulkhead (grep efter "Concurrency|Bulkhead" i `src/ApiGateway` giver ingen
  træf). Polly-pipelinen indeholder kun `AddCircuitBreaker` (`GatewayCircuitBreakerRegistry.cs:36`). Der er ingen
  `AddConcurrencyLimiter`.
- Ingen `HttpClient`-sektion (f.eks. `MaxConnectionsPerServer`) under nogen cluster i appsettings-filerne.
- Rate limiting er pr. **klient-IP** og pr. policy, ikke pr. backend (`GatewayRateLimitingExtensions.cs:33-53`).
- Det nærmeste er:
  - (a) Circuit breakeren er **pr. cluster**, så fejltilstand isoleres. En Catalog-outage blokerer ikke Basket, Order
    eller Inventory (test `CircuitBreakerHttpTests.cs:71-128`, `InventoryGatewayTests.cs:84-137`). Det isolerer
    **fejl**, ikke tråde eller forbindelser.
  - (b) YARP opretter en `HttpMessageInvoker` pr. cluster. Testens `StubClientFactory.CreateClient(ForwarderHttpClientContext context)`
    får `context.ClusterId` (`tests/ApiGateway.Tests/Support/GatewayFactory.cs:176-183`). Der er dog ingen
    konfigurerede grænser, så det er **ikke** en bulkhead. Usikker på YARP's interne pool-adfærd ud over dette.
  - (c) Route-timeouts (2 min) begrænser, hvor længe en request kan binde ressourcer, men ikke hvor mange.

---

## 7. Autentificering, autorisation og CORS i gatewayen

- **Authentication/authorization: Ikke fundet.** Der er ingen `AddAuthentication`, `UseAuthentication`,
  `AddAuthorization` eller `UseAuthorization` i `src/ApiGateway` (grep -i "auth" i .cs/.json giver kun stien
  `/api/authenticate`, `appsettings.json:30`). README: "The gateway does not validate JWTs or apply an API
  authorization policy." (`README.md:329-330`).
- Gatewayen **videresender** `Authorization`-headeren og cookies uændret (`README.md:149-150, 328-329`). Det er testet:
  `Bearer test-token` når frem (`ServiceRoutingTests.cs:184-212`, `InventoryGatewayTests.cs:28,40`).
- Login-beskyttelse består kun af rate limit-policyen `login` (10/min/IP) på de to login-POST-routes
  (`appsettings.json:28,41`).
- Bag gatewayen (uden for gateway-scope, kun tjekket med grep i Program.cs): Der er ingen `AddAuthentication` eller
  `RequireAuthorization` i `src/CatalogService.api/Program.cs`, `src/OrderService.api/Program.cs` eller
  `src/InventoryService.api/Program.cs`. `src/BasketService.api/Program.cs:127` har `app.UseAuthorization()`, men
  ingen `AddAuthentication`. **Usikker** på, om enkelte endpoints kræver auth, da der kun er grepet i Program.cs.
  README siger også, at Catalog ikke registrerer JWT (`README.md:332-335`).
- **CORS: Ikke fundet i gatewayen** (ingen `AddCors`/`UseCors`). Løsningen er **same-origin**: I Production peger både
  Web's og BlazorAdmin's `apiBase`/`webBase` på gatewayens hostname (§8), så browseren ser én origin (`README.md:349-351`).
  Kun den gamle PublicApi har CORS (`src/PublicApi/Program.cs:71-76, 159`), og den er ikke deployet i Azure.

---

## 8. Hvordan Web (monolitten) og BlazorAdmin bruger gatewayen

### 8.1 Fælles konfigurationsklasse
```csharp
// src/BlazorShared/BaseUrlConfiguration.cs:3-8
public class BaseUrlConfiguration { public const string CONFIG_NAME = "baseUrls";
    public string ApiBase { get; set; }  public string WebBase { get; set; } }
```

### 8.2 baseUrls pr. miljø
| Fil | apiBase | webBase |
|---|---|---|
| `src/Web/appsettings.json:2-5` | `https://localhost:7153/api/` | `https://localhost:44315/` |
| `src/Web/appsettings.Development.json:2-5` | `https://localhost:7153/api/` | `https://localhost:7153/` |
| `src/Web/appsettings.Production.json:2-5` | `https://eshop-yarp-gateway-…azurewebsites.net/api/` | `https://eshop-yarp-gateway-…azurewebsites.net` |
| `src/Web/appsettings.Docker.json:6-8` | `http://localhost:5200/api/` (PublicApi i compose, **ikke** gateway) | `http://host.docker.internal:5106/` |
| `src/BlazorAdmin/wwwroot/appsettings.json:2-4` | `https://localhost:7153/api/` | `https://localhost:44315/` |
| `src/BlazorAdmin/wwwroot/appsettings.Development.json:2-5` | `https://localhost:7153/api/` | `https://localhost:7153/` |
| `src/BlazorAdmin/wwwroot/appsettings.Production.json:2-4` | gateway-hostname `/api/` | gateway-hostname |
| `src/BlazorAdmin/wwwroot/appsettings.Docker.json:2-4` | `http://localhost:5200/api/` | `http://host.docker.internal:5106/` |

- `7153` er gatewayens lokale https-port, som README bruger (`--urls "https://localhost:7153;http://localhost:5126"`,
  `README.md:395`).

### 8.3 Web (server)
- Læser `baseUrls` (`src/Web/Program.cs:100-102`) og registrerer en `HttpClient` med `BaseAddress = WebBase`, som
  Blazor-prerendering bruger (`src/Web/Program.cs:105-108`).
- `ApiHealthCheck` kalder `ApiBase + "catalog-items"` (`src/Web/HealthChecks/ApiHealthCheck.cs:23`). I Production
  går kaldet gennem gatewayen til catalog-service.
- Web's egen butik læser stadig katalogdata via sine egne repositories, ikke gennem gatewayen (`README.md:337-339`).
- **Checkout/ordre/kurv-klienter bruger IKKE `baseUrls`**, men sektionen `CheckoutService`:
  - `ICheckoutApiClient` og `IOrderApiClient` får `BaseAddress = CheckoutService:BaseUrl`, med default
    `http://localhost:5233/` (`src/Web/Configuration/ConfigureWebServices.cs:22-35`). 5233 er OrderService's egen port
    (`src/OrderService.api/Properties/launchSettings.json:17`), ikke gatewayen. Stierne er `api/orders…`
    (`src/Web/Services/OrderApiClient.cs:29,54`; `CheckoutApiClient.cs:30,76`). De **matcher** gatewayens
    `order-api`-route, så de kan gå gennem gatewayen, hvis BaseUrl sættes til den.
  - `IBasketApiClient` får `BaseAddress = CheckoutService:BasketBaseUrl`, med default `http://localhost:62002/`
    (BasketService direkte; `ConfigureWebServices.cs:38-43`, `src/BasketService.api/Properties/launchSettings.json:9`).
    Stien er `basket/{buyerId}/items` (`src/Web/Services/BasketApiClient.cs:46,60`). Den **matcher IKKE** gatewayens
    `/api/baskets/…`-route. Peger BasketBaseUrl på gatewayen, rammer `/basket/…` catch-all `web` og går til
    monolitten.
  - `CheckoutService`-sektionen findes ikke i nogen af Web's appsettings-filer (grep: ingen træf). Ifølge
    `docs/status.md:425-426` sættes den i Azure App Settings som `CheckoutService__BaseUrl=<OrderService-url>` og
    `CheckoutService__BasketBaseUrl=<BasketService-url>`. **Usikker** på de faktiske værdier i Azure. Formuleringen
    tyder på, at Web kalder Order og Basket **direkte**, uden om gatewayen.
  - Kommentaren i koden siger: "BaseUrl er gatewayens adresse (eller OrderService direkte under udvikling)"
    (`ConfigureWebServices.cs:19`).

### 8.4 BlazorAdmin (WebAssembly i browseren)
- Læser `baseUrls` (`src/BlazorAdmin/Program.cs:20-21`). `HttpClient.BaseAddress` er sidens egen origin
  (`src/BlazorAdmin/Program.cs:23`).
- `HttpService` bygger alle API-URL'er som `{ApiBase}{uri}` (`src/BlazorAdmin/Services/HttpService.cs:22,28,40,54,74`).
  `CatalogItemService` bruger `catalog-items…` (`src/BlazorAdmin/Services/CatalogItemService.cs:31-84`), så kaldene
  går til gateway `/api/catalog-items`, som er catalog-routen.
- `CatalogLookupDataService` bruger `{_apiUrl}{endpointName}` (`src/BlazorAdmin/Services/CatalogLookupDataService.cs:32,40`).
  Det er brands og types.
- `InventoryStockService`: `ApiBase + "inventory"` (`src/BlazorAdmin/Services/InventoryStockService.cs:15`) går til
  gateway-routen `inventory-api`.
- Login/token: `CustomAuthStateProvider` henter `User` relativt til sidens origin (`src/BlazorAdmin/CustomAuthStateProvider.cs:57`)
  og sætter `Authorization: Bearer <token>` på HttpClient'en (`:82`). Gatewayen videresender tokenet uden at
  validere det (§7).
- Fordi BlazorAdmin's JSON publiceres statisk, kan Azure App Settings ikke ændre den. Web og BlazorAdmin skal holdes
  i sync (`README.md:348-351`).

---

## 9. ADR 0001: Gateway circuit breaking per backend cluster (`docs/adr/0001-gateway-circuit-breaker.md`)

- **Metadata:** "Status: Proposed, pending PR review" (`:3`), dato 2026-10-27, opdateret 2026-11-04 (`:4-5`),
  scope "Gateway-to-backend HTTP communication" (`:6`).
- **Kontekst:** Gentagne requests til en utilgængelig backend bruger ressourcer, mens klienter venter. Rate limits
  styrer klienttrafik, og timeouts begrænser enkelte kald. Circuit breaking stopper gentagen forwarding efter
  kvalificerende fejl (`:10-14`). ADR'en erstatter et tidligere forslag om at udskyde implementeringen (`:16-17`).
- **Beslutning:** Brug **Polly.Core 8.9.0**, én fælles implementering med **uafhængig kreds pr. valgt YARP-cluster**
  og et singleton-register (`:21-23`). Tabel over beskyttet trafik og kreds-nøgle (`:25-31`).
  Untagged routes og health går udenom (`:33-37`). Tilstanden ligger i hukommelsen pr. proces (`:39-40`).
- **Fejlpolitik:** 500/502/503/504 tæller, og det samme gør forbindelsesfejl, downstream timeouts, normaliseret
  504 + RequestCanceled samt destination-body-I/O-fejl (`:44-48`). 4xx, klient-annullering, klient-I/O, tvetydige
  proxy-fejl og lokale exceptions tæller ikke. Det gør 429 og disabled-svar heller ikke, da de ligger før breakeren
  (`:50-54`).
- **Adfærd:** Hver request forwardes én gang, og det svar der åbner kredsen, bevares. Ved åben kreds returneres 503
  Problem Details med `code: circuit_open`, `traceId` og evt. `Retry-After` (`:56-60`). Der tillades én recovery-trial,
  og en annulleret trial åbner kredsen igen (`:62-69`).
- **Konfiguration:** 0.5 / 5 / 30 s / 15 s med valideringsgrænser (`:73-90`). "project defaults, not load-tested".
- **Konsekvenser:** En fejlende backend stopper med at modtage requests, og andre kredse er uafhængige. Der er
  **ingen automatiske retries og ingen outage-fallback**. Catalog's flag-fallback er noget andet end
  outage-håndtering (`:99-102`). En backend-503 kan dække over en fejl i backendens egen afhængighed (`:104-105`).
- **Verifikation:** 255 tests og 88 CB-cases (`:110-115`). Lokal demo med stub-backends: to originale 503 og derefter
  `circuit_open`, Basket og health forblev tilgængelige, og recovery efter break (`:117-122`). Evidensen dækker ikke
  Azure (`:125-126`).
- **Hvorfor (opsummeret fra kontekstafsnittet `:10-14` og konsekvenserne `:99-100`):** Fail fast, så gentagne requests
  til en utilgængelig backend ikke binder ressourcer, mens klienter venter. Fejl isoleres pr. backend.
  **Usikker/fortolkning:** ADR'en begrunder ikke valget af *Polly* frem for en egen implementering eksplicit. Den siger
  kun "one shared implementation" (`:21`). At det er for at bruge et gennemprøvet bibliotek, er en fortolkning.

---

## 10. Tests (tests/ApiGateway.Tests)

### 10.1 Infrastruktur
- **xUnit 2.7.0** (`Directory.Packages.props:69`), `Microsoft.AspNetCore.Mvc.Testing` 8.0.2 (`:5, :67`) og
  `Microsoft.Extensions.TimeProvider.Testing` 8.10.0 (`:66`), refereret i `ApiGateway.Tests.csproj:12-17`.
- **WebApplicationFactory:** `internal sealed class GatewayFactory : WebApplicationFactory<global::Program>`
  (`Support/GatewayFactory.cs:48`). Den starter den rigtige gateway (Program.cs + rigtige appsettings) i en
  in-memory **TestServer**. Det er muligt fordi `public partial class Program { }` (`src/ApiGateway/Program.cs:106`).
- **Fake backends:** `IForwarderHttpClientFactory` erstattes af `StubClientFactory` og `StubHandler`
  (`GatewayFactory.cs:116-118, 176-229`). Handleren gemmer requesten (cluster, metode, sti, query, body,
  Authorization, Host, X-Forwarded-*) i `Requests` og returnerer 200 med det opfangede som JSON, eller kalder en
  test-defineret `Backend`-delegate. Standarddestinationen er `http://127.0.0.1:1/`, som aldrig kontaktes (`:81-82`).
- Falsk klient-IP via `PeerAddressStartupFilter` (`:151-174`) og falsk warmup-handler (`:185-190`).
  `FakeTimeProvider` injiceres via `TimeProvider` (`:111-115`).
- Konfiguration gives in-memory til både host- og app-konfiguration (`:96-107`), uden process-wide miljøvariabler.
- **Parallelisering er slået fra** (`AssemblyInfo.cs:5`) pga. ustabile `CircuitBreakerConfigurationTests` på CI
  (kommentar `:1-4`).
- Ingen tests kontakter Azure, databaser eller rigtige services (`tests/ApiGateway.Tests/README.md:12-17`).

### 10.2 Pr. testfil (antal metoder og test cases talt manuelt fra attributterne)
| Fil | [Fact] | [Theory] | Cases | Type | Hvad testes (metoder) |
|---|---:|---:|---:|---|---|
| `BackendWarmupTests.cs` | 2 | 0 | 2 | Integration (factory) | `Azure_startup_warms_only_routed_backends_without_waiting_for_them` (:12-73): kun aktive clusters, GET, blokerer ikke health. `Local_startup_skips_backend_warmup` (:75-81). |
| `CircuitBreakerConfigurationTests.cs` | 0 | 2 | 11 | Integration (factory) | `Invalid_settings_stop_startup_with_a_clear_error` (9 InlineData, :12-41). `Valid_boundary_settings_start_and_bind_correctly` (2, :43-72). |
| `CircuitBreakerFailurePolicyTests.cs` | 4 | 3 | 15 | Integration | `Ordinary_client_error_responses_do_not_open_the_circuit` (400/401/403/404/409/429, :11-43). `Selected_backend_server_errors_open_the_circuit` (502/503/504, :45-76). `Backend_connection_failures_open_the_circuit` (:78-99). `Gateway_timeouts_open_the_circuit` (:101-140). `Client_cancellation_does_not_open_the_circuit` (:142-226). `Gateway_rate_limit_rejections_do_not_affect_the_circuit` (:228-273). `Disabled_service_responses_do_not_open_backend_circuits` (2, :275-315). |
| `CircuitBreakerHttpTests.cs` | 0 | 4 | 13 | Integration | `Repeated_backend_failures_open_the_circuit_and_stop_forwarding` (5 inkl. Catalog OFF → monolith-api, :12-69). `Catalog_routes_share_a_circuit_and_the_outage_stays_isolated` (2, :71-128). `Failed_posts_are_forwarded_once_without_retries_or_fallback` (4, :130-181). `Http_requests_use_the_selected_backend_circuit` (2, :183-207). |
| `CircuitBreakerRecoveryTests.cs` | 1 | 2 | 5 | Integration + FakeTimeProvider | `Recovery_trial_closes_or_reopens_the_circuit` (2, :10-59). `Only_one_recovery_trial_is_forwarded_while_half_open` (2, :61-156). `Canceled_recovery_trial_does_not_restore_normal_forwarding` (:158-238). |
| `ConfigurationTests.cs` | 3 | 1 | 7 | Unit (læser rigtige JSON-filer via ConfigurationBuilder) | `Shared_configuration_has_no_backend_addresses` (:8-13). `Development_provides_all_local_backends` (loopback, :15-26). `Production_has_real_https_backends_and_an_explicitly_unavailable_legacy_api` (:28-52). `Every_managed_route_declares_consistent_metadata_rate_policy_and_timeout` (4, :54-73). |
| `ForwardedHeadersTests.cs` | 1 | 4 | 16 | Integration | `Trusted_loopback_proxy_supplies_the_client_ip_and_https_scheme` (3, :9-21). `Azure_proxy_ranges_accept_one_forwarded_hop_in_both_address_formats` (6, :23-40). `Private_proxy_ranges_are_not_trusted_outside_app_service` (3, :42-54). `Addresses_outside_trusted_networks_cannot_spoof_ip_or_scheme` (3, :56-71). `Only_the_nearest_forwarded_hop_is_consumed` (:73-81). |
| `GatewayCircuitBreakerRegistryTests.cs` | 9 | 1 | 12 | **Unit** (ingen host) | Pipeline-genbrug (:14-22). Samtidig første adgang (:24-34). Historik bevares og åben kreds springer callback over (:36-51). `An_open_catalog_circuit_does_not_block_other_backends` (3, :53-70). Separate registre (:72-87). Ikke-fejl åbner ikke (:89-101). Lokale exceptions (:103-119). Minimum throughput (:121-141). Failure ratio (:143-169). Sampling-vindue udløber (:171-197). |
| `InventoryGatewayTests.cs` | 2 | 3 | 15 | Integration | `Every_inventory_operation_preserves_its_http_contract` (8 operationer, :13-42). `Production_requires_an_inventory_address_before_enabling_it` (:44-60). `Production_uses_the_configured_inventory_host` (:62-82). `Inventory_outage_is_isolated_and_forwarding_recovers` (2, :84-137). `Inventory_business_errors_do_not_open_the_circuit` (400/404/409, :139-167). |
| `ProductionPolicyTests.cs` | 1 | 5 | 16 | Integration (Production-config) | Accepterer gateway-hostname (2, :11-20). Afviser andre hosts selv med X-Forwarded-Host (2, :22-35). `Hsts_is_sent_only_for_https_in_production` (5, :37-56). HSTS via betroet proxy (:58-68). `Unavailable_legacy_api_routes_return_503_without_forwarding` (2, :70-82). Backend-Host og offentlig X-Forwarded-Host (4, :84-104). |
| `ProxyOutcomeClassifierTests.cs` | 1 | 5 | 34 | **Unit** | Ikke-fejl-statuskoder inkl. 501 (10, :8-25). Backend-fejl tæller (9, :27-44). Klient-, tvetydige og lokale fejl tæller ikke (8, :46-62). Klient-annullering (4, :64-77). Ukendt ForwarderError (:79-86). Body-fejl efter abort (2, :88-99). |
| `ServiceRoutingTests.cs` | 1 | 8 | 70 | Integration | `Every_service_follows_its_own_flag` (MemberData: alle **16** flag-kombinationer, :12-54). Root/trailing slash/nested (15, :56-82). Disabled → Problem Details (10, :84-102). Untagged routes (10, :104-120). Metadata styrer route med urelateret id/sti (8, :122-159). Case-insensitive labels (4, :161-182). Metode, query, body og auth bevares (4, :184-212). Login-POSTs (2, :214-226). Health uden backend (:228-238). |
| `StartupValidationTests.cs` | 7 | 2 | 19 | Integration (18) + 1 DI-unit | Aktiveret service kræver destination (4, :10-25). Ugyldige adresser (8, :27-48). Web-destination kræves altid (:50-59). Disabled kræver ingen destination (:61-73). Catalog OFF kræver fallback (:75-85). Rigtig Production-config afviser Catalog OFF (:87-98). Ukendt metadata (:100-112). Manglende flags = false (:114-133). `Selection_must_be_initialized_once_before_it_can_be_used` (ren ServiceCollection, :135-159). |
| `SwaggerPolicyTests.cs` | 0 | 5 | 32 | Integration | Blokeret uden for Development (MemberData 3 miljøer × 6 stier = 18, :30-45). Development forwarder (6, :47-62). HEAD/POST/OPTIONS kan ikke omgå (3, :64-77). Lignende stier blokeres ikke (3, :79-89). Rigtig Production-config 404 (2, :91-108). |
| `TimeoutTests.cs` | 3 | 7 | 23 | Blandet: 11 via factory, 2 i separat minimal YARP-host (TestServer), 10 rene unit (DefaultHttpContext) | Route-timeout → 504 og downstream annulleres (6 routes, :21-62). Backend-fejl bevares (3, :64-82). Forbindelsesfejl → 502 (:84-96). Klient-annullering når backend (:98-131). `Yarp_cancellation_needs_normalization_to_produce_a_gateway_timeout` (400 vs 504, :133-183). Middleware-units (:185-270). |
| `TrafficControlTests.cs` | 4 | 2 | 10 | Integration | API-budget deles på tværs af services (:8-23). Uafhængige budgetter pr. forwarded IP (:25-41). Forfalskede headers fra ikke-betroede klienter (2, :43-59). Login-budget adskilt fra API (:61-83). Login pr. IP (:85-97). Ikke-positive grænser stopper opstart (4, :99-115). |
| **I alt** | **39** | **54** | **300** | | 93 testmetoder |

- Opdeling: **ca. 64 rene unit-cases** (Classifier 34, Registry 12, Configuration 7, TimeoutTests 10,
  StartupValidation 1). **2 cases** i en separat minimal TestServer-host. **234 integrationstests**, der starter hele
  gatewayen via `WebApplicationFactory` med fake backends. Det er in-process integrationstests (ingen netværk, ingen
  rigtige services).
- Circuit breaker-dækning: 34 + 12 + 13 + 5 + 11 + 15 = 90, plus 5 breaker-cases i InventoryGatewayTests, giver 95.
  Det stemmer med testens README (`tests/ApiGateway.Tests/README.md:42`).
- **Uoverensstemmelser i dokumentationen om antal:** ADR'en siger 255 tests og 88 CB-cases (`docs/adr/…:110-115`).
  Test-README og gateway-README siger 298 (`tests/ApiGateway.Tests/README.md:62`; `src/ApiGateway/README.md:311, 476`).
  Den manuelle optælling i dag giver **300**, fordi `BackendWarmupTests` (2 cases) kom til den 2026-11-17 efter
  kørslen den 4. november. **Usikker** på det præcise tal ved kørsel, da der ikke er kørt `dotnet test` (det ville
  skrive bin/obj i repoet).
- Lidt mere i gateway-scope: `tests/IntegrationTests/InventoryService/InventoryGatewayIntegrationTests.cs` tester YARP
  → rigtig Inventory-app med SQL Server (nævnt i `tests/ApiGateway.Tests/README.md:64`). Filen er ikke gennemgået her.

---

## 11. Fejl, risici og mangler (konkret)

1. **Legacy-API utilgængelig i Production:** `monolith-api` har `"Destinations": {}` (`appsettings.Production.json:55-57`).
   `POST /api/authenticate` og alle andre `/api/…` der ikke er udtrukket, giver 503 (test `ProductionPolicyTests.cs:70-82`).
   Catalog kan ikke slås fra i Production, ellers fejler opstarten (`StartupValidationTests.cs:87-98`). Der er altså
   ingen rollback-vej til monolitten for Catalog i Azure uden at deploye PublicApi.
2. **Ingen fallback for Basket, Order og Inventory:** fallback er `null` (`ServiceRoutingSelection.cs:12-19`). Et
   slået-fra flag giver 503, ikke monolitten. Det er en bevidst Strangler-afvigelse og værd at forklare.
3. **Flags kræver genstart:** De læses kun i `InitializeAsync` (`ServiceRoutingSelection.cs:56-99`, `README.md:129`).
   Der er ingen runtime-toggle eller canary/procent-rollout, selvom FeatureManagement kunne understøtte det.
4. **Ingen authN/authZ i gatewayen** (§7). JWT valideres ikke, og services bag gatewayen registrerer heller ikke
   authentication (grep i deres Program.cs). Admin-skrivninger til Catalog er derfor ubeskyttede, hvis man kender URL'en
   (`README.md:332-335`). Backend-URL'erne i Azure er desuden offentlige og kan kaldes direkte uden om gatewayen
   (`appsettings.Production.json:61-89`). Der er ingen netværksisolation i repoet. **Usikker** på Azure
   access restrictions, da de ikke er i repoet.
5. **Ingen bulkhead** (§6) og ingen retries. Det sidste er bevidst (ADR `:99-102`).
6. **Kun in-memory-tilstand:** Rate-limit-tællere og circuit-tilstand pr. instans (`README.md:190-191, 245-246`). Ved
   scale-out bliver grænserne reelt multipliceret.
7. **Rate limit pr. IP:** Brugere bag NAT deler budget (`README.md:191`). Hvis Web (server-side) kaldte gatewayen for
   alle brugere, ville de alle dele én IP-bucket på 60/min (`GatewayRateLimitingExtensions.cs:35`). **Usikker** på om
   det sker i Azure: `ApiHealthCheck` (`src/Web/HealthChecks/ApiHealthCheck.cs:23`) gør det, og Order/Checkout gør det
   kun hvis `CheckoutService__BaseUrl` peger på gatewayen.
8. **Web's kurv-bro kan ikke gå gennem gatewayen:** `BasketApiClient` bruger stien `basket/…`
   (`src/Web/Services/BasketApiClient.cs:46,60`), mens gatewayen eksponerer `/api/baskets/…` → `/basket/…`
   (`appsettings.json:117-122`). Peger `BasketBaseUrl` på gatewayen, ender kaldet i catch-all `web` → monolitten. Web
   kalder derfor BasketService direkte (default `http://localhost:62002/`, `ConfigureWebServices.cs:41`;
   `docs/status.md:426`) uden om gatewayens circuit breaker og rate limit.
9. **Web → OrderService går formentlig direkte:** Default `http://localhost:5233/` er OrderService selv
   (`ConfigureWebServices.cs:25,33`; `src/OrderService.api/Properties/launchSettings.json:17`). Status-filen beskriver
   `<OrderService-url>` (`docs/status.md:425`). Gatewayens beskyttelse gælder kun browser→gateway-trafik på tagged
   routes (`README.md:241-243`).
10. **Production-transforms er skrøbelige:** Arrays flettes pr. indeks, så basket-api skal gentage alle transforms
    (`appsettings.Production.json:41-47`). Tilføjer man en transform i base uden at opdatere Production, kan den blive
    overskrevet eller ende i forkert rækkefølge.
11. **Port-mismatch lokalt:** `launchSettings.json:9` bruger `https://localhost:50266`, men Web og BlazorAdmin forventer
    gatewayen på `https://localhost:7153` (`src/Web/appsettings.Development.json:3-4`,
    `src/BlazorAdmin/wwwroot/appsettings.Development.json:3-4`). README omgår det med `--no-launch-profile --urls …7153`
    (`README.md:395`). Starter man fra Visual Studio med launch-profilen, rammer klienterne den forkerte port.
12. **Health er kun shallow** (`Program.cs:101`). Der er ingen readiness, ingen YARP active health checks, og
    circuit-tilstand eksponeres ikke (`README.md:519-520`).
13. **Lange timeouts:** 2 minutter pr. API-route (`appsettings.json:27` m.fl.) kombineret med fail-fast. Ved F1 kold
    start kan første kald tage lang tid. Web-routes har ingen timeout.
14. **Docker-imaget bruges ikke:** Det er ikke i docker-compose (kun `eshopwebmvc`, `eshoppublicapi`, `sqlserver`,
    `docker-compose.yml:4-18`) og deployes ikke (Azure får publish-output, `.github/workflows/gateway.yml:57-84`;
    `README.md:456-459`). CI bygger ikke imaget. Web/BlazorAdmin i Docker peger på PublicApi `:5200`, ikke gatewayen
    (`src/Web/appsettings.Docker.json:7`).
15. **Dokumentation ude af sync:**
    - ADR-status er stadig "Proposed, pending PR review" (`docs/adr/0001-gateway-circuit-breaker.md:3`), selvom koden
      er implementeret og merged.
    - Testtal er inkonsistente: 255 (ADR `:110`), 298 (READMEs) og 300 talt.
    - Test-README siger, at Inventory-flaget er false som default, og at Production kræver en eksplicit destination,
      før det aktiveres (`tests/ApiGateway.Tests/README.md:62`). Men `appsettings.Production.json:7, 79-85` har
      Inventory aktiveret med destination.
    - BackendWarmup mangler i README's kildeoversigt (`README.md:540-556`).
    - CLAUDE.md siger "global.json låser til 8.0-serien", mens `global.json:3` er `10.0.100`.
16. **Informationslæk (mindre):** 503-detaljen "Enable its gateway feature flag and restart the gateway."
    (`ServiceToggleMiddleware.cs:30`) fortæller eksterne klienter om drift-interne forhold.
17. **Backend-503 tælles altid** som backend-fejl, også når den skyldes en downstream-afhængighed (ADR `:104-105`). En
    service der korrekt svarer 503 under egen degradering, kan derfor åbne kredsen.
18. **BackendWarmup holder ikke apps vågne** (engangskørsel, `BackendWarmup.cs:13-39`). På F1 (`docs/status.md:133-134`)
    kan backends falde i dvale igen, mens gatewayen er vågen.

---

## 12. Bedste kodeuddrag til eksamensslides

1. **Strangler-facaden i konfiguration:** `src/ApiGateway/appsettings.json:50-60` (catalog-items med
   `Metadata.Service`, `Order: -5`, rate policy og timeout) sammen med `:140-145` (catch-all `web`, `Order: 100` →
   monolitten). Viser prioriteret path-routing og at "alt andet går stadig til monolitten".
2. **Flag → cluster-tabellen:** `src/ApiGateway/ServiceRoutingSelection.cs:7-20` (+ evt. `:69-88`). Viser beslutningen
   pr. service: ny service, fallback til monolit eller disabled.
3. **YARP config-filter:** `src/ApiGateway/ServiceRoutingFilter.cs:18-34`. Viser hvordan routing omdirigeres uden
   hardcodede stier, kun via metadata (`route with { ClusterId = clusterId }`).
4. **Middleware-pipelinen:** `src/ApiGateway/Program.cs:72-102`. Viser rækkefølgen ForwardedHeaders → HSTS → Swagger
   guard → Routing → RateLimiter → Toggle → CircuitBreaker → Timeouts → proxy. Godt til at forklare hvorfor 429/503
   ikke tæller i breakeren.
5. **Polly circuit breaker pr. cluster:** `src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs:28-59`. Viser
   `ResiliencePipelineRegistry`, tærskler fra config og `ShouldHandle`-politikken (inkl. recovery-trial-tricket).
6. **Breaker-middleware og fail-fast-svar:** `src/ApiGateway/Middleware/GatewayCircuitBreakerMiddleware.cs:38-79`.
   Viser `ExecuteAsync`, klassifikation og `BrokenCircuitException` → 503 `circuit_open` + `Retry-After`.
7. **Fejlklassifikation:** `src/ApiGateway/Resilience/ProxyOutcomeClassifier.cs:7-41`. Viser præcis hvad der er en
   backend-fejl (5xx og transportfejl) versus klient- og forretningsfejl (4xx, annullering).
8. **Rate limiting:** `src/ApiGateway/Extensions/GatewayRateLimitingExtensions.cs:29-53`. Viser fixed window, pr.
   IP-partition, 429 og ingen kø.
   Alternativ: `src/ApiGateway/appsettings.json:109-123` (basket-api path-transform: `PathRemovePrefix` + `PathPrefix`).
   Til test-slide: `tests/ApiGateway.Tests/CircuitBreakerHttpTests.cs:71-128`, der viser fejlisolation mellem services
   og at health stadig svarer.
