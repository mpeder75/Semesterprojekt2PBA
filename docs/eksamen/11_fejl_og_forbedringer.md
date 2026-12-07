# 11 · Fejl, mangler og forbedringer

> Prioriteret: vigtigst først. Hvert punkt har **fund** (fil:linje), **forbedring** (pensumbegreb) og
> **"Hvad svarer jeg, hvis eksaminator spørger?"** (1–2 sætninger).

---

### 1. Tabte beskeder: Basket og Catalog har ingen dead letter

- **Fund:** `basket.requests`, `basket.messages` og `catalog.requests` deklareres med `arguments: null`
  (`src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs:36-42`,
  `src/CatalogService.api/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:35-41`), og enhver
  exception giver `BasicNackAsync(requeue: false)` (`:76-80` / `:75-79`). En forbigående DB-fejl gør
  beskeden permanent tabt. Inventorys DLX afhænger af en manuel broker-policy (`src/InventoryService.api/README.md:126`).
- **Forbedring:** **Dead Letter Channel** på alle køer (samme argumenter hos producer og consumer –
  eller én broker-policy for alle `*.requests`), plus **retry med backoff** før dead-lettering (som Inventory).
- **Svar:** "Order har en dead letter-kø for replies, men Basket og Catalog nacker uden DLX, så en
  fejlet request forsvinder. Før ordren er bekræftet, redder sagaen det med sin 2-minutters deadline
  og kompensation – men tabes `CompleteBasketCheckout` eller `ReleaseBasketCheckout`, hænger checkouten
  (punkt 3). Den rigtige løsning er DLX på alle køer, så beskeden kan undersøges og genafspilles."

### 2. Ingen outbox – "gem og send" er ikke atomisk

- **Fund:** Order gemmer `ExpectedCorrelationId` og tilstand (`CheckoutProcessManager.cs:447-448`) og
  publicerer bagefter (`:450-455`). Crasher Order imellem, sendes intet, og sagaen hænger til deadline.
  Samme mønster i `StartCheckoutEndpoint` (gem `:54`, send via `:57`). Inventory acker efter reply, men
  DB-commit og publish er to separate operationer (`InventoryCheckoutRequestConsumer.cs:69-76`).
- **Forbedring:** **Transactional Outbox**: skriv beskeden i en `Outbox`-tabel i samme
  `SaveChanges` som tilstanden, og lad en relay publicere. Modtageren skal så være idempotent (det er de).
- **Svar:** "Vi har valgt at gemme correlation-id før afsendelse, så vi i værste fald har et id uden
  besked – det fanger deadline-workeren i ventetilstandene, men ikke i oprydningstilstandene. En outbox
  ville gøre tilstand og besked atomiske; den er bevidst fravalgt for at holde omfanget nede."

### 3. Checkouts kan hænge for evigt i `ReleasingBasket` og `OrderConfirmedCleanupPending`

- **Fund:** `ExpiredCheckoutsSpec` dækker kun de fire ventetilstande (`src/OrderService.api/Specifications/ExpiredCheckoutsSpec.cs:16-19`),
  og afstemningen dækker kun `ReleasingStock` (`StockReleaseRecoveryDueSpec.cs:10-11`). Tabes
  `ReleaseBasketCheckout` eller `CompleteBasketCheckout` (fx pga. punkt 1), gensendes de aldrig.
  Kommentaren `CheckoutProcessManager.cs:579-581` siger "kan forsøges igen", men der er ingen kode, der gør det.
  Konsekvens: kunden ser "Processing" uendeligt (polling uden grænse, `src/Web/Pages/Basket/CheckoutProcessing.cshtml:57-68`),
  selv når ordren **er** bekræftet. Værre: **køberen kan ikke checke ud igen**. Broen genbruger købers
  BasketService-kurv (`src/BasketService.api/Services/BasketService.cs:24-31`), så næste checkout får
  samme `basketId`, og `ActiveCheckoutByBasketIdSpec` (alt andet end `Completed`/`Failed` er aktivt,
  `src/OrderService.api/Specifications/ActiveCheckoutByBasketIdSpec.cs:13-15`) giver 409 for evigt
  (`StartCheckoutEndpoint.cs:45-50`).
- **Forbedring:** Udvid deadline-workeren til at gensende requests i *alle* ikke-afsluttede tilstande
  (Process Managerens **timeout + retry**), og vis "Bekræftet" i Web, så snart ordren er `Confirmed`.
