# Uafhængig review af eksamensrapporten (docs/eksamen)

Status: færdig (1. gennemgang). Reviewer har ikke skrevet rapporten og har ikke ændret kode eller rapport.

**Metode.** Alle fil:linje-henvisninger og kodecitater i 02, 03, 04 og 05 er slået op i arbejdskopien
(working tree) én for én. 01, 06, 07, 08, 09, 10, 11, 13 og 14 er stikprøvekontrolleret (påstande om
versioner, workflows, testantal, sikkerhed, logging). Linjenumre nedenfor = arbejdskopien.

**Samlet indtryk.** Rapporten er usædvanligt præcis: langt de fleste linjehenvisninger rammer
præcis (CheckoutProcessManager, consumers/producers, Inventory, gateway, Web-broerne). Fejlene er
primært **forklaringer**, der er en tand for generelle, og **interne modsigelser** – ikke forkerte
linjenumre. De vigtigste at rette er (a1), (a2), (a3), (b1) og (b2).

Alvorlighed: **Høj** = forkert/selvmodsigende påstand om adfærd, som eksaminator let kan fange;
**Middel** = upræcist eller mangler en vigtig nuance; **Lav** = kosmetik/små afvigelser.

---

## (a) Påstande der ikke passer med koden

### a1. [Høj] "Deadline-workeren fanger et tabt reply" er for generelt – og modsiger rapporten selv
- **Rapport:** 04_rabbitmq.md §4.4 l. 136: "Konsekvensen er begrænset, fordi Orders deadline-worker
  annullerer checkouten, hvis replyet aldrig kommer." 11 §1 l. 17-19 (Svar): "Sagaen redder det med sin
  2-minutters deadline". 11 §10 l. 114-115 (Svar): "et reply kan i sjældne tilfælde tabes –
  deadline-workeren fanger det." 03 §3.3.9 l. 415-416: publish-fejl under reply → "checkouten venter til
  deadline". 03 §3.3.8 l. 397 (række 1): crash mellem gem og publish → "venter til deadline → kompensation".
- **Kode:** Deadline gælder kun de fire ventetilstande (`src/OrderService.api/Specifications/ExpiredCheckoutsSpec.cs:14-19`);
  afstemning kun `ReleasingStock` (`StockReleaseRecoveryDueSpec.cs:10-11`). Ingen kode gensender
  `CompleteBasketCheckout` (`CheckoutProcessManager.cs:599-612`) eller `ReleaseBasketCheckout` (`:664-677`).
  Et tabt Basket-reply på disse to (Basket har hverken confirms eller DLX) eller et publish/crash efter
  `OrderConfirmedCleanupPending`/`ReleasingBasket` er gemt (fx `:284-286`, `:404-406` → `FinishStockRelease`)
  efterlader checkouten **for evigt** – hvilket rapporten selv skriver i 03 l. 296-299, l. 325-332,
  §3.3.10 l. 429 og 11 §3.
- **Ret til:** "Deadline-workeren redder tabte replies/requests i de fire ventetilstande før
  bekræftelsen. Tabes `CompleteBasketCheckout`/`ReleaseBasketCheckout` eller deres replies, hænger
  checkouten (se 11 §3)." Ret alle fem steder, så "Svar"-teksterne i 11 ikke siger noget forkert højt.

### a2. [Middel] Forklaringen af, hvorfor et dubleret reply ignoreres, er forkert i det typiske tilfælde
- **Rapport:** 02 §2.1.6 l. 323-326: "et dubleret reply har samme CorrelationId, men tilstanden er flyttet
  videre, så det rammer `default`". 03 §3.3.4 l. 323-324: det andet reply ignoreres "fordi tilstanden er
  flyttet …, selv om CorrelationId stadig passer". 04 §4.10 l. 294: "Andet reply med samme CorrelationId
  rammer `default`".