- **Svar:** "Deadline-workeren dækker ventetilstandene før bekræftelse og lager-frigivelse, men ikke
  oprydningen af kurven. Det er et kendt hul; løsningen er at lade workeren gensende i alle
  ikke-afsluttede tilstande, hvilket er sikkert, fordi Basket-handlerne er idempotente."

### 4. Ingen contract tests mellem fire separate kuvert-/payload-definitioner

- **Fund:** `CheckoutMessageEnvelope` (Order, Inventory), `BasketMessageEnvelope`, `CatalogMessageEnvelope`
  – ingen delt kode, ingen test, der læser én services besked med en andens klasse (`_arbejdsnoter/tests.md` §9).
  Reply-typen i Basket er klassenavnet (`BasketMessageProcessor.cs:49`) – et omdøb bryder Order stille.
- **Forbedring:** **Contract tests** (consumer-driven, fx Pact message pacts eller simple
  serialiserings-tests pr. beskedpar) i CI.
- **Svar:** "Vi valgte ikke at dele et kontraktprojekt for at undgå kobling, og prisen er, at
  kontrakten kun er håndhævet af manuel test. Contract tests er det vigtigste, vi mangler."

### 5. Ingen autentificering i de nye services og gatewayen

- **Fund:** Ingen `AddAuthentication` i Order, Basket, Catalog, Inventory eller gateway; Catalogs
  skrive-endpoints er åbne (`src/CatalogService.api/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:27-28`);
  `GET api/orders?buyerId=` giver enhver købers ordrer (`OrderListByBuyerEndpoint.cs:15-21`).
- **Forbedring:** JWT-validering i gatewayen (**API Gateway som policy enforcement point**) og/eller i
  hver service; service-til-service med client credentials; RabbitMQ-brugere pr. service.
- **Svar:** "Vi aftalte 'Opsætning A' uden tokens mellem services for at fokusere på integration. I
  produktion ville jeg validere JWT i gatewayen og lade services stole på et internt netværk eller mTLS."

### 6. Kurven låses ikke under checkout; Release er en no-op

- **Fund:** `Basket` har ingen status (`src/BasketService.api/Entities/BasketAggregate/Basket.cs:7-10`);
  Prepare læser kun (`BasketService.cs:101-128`); Release gør intet (`ReleaseBasketCheckoutHandler.cs:10-15`);
  Order antager, kurven er låst (`CheckoutProcessManager.cs:189`). `CompleteBasketCheckout` sletter
  hele kurven – også varer lagt i efter Prepare (`BasketService.cs:147`).
- **Forbedring:** Semantisk lås (status `CheckingOut` + `CheckoutId` på kurven), som Release fjerner –
  det er en klassisk **saga-modforanstaltning** (semantic lock) mod manglende isolation.
- **Svar:** "Sagaer mangler isolation (ACD uden I). Planen var en semantisk lås på kurven; den er ikke
  bygget, så i dag er kompensationen for kurven tom. Order beskytter sig ved at tage et snapshot af
  linjerne ved Prepare."

### 7. Race ved samtidige start-requests med samme Idempotency-Key

- **Fund:** "check-then-insert" (`StartCheckoutEndpoint.cs:34-54`); to samtidige requests kan begge nå
  forbi tjekket, og den ene får `DbUpdateException` fra det unikke indeks (`CheckoutProcessConfiguration.cs:21`) → 500.
  Samme for to forskellige nøgler på samme kurv (`ActiveCheckoutByBasketIdSpec` er ikke unikt indekseret).
- **Forbedring:** Fang unik-indeks-fejlen og returnér det eksisterende 202 (**Idempotent Receiver**
  bygget på DB-constraint), evt. filtreret unikt indeks på `BasketId` for aktive checkouts.
- **Svar:** "Det unikke indeks sikrer, at der aldrig bliver to checkouts med samme nøgle; det
  eneste problem er, at taberen får 500 i stedet for 202 – det rettes ved at fange constraint-fejlen."

### 8. RabbitMQ nede ved start af checkout → 202 uden afsendt besked ved genforsøg

- **Fund:** Checkout gemmes (`StartCheckoutEndpoint.cs:54`) før `AdvanceOrderAsync` kaster (`:57`) →
  500. Et nyt klik med samme nøgle giver 202 uden at sende noget (`:36-42`) – kunden venter 2 min på
  timeout (3.3.9).