- **Kode:** Hver fremad-overgang kalder `AdvanceOrderAsync` (fx `CheckoutProcessManager.cs:222`, `:250`,
  `:264`, `:286`), som sender næste request og **først** sætter et nyt `ExpectedCorrelationId` og gemmer
  det (`ExpectReply` + `UpdateAsync`, fx `:473-478`, `:522-525`, `:562-565`, `:601-604`). Det sker før
  replyet ackes (`OrderCheckoutReplyConsumer.cs:86-90`). En dublet af fx `BasketPrepared` har derfor et
  **gammelt** CorrelationId og stoppes allerede i `:201-204`. `case … when State`-vagten er kun den
  afgørende beskyttelse ved de terminale overgange, hvor intet nyt CorrelationId sættes
  (`BasketCheckoutCompleted` `:336-337`, `BasketCheckoutReleased` `:359-360`, `BasketPreparationRejected`
  `:371`), og i crash-vinduet mellem `:220` og `:222` (som 03 §3.3.8 række 2 korrekt beskriver).
- **Ret til:** "Normalt fanges dubletten af CorrelationId-tjekket, fordi næste request allerede har
  fået et nyt id; tilstandsvagten fanger dubletter ved slut-overgangene og efter et crash."

### a3. [Middel] Service Activator-begrundelsen holder ikke for de citerede eksempler
- **Rapport:** 02 §2.2.5 l. 436 og l. 439-441: handlers "kalder samme `IBasketService` som HTTP-endpoints
  … Den samme metode kaldes fra et HTTP-endpoint og fra en besked-handler." 05 §5.5 l. 81: "Basket-/Catalog-handlers
  kalder samme service som HTTP-endpoints: `PrepareBasketForCheckoutHandler.cs:24`, `GetCatalogItemsByIdsHandler.cs:20`".
- **Kode:** `PrepareBasket` og `CompleteBasketCheckout` kaldes **kun** fra handlerne
  (`PrepareBasketForCheckoutHandler.cs:24`, `CompleteBasketCheckoutHandler.cs:20`); HTTP-endpointsene kalder
  `AddItemToBasket`, `DeleteBasketAsync`, `SetQuantities`, `TransferBasketAsync` (`BasketEndpoints.cs:41-45`,
  `:54`, `:71-73`, `:87-89`). I Catalog bruges `ICatalogService.GetCatalogItemsById` kun af handleren;
  HTTP-endpointsene bruger `IRepository<CatalogItem>` direkte (fx `CreateCatalogItemEndpoint.cs:28`,
  `CatalogItemGetByIdEndpoint.cs:26`). Kun de **ubrugte** `basket.messages`-handlere deler metode med HTTP.
- **Ret til:** Behold Service Activator (handleren aktiverer en service uden messaging-viden), men fjern
  "samme metode som HTTP" eller brug et korrekt eksempel (fx `AddItemToBasketMessageHandler` →
  `AddItemToBasket`, også kaldt fra `BasketEndpoints.cs:41`) og nævn, at kanalen ikke bruges.

### a4. [Middel] Inventory "låser" ikke varerne
- **Rapport:** 03 §3.2.2 trin 24, l. 220: "ellers låses og tjekkes hver vare (`GetStockForUpdateAsync`, `:88-95`)".
- **Kode:** `GetStockForUpdateAsync` er en almindelig tracked læsning uden låse-hint
  (`src/InventoryService.api/Repositories/InventoryRepository.cs:16-17`) under `ReadCommitted` (`:38`).
  Beskyttelsen er **optimistisk**: `RowVersion` (`InventoryDbContext.cs:23`, `:33`) → `InventoryConcurrencyException`
  ved commit (`InventoryRepository.cs:53-61`) → op til 5 forsøg (`StockService.cs:204-223`). 02 §2.4.5 beskriver
  det korrekt – 03 modsiger det.
- **Ret til:** "læses (tracked) og tjekkes; der tages ingen lås – samtidige ændringer opdages af RowVersion ved commit".

### a5. [Middel] Messaging Bridge: 03 og 05 siger det modsatte
- **Rapport:** 03 l. 135-136: Web→Basket-kopieringen "er en **Messaging Bridge** / Anti-Corruption Layer i lille skala".
  05 §5.1 l. 21: "Messaging Bridge – **Nej** … en HTTP-bro …, ikke mellem to messaging-systemer".
- **Kode:** `src/Web/Services/BasketApiClient.cs:28-67` er rene HTTP-kald. 05 har ret.
- **Ret til:** I 03: "en HTTP-bro / adapter (ACL-lignende)". Hvis ACL bruges som begreb, så tilføj det i pattern-kortet (se c6).

### a6. [Middel] Manglende `Idempotency-Key` giver ikke `Guid.Empty`
- **Rapport:** 02 §2.1.3 l. 110-111: "Mangler den, er værdien `Guid.Empty` → 400 (linje 16-19)".
- **Kode:** Parameteren er `[FromHeader(Name = "Idempotency-Key")] Guid checkoutId` – ikke-nullable
  (`StartCheckoutEndpoint.cs:77`). Minimal APIs afviser selv requestet med 400, hvis en påkrævet header
  mangler eller ikke er en GUID, **før** `HandleAsync` kører. Tjekket `:16-19` rammes kun af en eksplicit
  `00000000-…`-header – og af unit-testene, der kalder `HandleAsync` direkte (`tests/OrderService.Tests/Endpoints/StartCheckoutEndpointTests.cs:57`).
- **Ret til:** "Mangler headeren (eller er den ikke en GUID), afviser ASP.NET Core requestet med 400 ved
  parameter-binding; `:16-19` fanger kun en tom GUID."

### a7. [Lav] "præcis én request pr. kald"
- 02 l. 279-282. Flere handlere returnerer `false` **uden** at sende: `HandleAwaitingStockConfirmationAsync`
  (`CheckoutProcessManager.cs:547-550`), `HandleOrderConfirmedCleanupPendingAsync` (`:587-590`),
  `HandleReleasingStockAsync` (`:622-626` → kun `MarkStockReleaseConflictAsync`). Ret til "højst én request".

### a8. [Lav] Inventory-retry: antal forsøg og "`reply ??=`"
- 03 §3.3.7 l. 388: "Efter 3 forsøg → nack". Koden giver 1 forsøg + 3 retries = **4** forsøg
  (`InventoryCheckoutRequestConsumer.cs:60`, `:87`). 04 l. 214 ("efter 3 retries") er korrekt – ensret.
- 03 l. 388 og 04 l. 300 kalder det "`reply ??=`-mønstret"; koden bruger `if (reply is null) { … reply = … }`
  (`:69-74`). `??=` bruges kun til `request` (`:65`).

### a9. [Lav] Forkert kilde til fejlteksten
- 03 §3.3.9 l. 409: "Web viser 'We could not start your checkout' (`CheckoutApiClient.cs:51`)". Teksten står i
  `src/Web/Pages/Basket/Checkout.cshtml.cs:150`; `CheckoutApiClient.cs:51` returnerer `Unavailable("OrderService answered …")`.

### a10. [Lav] Tal i testafsnittet
- 08 l. 11: "alle 12 reply-typer" – der er **13** (05 l. 16 siger selv 13; kommentaren `CheckoutProcessManager.cs:185-187`
  lister 13, og alle 13 forekommer i `OrderService.Tests`). 08 l. 15: `tests/UnitTests` har 59 metoder
  (56 `[Fact]` + 3 `[Theory]`), ikke 60. Øvrige tal (59, 34, 35, 93, 12, 3, 10; 36 metoder i
  `CheckoutProcessManagerTests.cs`; testnavne og linjer :205, :314, :428, :543, :568, :635, :678, :759) passer.

### a11. [Lav] "RabbitMQ smider beskeden væk, hvis køen ikke findes" – kun uden `mandatory`
- 04 §4.3 l. 108-109. Gælder Basket/Catalog-replies (`mandatory: false`). Order og Inventory publicerer med
  `mandatory: true` + confirm-tracking (`CheckoutRequestProducer.cs:73`, `InventoryCheckoutReplyProducer.cs:29`):
  brokeren returnerer beskeden, og `BasicPublishAsync` kaster. For Inventory betyder en manglende
  `order.checkout.replies` retry 2/5/15 s → nack (l. 117-119 kunne sige det).