- **Forbedring:** Outbox (punkt 2) eller lad `AdvanceOrderAsync` gensende, hvis checkouten står i
  `AwaitingBasket` uden svar.
- **Svar:** "Idempotensen er korrekt, men gemmer for tidligt; med en outbox ville beskeden blive
  sendt, når brokeren er tilbage."

### 9. Ingen fremad-genopretning efter crash mellem tilstandsskift og afsendelse

- **Fund:** Fx `checkout.MoveTo(AwaitingCatalog); UpdateAsync(...)` (`CheckoutProcessManager.cs:218-220`)
  før `AdvanceOrderAsync` sender næste request (`:222`). Crash imellem → redelivered reply ignoreres
  (tilstanden passer ikke) → checkouten venter til deadline og fejler, selv om den kunne være fortsat.
- **Forbedring:** Outbox, eller lad workeren kalde `AdvanceOrderAsync` for checkouts uden afsendt request.
- **Svar:** "Systemet er sikkert (det fejler kontrolleret via timeout), men ikke maksimalt
  tilgængeligt – en outbox ville give fremad-genopretning."

### 10. Basket/Catalog sender replies uden publisher confirms

- **Fund:** `CreateChannelAsync` uden `CreateChannelOptions`, `mandatory: false`, `//TODO:`
  (`src/BasketService.api/Messaging/Producers/BasketRabbitMQReplyProducer.cs:28-47`; Catalog tilsvarende).
- **Forbedring:** **Guaranteed Delivery** som i Order/Inventory (confirms + mandatory), og ack af
  requestet først efter bekræftet reply.
- **Svar:** "Order og Inventory har fuld Guaranteed Delivery; Basket og Catalog mangler publisher
  confirms på replies, så et reply kan i sjældne tilfælde tabes. Før bekræftelsen fanger
  deadline-workeren det; for `BasketCheckoutCompleted`/`BasketCheckoutReleased` gør den ikke (punkt 3)."

### 11. Kun én instans pr. service; Order mangler prefetch

- **Fund:** Azure Free F1, ingen skalering; `OrderCheckoutReplyConsumer` har ingen `BasicQosAsync`.
  Inventorys retry med `Task.Delay` blokerer køen i op til 22 s (prefetch 1, `InventoryCheckoutRequestConsumer.cs:15-16`, `:96`).
- **Forbedring:** **Competing Consumers** (flere instanser; handlers er idempotente), prefetch i
  Order, og retry via **delay-kø/DLX-TTL** i stedet for `Task.Delay` i consumeren.
- **Svar:** "Opsætningen er klar til competing consumers (prefetch 1, idempotente handlers), men vi
  kører én instans pr. service af økonomiske grunde."

### 12. Data i to kopier: katalog, kurv og ordrer

- **Fund:** Butikken læser `CatalogDb` (`src/Infrastructure/Dependencies.cs:32-33`), admin skriver til
  CatalogService-databasen; kurven ligger i både monolit og BasketService (bro ved checkout); gamle
  ordrer i `CatalogDb`, nye i OrderService.
- **Forbedring:** **Event-Carried State Transfer** (Catalog publicerer `CatalogItemChanged`), eller
  migrér butikkens katalogvisning til CatalogService; datamigrering af gamle ordrer.
- **Svar:** "Det er Strangler Fig midt i processen: koden er flyttet, men data er ikke fuldt migreret.
  Næste skridt er events fra Catalog eller at lade butikken læse fra CatalogService."

### 13. Ingen Basket/Catalog-tests; deploy uden test-gate

- **Fund:** 0 tests for Basket og Catalog; `basket.yml`/`catalog.yml` har intet test-trin; `main`
  har ingen `required_status_checks` (`gh api …/protection`).
- **Forbedring:** Unit tests af handlers, required status checks på `main`, deploy betinget af tests.
- **Svar:** "Order, Inventory og gateway er godt testet; Basket og Catalog er ikke, og CI blokerer ikke
  merge ved rød build – det ville jeg rette først i pipelinen."

### 14. Ingen central logging, tracing eller health checks i tre services

- **Fund:** Se afsnit 10. Ingen ELK, ingen OpenTelemetry; Basket/Catalog/Inventory uden health checks;
  `CheckoutProcessManager` logger intet.