### a12. [Lav] Uensartet om Web kalder services direkte i Azure
- 09 §9.3 l. 59 siger som fakta "Web kalder Order/Basket direkte"; 02 §2.6.2 l. 785-786 markerer det som
  **Usikker**. For Basket er det sikkert (stien `basket/…` matcher ikke gatewayen), for Order ikke. Ensret.

### a13. [Lav] Samlede småting (linjer ±2, citater, forbehold)
- Små afvigelser (inden for ±2 linjer, ikke fejl): 02 l. 352 kommentar `:492-495` (reelt `:493-494`);
  04 l. 317-318 Basket `Program.cs:39-48` (reelt 37-49), Catalog `:44-53` (reelt 42-54).
- Kodeuddrag, der er omformateret eller forkortet uden "…": 05 [A] (`OrderCheckoutReplyConsumer.cs:30-60`,
  argumenter sat på én linje), [C] (log-kaldet `:87` udeladt), [I] (swagger-blokken `ApiGateway/Program.cs:79-91`
  erstattet af en kommentar), [J] (if-sætning omskrevet). Skriv "(forkortet)" ved dem.
- Forbehold, der kan fjernes, fordi påstanden er verificeret korrekt: 05 l. 292 "(ifølge gateway-noterne)",
  06 l. 226 "(ifølge test-noterne)", 11 l. 171 "(ifølge monolit-noterne)" – PascalCase/camelCase-fejlen i
  `CheckoutProcessing.cshtml:31` vs `:71` findes.
- Linjenumrene i `OrderCheckoutReplyConsumer.cs` og `CheckoutRequestProducer.cs` gælder kun, hvis de
  **ucommittede** kommentarændringer committes (`git diff`: +9/−1 og +7/−13 linjer). Ellers rykker fx ack
  (`:90`), DLX-argumenterne (`:56-68`) og publisher-confirm-blokken (`:42-46`) sig på `main`. Commit dem før eksamen.

---

## (b) Vigtige dele af koden, rapporten ikke nævner

### b1. [Middel] En hængende checkout blokerer **alle fremtidige checkouts** for samme køber
- `ActiveCheckoutByBasketIdSpec` regner alt andet end `Completed`/`Failed` som aktivt
  (`src/OrderService.api/Specifications/ActiveCheckoutByBasketIdSpec.cs:13-15`). Broen genbruger købers
  eksisterende BasketService-kurv (`BasketService.AddItemToBasket` slår op på brugernavn,
  `src/BasketService.api/Services/BasketService.cs:24-31`; `ReleaseBasketCheckout` er no-op, og
  `CompleteBasketCheckout` er ikke kørt, når checkouten hænger). Næste checkout får derfor samme
  `basketId` → `409 "The basket already has a checkout in progress."` (`StartCheckoutEndpoint.cs:45-50`) →
  Web viser "A checkout is already in progress…" (`Checkout.cshtml.cs:141-143`) – **for evigt** ved
  `ReleasingBasket`/`OrderConfirmedCleanupPending`, og så længe en checkout står i `ReleasingStock`/`NeedsAttention`.
- Hører til i 03 §3.3.1 "Hul", §3.3.4 og 11 §3 (konsekvensen er større end "kunden ser Processing").

### b2. [Middel] Kontraktbrud mellem Catalog og Order: varenavn > 50 tegn
- CatalogService tillader navne af vilkårlig længde (`nvarchar(max)`, `Migrations/20261019110559_InitialCreate.cs:45`;
  ingen længdetjek i `CreateCatalogItemEndpoint.cs:37-49`), men Order gemmer `ProductName` med `HasMaxLength(50)`
  (`src/OrderService.api/Data/Config/OrderItemConfiguration.cs:15-17`). Forløb: `CatalogItemsReturned` gemmer
  tilstand `AwaitingStockReservation` (`CheckoutProcessManager.cs:247-248`) → `AddAsync(order)` (`:507`) kaster
  `DbUpdateException` → nack → `order.checkout.replies.dead` → checkout uden ordre → deadline →
  `CancelAsync` → `ReleasingBasket` → `Failed` med "Checkout timed out". Samme mønster, hvis `PictureUri`
  er tom (`CatalogItemOrdered.cs:15`).