- **Forbedring:** Serilog/OpenTelemetry → ELK eller App Insights; `CheckoutId` i log-scope; trace-context i AMQP-headers.
- **Svar:** "Korrelationen findes i beskederne (CheckoutId/CorrelationId/CausationId), men ikke i
  en central log. Det er den største drifts-mangel."

### 15. Arvede hemmeligheder i et offentligt repo

- **Fund:** `src/ApplicationCore/Constants/AuthorizationConstants.cs:5`, `:8`, `:11`; `docker-compose.yml:23`;
  `src/Web/appsettings.Docker.json:3-4`; `src/PublicApi/appsettings.Docker.json:3-4`;
  `src/Web/key-768c1632-….xml`. Repoet er offentligt.
- **Forbedring:** Slet og rotér; secret scanning; Key Vault/App Settings.
- **Svar:** "Vores egne Azure-hemmeligheder ligger i App Settings og GitHub Secrets; de committede
  værdier er demo-værdier arvet fra eShopOnWeb, som burde være fjernet."

### 16. Mindre fund

| Fund | Kode |
|---|---|
| `CatalogLookupRejected` håndteres af Order, men sendes aldrig af Catalog | `CheckoutProcessManager.cs:374-384`; grep i Catalog |
| Prepare gør forbigående DB-fejl til permanent afvisning (bred `catch (Exception)`) | `PrepareBasketForCheckoutHandler.cs:33-37` |
| `CompleteBasketCheckout` med forkert køber → intet reply | `BasketService.cs:141-145` |
| Inventory ignorerer `ReplyTo` og sender til fast kø | `InventoryCheckoutReplyProducer.cs:28` |
| `BasketApiClient`-stien (`basket/…`) passer ikke til gatewayens `/api/baskets/…` | `src/Web/Services/BasketApiClient.cs:46`; `src/ApiGateway/appsettings.json:117-121` |
| Hardcodet leveringsadresse | `src/Web/Pages/Basket/Checkout.cshtml.cs:85`, `:114` |
| Startstatus på statussiden serialiseres i PascalCase men læses i camelCase | `CheckoutProcessing.cshtml:31` vs. `:71` |
| `await Task.Delay(1000)` i katalogliste (arvet) | `src/CatalogService.api/EndPoints/CatalogItemEndpoints/CatalogItemListPagedEndpoint.cs:42` |
| `global.json` = SDK 10, CLAUDE.md siger 8 | `global.json:3` |
| `docs/status.md` siger squash merge, git viser merge-commits | afsnit 12.7 |
| Kontraktbrud: Catalog tillader varenavne > 50 tegn, Order gemmer max 50 → `DbUpdateException`, reply i DLQ, timeout | `src/OrderService.api/Data/Config/OrderItemConfiguration.cs:15-17`; `CheckoutProcessManager.cs:507`; 3.3.5 |
| Circuit breakeren beskytter ikke monolittens routes (kun routes med `Metadata.Service`) | `src/ApiGateway/Middleware/GatewayCircuitBreakerMiddleware.cs:32-36` |
| Order og Basket starter, selv om migrationen fejler (fejlen logges og sluges); seed-retry uden pause | `src/OrderService.api/Program.cs:61-69`, `Data/OrderContextSeed.cs:27-35`; `src/BasketService.api/Program.cs:107-115` |
| Gatewayens lokale porte matcher ikke servicenes launch-profiler (services skal startes med `--urls`) | `src/ApiGateway/appsettings.Development.json` |
| Statussiden fanger kun `HttpRequestException`; en 10-s timeout giver 500 (scriptet poller videre) | `src/Web/Pages/Basket/CheckoutProcessing.cshtml.cs:79-83` |
| Checkouts uden `DeadlineAt` (fra før feltet fandtes) annulleres aldrig | `ExpiredCheckoutsSpec.cs:14`; kommentar `CheckoutProcess.cs:25-28` |
| Blandet tid: `DateTimeOffset.Now` (oprettelse, deadline) og `UtcNow` (afstemning) – virker, men er inkonsekvent; `TimeProvider` ville gøre det testbart | `CheckoutProcess.cs:12`; `CheckoutDeadlineWorker.cs:46`, `:77`; `CheckoutProcessManager.cs:423`, `:639` |