- Godt konkret eksempel til 3.3.5 (Catalog svarer "forkert") og til argumentet for contract tests (8.4/11 §4).

### b3. [Middel] Timeout i `AwaitingStockConfirmation` og frigivelse af en **bekræftet** reservation
- `CancelAsync` behandler `AwaitingStockConfirmation` som `AwaitingStockReservation` (`CheckoutProcessManager.cs:134-149`):
  ordre afvises, lager frigives. Inventorys `ReleaseAsync` har ingen vagt mod `Confirmed`
  (`src/InventoryService.api/Services/StockService.cs:146-181`; kun `IsReleased` tjekkes `:161`), så en
  reservation, Inventory nåede at bekræfte, frigives igen. Konsistent resultat (ordre `Rejected`, lager fri),
  men scenariet mangler i 03 §3.3.6 (kun `ReserveStock`-fasen) og i 02 §2.4.1 (som kun nævner, at `Confirm()`
  kræver `Reserved`/`Confirmed`).

### b4. [Middel] Circuit breakeren dækker kun service-routes – ikke monolitten
- `GatewayCircuitBreakerMiddleware.cs:32-36` videresender uden kreds, når routen ikke har `Metadata.Service`.
  Dvs. `web` (catch-all), `web-login`, `api-login`, `public-api`, `public-api-swagger` er **ubeskyttede**
  (kun Catalogs fallback til `monolith-api` er dækket, fordi routen er tagget `Catalog`). 02 §2.5.4 og 05
  l. 106 ("én kreds pr. cluster") giver indtryk af, at alt er dækket.

### b5. [Lav] `CatalogReplyEnvelope` er ikke nævnt
- `src/CatalogService.api/Messaging/Envelopes/CatalogReplyEnvelope.cs:15-39` bygger samme hele reply-kuvert som Basket
  (kopierer `checkoutId`/`correlationId`, `causationId = request.MessageId`). Mangler i 02 §2.3.4 og i 05 §5.6
  (Message History nævner kun Inventory og Basket).

### b6. [Lav] Order og Basket starter, selv om migrationen fejler
- `src/OrderService.api/Program.cs:61-69` (og `BasketService.api/Program.cs:107-115`) fanger exception og
  fortsætter; seed-retry er rekursiv **uden pause** op til 10 gange (`OrderContextSeed.cs:27-35`). Inventory
  stopper derimod (`Program.cs:29-35`, nævnt i 2.4.2). Bør stå i 2.1.2.

### b7. [Lav] Gatewayens lokale destinationer matcher ikke servicenes launch-profiler
- `src/ApiGateway/appsettings.Development.json`: Catalog `:7101`, Basket `:7102`, Order `:7103`, Inventory `:57967`;
  launchSettings: Order 7234/5233, Basket 62001/62002, Catalog 50064/50065, Inventory 56562/56563. Services
  skal startes med `--urls` (gateway-README l. 378, 405). Relevant for en lokal demo; mangler i 7.5.

### b8. [Lav] Host-filtrering og forwarded headers i gatewayen
- `AllowedHosts` = `localhost` / gatewayens Azure-host (`ApiGateway/appsettings.json:2`, `appsettings.Production.json:2`)
  og `GatewayForwardedHeadersExtensions` er sikkerhedskontroller, som 9.3 ikke nævner.

### b9. [Lav] Routen `public-api-swagger` (Order 0, `/swagger/**`, `ApiGateway/appsettings.json:134-139`) mangler i 02 §2.5.2.

### b10. [Lav] Orders consumer behandler alligevel én besked ad gangen
- 04 §4.6: uden prefetch skubber brokeren alt ud – korrekt, men `AsyncEventingBasicConsumer` kører med
  klientens standard `ConsumerDispatchConcurrency = 1`, så replies behandles sekventielt (biblioteks-standard,
  ikke kode – marker **Usikker**). Relevant for "hvad betyder manglende prefetch i praksis?".

### b11. [Lav] Småting i kanten
- Statussiden fanger kun `HttpRequestException` (`CheckoutProcessing.cshtml.cs:79-83`); en 10-s timeout
  (`TaskCanceledException`) giver 500, og scriptet poller videre.
- Checkouts uden `DeadlineAt` annulleres aldrig (`ExpiredCheckoutsSpec.cs:14`, kommentar `CheckoutProcess.cs:25-28`).
- Blandet tid: `CreatedAt = DateTimeOffset.Now` (`CheckoutProcess.cs:12`) og `ExpiredCheckoutsSpec(DateTimeOffset.Now)`
  (`CheckoutDeadlineWorker.cs:77`), men `UtcNow` til afstemning (`:46`, `CheckoutProcessManager.cs:423`, `:639`).
  Virker (DateTimeOffset sammenligner tidspunkter), men er inkonsekvent – passer til 8.4's `TimeProvider`-forslag.

---

## (c) Afsnit der er for overfladiske

### c1. [Middel] 02 §2.2.3–2.2.4 Basket: ingen felter på beskeder og HTTP-bodies
- Kravet er "kø, type, **felter**". Tilføj fx: `PrepareBasketForCheckout {basketId, buyerId}`,
  `BasketPrepared {items:[{catalogItemId, quantity}]}`, `BasketPreparationRejected {reason}`,
  `CompleteBasketCheckout {basketId, buyerId, orderId}`, `BasketCheckoutCompleted {dto:{}}`,
  `ReleaseBasketCheckout {basketId, buyerId, reason}`, `BasketCheckoutReleased {dto:{}}`,
  `GetBasketByIdMessage {basketId}` → `GetBasketByIdReply {basket}` (`Messaging/Messages/*.cs`, `Messaging/Replies/*.cs`);
  `basket.messages`-typerne (`AddItemToBasketMessage {username, catalogItemId, price, quantity}` osv.).
- HTTP: `AddBasketItemRequest {catalogItemId, price, quantity}`, `UpdateBasketQuantitiesRequest {quantities:{linjeId: antal}}`,
  `TransferBasketRequest {anonymousId, username}` (`Requests/*.cs`). Nævn, at reply-AMQP-properties ikke sætter `MessageId`
  (`BasketRabbitMQReplyProducer.cs:30-36`).

### c2. [Middel] 02 §2.3 Catalog: mangler "vigtigste klasser" og database-detaljer
- Kun "samme opbygning som Basket" (l. 503). Tilføj tabel: `CatalogRabbitMQRequestConsumer`, `CatalogMessageProcessor`,
  `CatalogMessageRegistry`, `CatalogMessageDispatcher`, `CatalogReplyHandlerAdapter`, `GetCatalogItemsByIdsHandler`,
  `CatalogReplyEnvelope`, `CatalogRabbitMQReplyProducer`, `CatalogService`, `UriComposer`.
- Database: kolonner og FK'er (`CatalogItems` → `CatalogBrands`/`CatalogTypes`, `InitialCreate.cs:56-66`), seed
  (`CatalogContextSeed.cs`), og eksplicit "deles ikke".
- HTTP: request/response-felter (fx `CreateCatalogItemRequest`, `CatalogItemDto`).

### c3. [Middel] 02 §2.4 Inventory: mangler klasse-tabel og reply-felter
- Tilføj "vigtigste klasser": `InventoryCheckoutRequestConsumer`, `InventoryCheckoutReplyProducer`,
  `InventoryCheckoutHandler`, `StockService`, `InventoryRepository`/`IInventoryTransaction`, `InventoryDbContext`,
  `InventoryConflictException`/`InventoryConcurrencyException`.
- Reply-payloads: `StockReserved`/`StockReservationConfirmed`/`StockReservationReleased`/`StockReservationStatusReturned`
  = `{orderId, checkoutId, status}`; `StockReservationRejected`/`StockConfirmationRejected`/`StockReleaseRejected`
  = `{orderId, code, reason, status?, shortages?[{catalogItemId, requestedQuantity, availableQuantity}]}`
  (`InventoryCheckoutHandler.cs:153-159`, `InventoryConflictException.cs:12`).

### c4. [Middel] 02 §2.5 Gateway: skabelonen er ikke fulgt
- Ingen "vigtigste klasser" (Program, `ServiceRoutingSelection`, `ServiceRoutingFilter`, `ServiceRouteMetadata`,
  `ServiceToggleMiddleware`, `GatewayCircuitBreakerMiddleware`, `GatewayCircuitBreakerRegistry`, `ProxyOutcomeClassifier`,
  `ProxyTimeoutMiddleware`, `GatewayRateLimitingExtensions`, `GatewayForwardedHeadersExtensions`, `BackendWarmup`).
  Skriv eksplicit "beskeder: ingen" og "database: ingen" (kun README-citatet i dag).

### c5. [Middel] Fejlscenarier (03 §3.3): ikke alle er "linje for linje", og vigtige scenarier mangler
- 3.3.5 (Catalog) og 3.3.7 (Inventory) er tabeller, hvor flere rækker mangler fil:linje ("Nede", "Crash før ack").
- Mangler: **Inventory nede under `ConfirmStockReservation`** (b3); **Basket nede ved `CompleteBasketCheckout`/
  `ReleaseBasketCheckout`** (ingen deadline – beskeden venter, kunden ser "Processing" indtil Basket kommer
  tilbage; kommer den aldrig, hænger den + b1); **OrderService nede i længere tid** (replies venter i
  `order.checkout.replies`; ved genstart kapløb mellem consumerens backlog og workerens første tick efter 10 s –
  `RowVersion` afgør); **Catalog returnerer data, der bryder Orders regler** (b2).
- 3.3.9 tredje punkt bør skrive, hvilken tilstand der allerede er gemt, når publish fejler (se a1).

### c6. [Middel] Pattern-kortet (05): brugte patterns uden kodeuddrag, ubrugte uden "hvor ledt", manglende rækker
- **Brugt, men "–" i kodeuddrag:** Channel Adapter (l. 20), Message Bus (l. 22), Canonical Data Model (l. 65),
  Message Broker (l. 53), Messaging Mapper (l. 72), Transactional Client (l. 73), Message History (l. 92),
  Information hiding (l. 99), Bounded contexts (l. 100), API Gateway (l. 103), Correlation id i logging (l. 105).
  Forslag: Messaging Mapper → `BasketMessageRegistry.cs:28-37` + `BasketMessageDeserializer.cs:25-30`;
  Transactional Client → `OrderCheckoutReplyConsumer.cs:86-90`; Message History → `BasketReplyEnvelope.cs:30`;
  API Gateway → `ApiGateway/Program.cs:36-38`; Message Broker → `docker-compose.rabbitmq.yml:1-14`;
  Correlation id i logging → `OrderCheckoutReplyConsumer.cs:87`; Bounded contexts → `CatalogItemOrdered` vs `InventoryItem`.
- **Ubrugt uden "hvor der er ledt"** (kun begrundelse): Aggregator (l. 47), Composed Message Processor (l. 49),
  Routing Slip (l. 51), Selective Consumer (l. 78), Durable Subscriber (l. 79). Tilføj grep-ord/filer.
- **Mangler som rækker:** Rate Limiting (brugt, `GatewayRateLimitingExtensions.cs:29-53`), Anti-Corruption Layer
  (bruges som begreb i 03 l. 135), Asynchronous Request-Reply (kun i 5.10), Service Discovery (Nej – statiske
  destinationer, `appsettings.Production.json:54-93`), Transactional Outbox/Inbox og Semantic Lock som "Nej"-rækker
  (står kun i 5.9/11), Log aggregation/Distributed tracing (Nej, afsnit 10).

### c7. [Lav] 03 §3.1 tilstandsdiagram mangler overgange
- `ReleasingStock → ReleasingStock` (ny release / `NeedsAttention`, `CheckoutProcessManager.cs:410-418`, `:156-177`) og
  `AwaitingStockReservation → ReleasingBasket` ved deadline uden ordre (`CancelAsync` `:149`; opstår fx i b2).

### c8. [Lav] rapport.md "De største huller" (l. 49-50) udelader hængende checkouts (11 §3) – det mest synlige hul for brugeren.
