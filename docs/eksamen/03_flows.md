# 03 · Flows trin for trin

> Dette afsnit beskriver, hvad koden **faktisk gør** – ikke hvad den burde gøre. Hvor koden har et hul,
> står det eksplicit. Alle linjenumre henviser til arbejdskopien.

---

## 3.1 Tilstandsmaskinen bag checkout

Checkout-sagaen er en tilstandsmaskine, der gemmes i tabellen `CheckoutProcesses`
(`src/OrderService.api/Entities/OrderAggregate/CheckoutState.cs:3-14`). Kommentaren i
`src/OrderService.api/Services/CheckoutProcessManager.cs:17-21` beskriver den normale vej og fejlsporet.

```mermaid
stateDiagram-v2
    [*] --> AwaitingBasket: POST api/orders/checkouts
    AwaitingBasket --> AwaitingCatalog: BasketPrepared
    AwaitingBasket --> Failed: BasketPreparationRejected
    AwaitingCatalog --> AwaitingStockReservation: CatalogItemsReturned (alle varer fundet)
    AwaitingCatalog --> ReleasingBasket: vare mangler / CatalogLookupRejected
    AwaitingStockReservation --> AwaitingStockConfirmation: StockReserved
    AwaitingStockReservation --> ReleasingBasket: StockReservationRejected (almindelig)
    AwaitingStockReservation --> ReleasingStock: StockReservationRejected (CheckoutBindingMismatch / ReservationItemsMismatch)
    AwaitingStockConfirmation --> OrderConfirmedCleanupPending: StockReservationConfirmed (ordre = Confirmed)
    AwaitingStockConfirmation --> ReleasingStock: StockConfirmationRejected
    OrderConfirmedCleanupPending --> Completed: BasketCheckoutCompleted
    ReleasingStock --> ReleasingBasket: StockReservationReleased / StatusReturned = Released
    ReleasingStock --> ReleasingStock: ny release / status-forespørgsel (30 s) / NeedsAttention
    ReleasingBasket --> Failed: BasketCheckoutReleased
    AwaitingBasket --> ReleasingBasket: deadline (2 min), ingen ordre
    AwaitingCatalog --> ReleasingBasket: deadline, ingen ordre
    AwaitingStockReservation --> ReleasingStock: deadline, ordre findes
    AwaitingStockReservation --> ReleasingBasket: deadline, ordre blev ikke oprettet
    AwaitingStockConfirmation --> ReleasingStock: deadline, ordre findes
    Completed --> [*]
    Failed --> [*]
```

**Hvorfor en gemt tilstandsmaskine og ikke én metode, der venter?** Fordi checkout kan tage sekunder
eller minutter (en service kan være nede), og OrderService kan genstarte undervejs. Ved at gemme
tilstand og `ExpectedCorrelationId` i databasen kan en hvilken som helst instans af Process Manageren
tage over, når næste reply kommer (`CheckoutProcessManager.cs:192-206`). Det er præcis forskellen på
en *Process Manager* og en simpel synkron *Request-Reply-klient*.

Tilstande og hvem der "ejer" overgangen:

| Overgang | Udløst af | Kode |
|---|---|---|
| → `AwaitingBasket` | HTTP POST | `CheckoutProcess.cs:35-43` (konstruktør), gemt i `StartCheckoutEndpoint.cs:52-54` |
| Fremad-overgange | Reply fra RabbitMQ | `CheckoutProcessManager.HandleReplyAsync`, `:192-390` |
| Timeout-overgange | `CheckoutDeadlineWorker` hvert 10. s | `Workers/CheckoutDeadlineWorker.cs:15`, `:70-97` → `CheckoutProcessManager.CancelAsync`, `:125-154` |
| Afstemning i `ReleasingStock` | `CheckoutDeadlineWorker` | `CheckoutDeadlineWorker.cs:44-68` → `ReconcileStockReleaseAsync`, `:156-177` |

---

## 3.2 Happy path: fra "Pay now" til gemt ordre

Forudsætning: Web-konfigurationen `CheckoutService:UseOrderService = true`
(`src/Web/Configuration/CheckoutServiceSettings.cs:14`). Standarden er `false` (kommentar
`src/Web/Configuration/ConfigureWebServices.cs:19-20`) – så bruger Web monolittens gamle checkout
(se 3.4.1). Nøglen findes ikke i nogen `appsettings*.json` i `src/Web` (grep: **Ikke fundet i
koden**), så den skal sættes som miljøvariabel/App Setting (`CheckoutService__UseOrderService`).

### 3.2.1 Sekvensdiagram

```mermaid
sequenceDiagram
    autonumber
    actor K as Kunde (browser)
    participant W as Web (monolit)
    participant B as BasketService
    participant O as OrderService
    participant MQ as RabbitMQ
    participant C as CatalogService
    participant I as InventoryService

    K->>W: GET /Basket/Checkout (CheckoutKey = ny Guid)
    K->>W: POST /Basket/Checkout (Pay now)
    W->>B: HTTP POST basket/{buyerId}/items (pr. linje) + PUT quantities
    B-->>W: basketId
    W->>O: HTTP POST api/orders/checkouts (Idempotency-Key = CheckoutKey)
    O->>O: Gem CheckoutProcess (AwaitingBasket), gem ExpectedCorrelationId
    O->>MQ: PrepareBasketForCheckout → basket.requests (persistent, confirm)
    O-->>W: 202 Accepted + StatusUrl
    W-->>K: Redirect /Basket/CheckoutProcessing?checkoutId=…
    MQ->>B: PrepareBasketForCheckout
    B->>MQ: BasketPrepared → order.checkout.replies (ReplyTo)
    MQ->>O: BasketPrepared
    O->>O: Gem linjer, AwaitingCatalog, nyt CorrelationId
    O->>MQ: GetCatalogItemsByIds → catalog.requests
    MQ->>C: GetCatalogItemsByIds
    C->>MQ: CatalogItemsReturned → order.checkout.replies
    MQ->>O: CatalogItemsReturned
    O->>O: Snapshot navn/pris/billede, opret Order (PendingInventory)
    O->>MQ: ReserveStock → inventory.requests
    MQ->>I: ReserveStock
    I->>I: Reservér alle linjer i én DB-transaktion
    I->>MQ: StockReserved → order.checkout.replies
    MQ->>O: StockReserved
    O->>MQ: ConfirmStockReservation → inventory.requests
    MQ->>I: ConfirmStockReservation
    I->>MQ: StockReservationConfirmed
    MQ->>O: StockReservationConfirmed
    O->>O: Order.Confirm() + OrderConfirmedCleanupPending (én SaveChanges)
    O->>MQ: CompleteBasketCheckout → basket.requests
    MQ->>B: CompleteBasketCheckout
    B->>B: Slet kurven
    B->>MQ: BasketCheckoutCompleted
    MQ->>O: BasketCheckoutCompleted
    O->>O: Completed
    loop hvert 2 s (5 s efter 30 s)
        K->>W: GET CheckoutProcessing?handler=Status
        W->>O: HTTP GET api/orders/checkouts/{id}
        O-->>W: { status: Processing | Completed | Failed }
    end
    W->>W: Ryd monolittens kurv (når Completed)
    W-->>K: "Thanks for your Order!" + ordrenummer
```

### 3.2.2 Trin for trin med fil og linje

**A. Web – kunden trykker "Pay now"**

1. **Siden vises**: `CheckoutModel.OnGet` laver en ny `CheckoutKey = Guid.NewGuid()`
   (`src/Web/Pages/Basket/Checkout.cshtml.cs:60`), som sendes med som skjult felt (`[BindProperty]`,
   `:55-56`). Kommentaren (`:51-54`) forklarer: "en dobbeltklik eller et genforsøg på samme side giver
   den samme checkout og ikke to". Det er klientsiden af **Idempotent Receiver**.
2. **POST**: `OnPost` (`:64-96`) opdaterer først mængderne i monolittens egen kurv (`:75-76`), og
   hvis `UseOrderService` er slået til, kaldes `StartCheckoutAtOrderServiceAsync` (`:78-82`).
3. **Hardcodet adresse**: `new CheckoutAddress("123 Main St.", "Kent", "OH", "United States",
   "44240")` (`:114`) – der findes ingen adresseformular (kommentar `:113`).
4. **Kurv-broen**: Monolitten ejer stadig kurven, men OrderService henter linjerne hos BasketService.
   Derfor kopierer Web kurven over i BasketService via HTTP (`:121-124`):
   `_basketApiClient.ReplaceBasketAsync(buyerId, lines)`. I `src/Web/Services/BasketApiClient.cs:42-48`
   postes hver linje til `basket/{buyerId}/items`, og `:59-60` sætter mængder med
   `PUT basket/{id}/items/quantities` (linjer fra tidligere forsøg sættes til 0, kommentar `:50`).
   Returnerer BasketServices `basketId` (`:67`). Dette er en **HTTP-bro / adapter** mellem gammel og
   ny kurv – nærmest et lille **Anti-Corruption Layer** (oversætter monolittens kurvmodel til
   BasketService' API). Det er *ikke* en Messaging Bridge i EIP-forstand, fordi der ikke er to
   messaging-systemer involveret (se 5.1).
5. **Start checkout**: `_checkoutApiClient.StartAsync(checkoutKey, basketServiceBasketId, buyerId,
   address)` (`Checkout.cshtml.cs:134`). I `src/Web/Services/CheckoutApiClient.cs:30-34` sendes
   `POST api/orders/checkouts` med headeren `Idempotency-Key`. HttpClient har `Timeout = 10 s` og
   `BaseAddress` fra `CheckoutService:BaseUrl` (standard `http://localhost:5233/`)
   (`src/Web/Configuration/ConfigureWebServices.cs:22-27`). Kommentaren siger, at BaseUrl er
   "gatewayens adresse (eller OrderService direkte under udvikling)" (`:19`).
6. **Svar**: 202 → `Accepted` (`CheckoutApiClient.cs:40-43`); 409 → `Conflict`; 400 → `Rejected`;
   alt andet, `HttpRequestException` og timeout → `Unavailable` (`:47-71`). Ved `Accepted` redirectes
   til `CheckoutProcessing?checkoutId=…` (`Checkout.cshtml.cs:138-139`); ellers vises fejlen, og
   **samme** `CheckoutKey` genbruges (`:154`), så et nyt klik er et ægte genforsøg.

**B. OrderService – sagaen startes**

7. `StartCheckoutEndpoint.HandleAsync` validerer, tjekker idempotens og aktiv checkout på kurven,
   gemmer `CheckoutProcess` i `AwaitingBasket` (`src/OrderService.api/Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs:16-54`)
   – detaljer i 2.1.3.
8. `manager.AdvanceOrderAsync(checkoutId)` (`:57`) → løkken (`CheckoutProcessManager.cs:58-67`) →
   `HandleAwaitingBasketAsync` (`:431-435`) → `SendPrepareBasketAsync` (`:444-456`): nyt
   `CorrelationId`, **gemt før afsendelse** (`:446-448`), derefter `SendAsync` til `basket.requests`.
9. `CheckoutRequestProducer.SendAsync` (`src/OrderService.api/Producers/CheckoutRequestProducer.cs:18-77`):
   - bygger kuverten med `ReplyTo = "order.checkout.replies"` (`:28-37`),
   - åbner en kanal med **publisher confirms** (`:42-46`),
   - deklarerer målkøen som durable (`:49-55`),
   - sætter AMQP-properties inkl. `CorrelationId`, `ReplyTo`, `MessageId`, `Type` og
     `DeliveryMode = Persistent` (`:59-67`),
   - publicerer på default-exchange med routing key = kønavn og `mandatory: true` (`:70-76`).
   Fordi tracking er slået til, venter `BasicPublishAsync` på brokerens ack (kommentar i
   `Interfaces/ICheckoutRequestProducer.cs:6-7`: "Returnerer først, når RabbitMQ har bekræftet beskeden").
10. Endpointet svarer **202 Accepted** med `StatusUrl` (`StartCheckoutEndpoint.cs:59`, `:62-71`).

**C. Basket – forbered kurven**

11. `BasketRabbitMqRequestConsumer` (prefetch 1, `src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs:30-34`)
    læser beskeden, deserialiserer `BasketMessageEnvelope` (`:52-54`) og gemmer `ReplyTo` og
    `CorrelationId` fra AMQP-properties i en `BasketReplyContext` (`:56-58`) – **Return Address**.
12. `BasketMessageProcessor.ProcessRequestAsync` (`src/BasketService.api/Messaging/Processors/BasketMessageProcessor.cs:37-61`):
    deserialiserer til en konkret beskedtype (`:42`), dispatcher til handleren (`:44-46`), og bygger
    – for checkout-requests – en hel reply-kuvert (`:52-54`) via `BasketReplyEnvelope.Build`.
13. `PrepareBasketForCheckoutHandler` (`src/BasketService.api/Messaging/Handlers/PrepareBasketForCheckoutHandler.cs:18-38`)
    kalder `BasketService.PrepareBasket` (`src/BasketService.api/Services/BasketService.cs:101-128`):
    kurven skal findes (`:106`), tilhøre køberen (`:108-112`) og ikke være tom (`:114-117`); ellers
    kastes en exception, som handleren fanger og oversætter til `BasketPreparationRejected` (`:28-37`).
    **Bemærk:** kurven bliver **ikke låst eller frosset** – metoden læser kun linjerne (`:119-127`).
14. Reply publiceres til `ReplyTo` (`src/BasketService.api/Messaging/Producers/BasketRabbitMQReplyProducer.cs:41-47`),
    persistent, men **uden publisher confirms** og med `mandatory: false`.
15. Request ackes **efter** reply er sendt (`BasketRabbitMqRequestConsumer.cs:66-69`).

**D. Order – BasketPrepared**

16. `OrderCheckoutReplyConsumer` læser kuverten (`src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:77-80`),
    opretter et nyt DI-scope pr. besked (`:83-84`) og kalder `HandleReplyAsync` (`:86`).
17. `HandleReplyAsync` finder checkouten (`CheckoutProcessManager.cs:194`), tjekker
    `ExpectedCorrelationId` (`:201-204`) og tilstand (`:208`), gemmer linjerne som `CheckoutLine`
    (`:216-217`), flytter til `AwaitingCatalog` (`:218`), gemmer (`:220`) og kalder
    `AdvanceOrderAsync` (`:222`), som sender `GetCatalogItemsByIds` med de unikke varenumre (`:471-486`).
18. Først når alt det er lykkedes, ackes replyet (`OrderCheckoutReplyConsumer.cs:90`).

**E. Catalog – slå varer op**

19. `CatalogRabbitMQRequestConsumer` (prefetch 1, `src/CatalogService.api/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:29-33`)
    → processor → `GetCatalogItemsByIdsHandler.HandleAsync` (`src/CatalogService.api/Messaging/Handlers/GetCatalogItemsByIdsHandler.cs:16-23`)
    → `CatalogItemsReturned` med de varer, der findes.
20. Reply til `ReplyTo`, persistent, uden confirms (`src/CatalogService.api/Messaging/Producers/CatalogRabbitMQReplyProducer.cs:30-46`).

**F. Order – CatalogItemsReturned og oprettelse af ordren**

21. For hver linje findes varen i replyet (`CheckoutProcessManager.cs:233-235`); mangler én →
    `FailAsync(…, ReleasingBasket)` (`:237-241`). Ellers gemmes **snapshot** af navn, pris og billede
    (`:244`, `CheckoutLine.SetCatalogSnapshot`, `Entities/OrderAggregate/CheckoutLine.cs:20-25`).
22. `AwaitingStockReservation` (`:247-250`) → `HandleAwaitingStockReservationAsync` (`:496-515`):
    opretter `Order` med status `PendingInventory` (`:498-507`, `Order.cs:20-23`) og sender
    `ReserveStock { orderId, items }` (`:509-513`, `:520-533`).

**G. Inventory – reservér og bekræft**

23. `InventoryCheckoutRequestConsumer` (prefetch 1, `src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:36-37`)
    → `ProcessAsync` (`:54-99`) → `InventoryCheckoutHandler.HandleAsync`
    (`src/InventoryService.api/Services/InventoryCheckoutHandler.cs:11-40`). Handleren validerer
    kuverten – bl.a. at `ReplyTo` er præcis `order.checkout.replies` (`:14-19`) – og vælger handling
    efter `MessageType` (`:21-28`).
24. `ReserveAsync` (`:42-90`) → `StockService.ReserveForCheckoutAsync` (`src/InventoryService.api/Services/StockService.cs:60-62`)
    → `ReserveAsync` (`:69-126`): i **én databasetransaktion** (`InTransactionAsync`, `:204-223`)
    tjekkes først, om der allerede findes en reservation for ordren (idempotens, `:74-85`); ellers
    læses (tracked, **uden lås**) og tjekkes hver vare (`GetStockForUpdateAsync`, `:88-95`; samtidige
    ændringer opdages først ved commit via `RowVersion` og prøves igen op til 5 gange, `:204-223`), og først når alle linjer er ok,
    reserveres de (`:120-124`). Mangler lager, gemmes en *afvist* reservation (`:113-117`).
25. Replyet bygges med samme `CheckoutId` og `CorrelationId` og `CausationId = request.MessageId`
    (`InventoryCheckoutHandler.cs:30-39`) og sendes af `InventoryCheckoutReplyProducer`
    (`src/InventoryService.api/Producers/InventoryCheckoutReplyProducer.cs:9-33`) med **publisher
    confirms**, persistent og 10 s timeout – men til den **faste** kø `CheckoutQueues.Replies` (`:28`),
    ikke til `ReplyTo` fra requestet.
26. Først når publish er bekræftet, ackes requestet (`InventoryCheckoutRequestConsumer.cs:42-43`;
    README: "Inventory acknowledges a request after RabbitMQ confirms its reply",
    `src/InventoryService.api/README.md:129`).
27. Order: `StockReserved` → `AwaitingStockConfirmation` (`CheckoutProcessManager.cs:253-265`) →
    `ConfirmStockReservation { orderId }` (`:543-573`). Inventory: `ConfirmAsync`
    (`StockService.cs:128-138`) → `StockReservationConfirmed`.

**H. Order – bekræft ordren og ryd kurven**

28. `StockReservationConfirmed` (`CheckoutProcessManager.cs:267-287`): ordren skal stadig være
    `PendingInventory` (`:277-280`), `confirmedOrder.Confirm()` (`:282`), checkout →
    `OrderConfirmedCleanupPending` (`:284`), og **én** `SaveChanges` gemmer begge (`:285`, delt
    `DbContext`).
29. `CompleteBasketCheckout { basketId, buyerId, orderId }` sendes (`:583-612`). Basket:
    `CompleteBasketCheckoutHandler` (`src/BasketService.api/Messaging/Handlers/CompleteBasketCheckoutHandler.cs:16-23`)
    → `BasketService.CompleteBasketCheckout` (`src/BasketService.api/Services/BasketService.cs:130-150`)
    sletter kurven (`:147`). Findes kurven ikke (gentagen besked), svares der alligevel ok (`:135-139`)
    – en simpel **idempotent receiver**.
30. `BasketCheckoutCompleted` → `Completed` (`CheckoutProcessManager.cs:328-338`).

**I. Web – polling og afslutning**

31. Statussiden poller med JavaScript: første kald efter 2 s, derefter hvert 2. sekund i 30 s og
    derefter hvert 5. sekund (`src/Web/Pages/Basket/CheckoutProcessing.cshtml:52-55`, `:57-68`, `:74`).
    Der er **ingen øvre grænse** for antal forsøg; efter 30 s vises en "slow"-besked (`:65`).
32. Handleren `OnGetStatus` (`src/Web/Pages/Basket/CheckoutProcessing.cshtml.cs:66-84`) kalder
    `GET api/orders/checkouts/{id}` (`CheckoutApiClient.cs:74-85`); OrderService oversætter intern
    tilstand til `Processing`/`Completed`/`Failed` (`GetCheckoutStatusEndpoint.cs:39-48`).
33. Når status er `Completed`, ryddes monolittens kurv (`CheckoutProcessing.cshtml.cs:72-75`,
    `:91-113`) – først nu, så en mislykket checkout lader kunden beholde kurven (kommentar `:86-90`).

---

## 3.3 Fejlscenarier – hvad sker der faktisk?

Fælles regler, der gælder i alle scenarier:

| Regel | Kode |
|---|---|
| Order acker et reply først efter succesfuld behandling | `OrderCheckoutReplyConsumer.cs:86-90` |
| Order nacker **uden requeue** ved enhver exception → DLX `eshop.checkout.dead` → `order.checkout.replies.dead` | `:92-99`, kø-argumenter `:56-68` |
| Basket og Catalog nacker uden requeue; deres køer har **ingen DLX** → beskeden er tabt | `BasketRabbitMqRequestConsumer.cs:71-81`, `:36-42`; `CatalogRabbitMQRequestConsumer.cs:70-80`, `:35-41` |
| Inventory nacker uden requeue efter retry; DLX kun hvis en **broker-policy** er sat manuelt | `InventoryCheckoutRequestConsumer.cs:33-35`, `:44-46`; README `:126` |
| Unackede beskeder leveres igen, hvis consumerens kanal/forbindelse lukker (RabbitMQ-standard, ikke kode) | – |
| Et reply med forkert `CorrelationId` eller i forkert tilstand ignoreres **og ackes** | `CheckoutProcessManager.cs:201-204`, `:387-388` |
| Deadline: 2 min efter oprettelse annulleres checkouts i de fire ventetilstande | `CheckoutProcess.cs:23`, `:42`; `ExpiredCheckoutsSpec.cs:14-19` |
| Worker-interval 10 s; afstemningsinterval for lager 30 s | `CheckoutDeadlineWorker.cs:15`; `CheckoutProcessManager.cs:28` |

### 3.3.1 Basket er nede (processen kører ikke)

1. Order publicerer `PrepareBasketForCheckout`. Køen `basket.requests` er durable, og beskeden er
   persistent og bekræftet af brokeren (`CheckoutRequestProducer.cs:42-76`), så **beskeden venter
   sikkert i køen** (Guaranteed Delivery). Web får 202.
2. Checkouten står i `AwaitingBasket`. Web poller og viser "Processing".
3. Efter 2 min (+ op til 10 s) finder `CancelExpiredCheckoutsAsync` den (`CheckoutDeadlineWorker.cs:77`)
   og kalder `CancelAsync` (`:88`).
4. `CancelAsync` (`CheckoutProcessManager.cs:125-154`): tilstanden er tilladt (`:134-140`), der
   findes ingen ordre (`:142`), så `nextState = ReleasingBasket` (`:149`); `FailAsync("Checkout timed
   out", …)` gemmer årsag og tilstand (`:152`, `:685-691`); `AdvanceOrderAsync` (`:153`) →
   `SendReleaseBasketAsync` med **nyt CorrelationId** (`:664-677`).
5. `ReleaseBasketCheckout` lægger sig i `basket.requests` **bag** den gamle `PrepareBasketForCheckout`.
6. Når Basket starter igen, behandles beskederne i FIFO-rækkefølge (prefetch 1):
   - `PrepareBasketForCheckout` → `BasketPrepared` med det **gamle** CorrelationId → Order ignorerer
     det (`:201-204`) og acker.
   - `ReleaseBasketCheckout` → `ReleaseBasketCheckoutHandler` returnerer bare `BasketCheckoutReleased`
     (`src/BasketService.api/Messaging/Handlers/ReleaseBasketCheckoutHandler.cs:10-15` – handleren gør
     intet andet, fordi Prepare aldrig låste kurven) → Order: `ReleasingBasket → Failed` (`:351-361`).
7. Web viser "We could not complete your order … Checkout timed out".

**Hul:** Kommer Basket **aldrig** tilbage, står checkouten i `ReleasingBasket` for evigt.
`ExpiredCheckoutsSpec` dækker kun de fire ventetilstande (`ExpiredCheckoutsSpec.cs:16-19`), og der
er ingen genafsendelse af `ReleaseBasketCheckout`. Kunden ser "Processing" uendeligt
(polling uden grænse, `CheckoutProcessing.cshtml:57-68`).

**Følgevirkning – køberen kan ikke checke ud igen:** Broen genbruger købers eksisterende kurv i
BasketService (`AddItemToBasket` slår op på brugernavn, `src/BasketService.api/Services/BasketService.cs:24-31`),
så næste checkout får **samme `basketId`**. `ActiveCheckoutByBasketIdSpec` regner alt andet end
`Completed`/`Failed` som aktivt (`src/OrderService.api/Specifications/ActiveCheckoutByBasketIdSpec.cs:13-15`),
og Order svarer **409** "The basket already has a checkout in progress" (`StartCheckoutEndpoint.cs:45-50`)
→ Web viser "A checkout is already in progress …" (`src/Web/Pages/Basket/Checkout.cshtml.cs:141-143`).
En hængende checkout blokerer altså køberen permanent (det samme gælder `OrderConfirmedCleanupPending`,
3.3.4, og så længe en checkout står i `ReleasingStock`).

**Basket nede, når `CompleteBasketCheckout` eller `ReleaseBasketCheckout` sendes:** Beskeden venter i
den durable kø, men der er **ingen deadline** i `OrderConfirmedCleanupPending`/`ReleasingBasket`.
Kommer Basket tilbage, behandles den, og sagaen afsluttes (`Completed`/`Failed`); kommer Basket aldrig
tilbage, hænger checkouten (se ovenfor).

### 3.3.2 Basket svarer forkert

| Situation | Hvad Basket gør | Hvad Order gør |
|---|---|---|
| Kurven findes ikke / tilhører en anden køber / er tom | `PrepareBasket` kaster (`BasketService.cs:106`, `:108-112`, `:114-117`); handleren fanger alt og returnerer `BasketPreparationRejected(ex.Message)` (`PrepareBasketForCheckoutHandler.cs:28-37`) | `FailAsync(…, Failed)` direkte – intet er låst, så intet skal kompenseres (`CheckoutProcessManager.cs:363-372`) |
| Basket-DB nede under Prepare | Samme catch-all → `BasketPreparationRejected` med exception-teksten | `Failed`. **Bemærk:** exception-tekst sendes til Order og vises til kunden via `FailureReason` (`GetCheckoutStatusEndpoint.cs:33`) |
| Reply-JSON kan ikke parses som kuvert | – | `JsonSerializer.Deserialize` kaster (`OrderCheckoutReplyConsumer.cs:79`) → nack uden requeue → **`order.checkout.replies.dead`**. Checkouten venter til deadline (3.3.1, trin 3-7) |
| Reply-payload har forkert form (fx felt-type) | – | `envelope.Payload.Deserialize<…>` kaster `JsonException` → samme som ovenfor (DLQ + deadline) |
| Reply-payload er `null` | – | `if (payload is null) return;` (fx `:211-214`) → **ack og ingenting**. Checkouten venter til deadline |
| Ukendt `MessageType` | – | `default: return;` (`:387-388`) → ack og ignoreret |

### 3.3.3 Basket svarer for sent

Svarer Basket efter deadline, har Order allerede skiftet `ExpectedCorrelationId` (trin 4 i 3.3.1).
Det sene `BasketPrepared` ignoreres ved `:201-204` og ackes. Det er **Correlation Identifier** brugt
som beskyttelse mod forældede replies – svarende til *Message Expiration* på modtagersiden, selv
om der ikke er sat TTL på beskeden.

### 3.3.4 Basket crasher midt i behandlingen

- **Før ack**: Basket har prefetch 1 og manuel ack (`BasketRabbitMqRequestConsumer.cs:30-34`,
  `:84-88`). Dør processen, lukker forbindelsen, og RabbitMQ leverer den unackede besked igen.
  Er reply allerede sendt, får Order to identiske replies. Det andet ignoreres normalt allerede af
  CorrelationId-tjekket (`:201-204`), fordi Order ved behandlingen af det første reply har sendt næste
  request med et **nyt** `ExpectedCorrelationId` (fx `:473-478`). Kun ved slut-overgangene
  (`BasketCheckoutCompleted`, `BasketCheckoutReleased`, `BasketPreparationRejected`), hvor intet nyt id
  sættes, er det tilstandsvagten (`case … when State == …`, fx `:328`, `:351`, `:363`), der stopper dubletten.
- **Under `CompleteBasketCheckout`**: Kaster `CompleteBasketCheckout` (fx DB nede) uden for en
  try/catch i handleren (`CompleteBasketCheckoutHandler.cs:16-23`), nacker consumeren uden requeue
  (`BasketRabbitMqRequestConsumer.cs:76-80`), og fordi `basket.requests` ikke har DLX, er beskeden
  **tabt**. Order står i `OrderConfirmedCleanupPending` for evigt: tilstanden er ikke med i
  `ExpiredCheckoutsSpec`, og der er ingen retry. Ordren **er** bekræftet i databasen, men kunden
  ser "Processing", og monolittens kurv ryddes aldrig (den ryddes kun ved `Completed`,
  `CheckoutProcessing.cshtml.cs:72-75`). Kommentaren i Order (`CheckoutProcessManager.cs:579-581`)
  siger, at checkouten "kan forsøges igen" – men der findes ingen kode, der gør det.

### 3.3.5 Catalog er nede, svarer forkert, svarer for sent

| Scenarie | Faktisk forløb |
|---|---|
| Nede | `GetCatalogItemsByIds` venter i `catalog.requests` (durable, `CatalogRabbitMQRequestConsumer.cs:35-41`). Deadline → `CancelAsync` fra `AwaitingCatalog` (`CheckoutProcessManager.cs:134-140`) → ingen ordre (`:142`, `:149`) → `ReleasingBasket` → `ReleaseBasketCheckout` (`:664-677`) → `Failed` (som 3.3.1). Det sene `CatalogItemsReturned` ignoreres (CorrelationId, `:201-204`) |
| Catalog sender data, der bryder Orders regler | Catalog tillader varenavne af vilkårlig længde (`nvarchar(max)`, `src/CatalogService.api/Migrations/20261019110559_InitialCreate.cs`), men Order gemmer `ProductName` med max 50 tegn (`src/OrderService.api/Data/Config/OrderItemConfiguration.cs:15-17`). Forløb: `CatalogItemsReturned` gemmer snapshot og tilstand `AwaitingStockReservation` (`:244-248`, `CheckoutLine` har ingen længdegrænse) → `AddAsync(order)` (`:507`) kaster `DbUpdateException` → nack → `order.checkout.replies.dead` → checkout uden ordre → deadline → `ReleasingBasket` → `Failed` "Checkout timed out". Samme forløb, hvis `PictureUri` er tom (`Guard` i `CatalogItemOrdered.cs:15`). Et konkret argument for contract tests |
| En vare findes ikke | Catalog returnerer bare de varer, der findes (`GetCatalogItemsByIdsHandler.cs:20-22`); Order opdager den manglende vare (`CheckoutProcessManager.cs:235-242`) → `ReleasingBasket` → `Failed` |
| `CatalogLookupRejected` | Order kan håndtere den (`:374-384`), men Catalog **sender den aldrig** (grep i `src/CatalogService.api` efter `CatalogLookupRejected`: **Ikke fundet i koden**) |
| Exception i Catalog (fx DB nede) | Ingen catch i handleren → consumer nacker uden requeue (`CatalogRabbitMQRequestConsumer.cs:70-80`), ingen DLX → **tabt**. Order venter til deadline → `ReleasingBasket` → `Failed` |
| Crash før ack | Manuel ack efter publish (`CatalogRabbitMQRequestConsumer.cs:65-68`) → redelivery → nyt opslag → evt. dobbelt `CatalogItemsReturned`; det andet ignoreres af CorrelationId-tjekket, fordi Order allerede har sendt `ReserveStock` med nyt id (`CheckoutProcessManager.cs:201-204`, `:522-525`) |

### 3.3.6 Inventory er nede

Dette er det mest interessante scenarie, fordi ordren allerede er oprettet, og en reservation kan
"nå frem" efter timeout.

1. `ReserveStock` ligger i `inventory.requests`. Checkout: `AwaitingStockReservation`; ordre:
   `PendingInventory`.
2. Deadline → `CancelAsync`: ordren findes og er ikke bekræftet (`:142-145`) → `order.Reject()`
   (`:147`) → `nextState = ReleasingStock` (`:149`). Kommentaren `:121-123`: "lageret frigives først
   (reservationen kan være nået frem, selv om svaret udeblev)".
3. `HandleReleasingStockAsync` (`:618-630`) → `SendReleaseStockAsync` (`:635-649`): nyt CorrelationId
   og `StockRecoveryDueAt = nu + 30 s` (`:639`). `ReleaseStockReservation` lægger sig **bag**
   `ReserveStock`.
4. Hvert 30. sekund, mens Inventory er nede, finder `ReconcileStockReleasesAsync` checkouten
   (`StockReleaseRecoveryDueSpec.cs:10-11`) og kalder `ReconcileStockReleaseAsync` (`:156-177`), der
   sender `GetStockReservationStatus` med **endnu et nyt CorrelationId** (`:169-176`) og sætter
   `RecoveryStatus = Retrying` (`:171`). Køen vokser altså med én status-request pr. 30 s.
5. Når Inventory starter, behandles alt i FIFO-rækkefølge:
   - `ReserveStock` → reservation oprettes, `StockReserved` sendes → **ignoreres** af Order (gammelt
     CorrelationId).
   - `ReleaseStockReservation` → reservationen frigives (`StockService.cs:146-181`) →
     `StockReservationReleased` → ignoreres, hvis en status-request er sendt siden (nyt CorrelationId).
   - Den **sidste** `GetStockReservationStatus` → `StockReservationStatusReturned { status: "Released",
     checkoutId }` (`InventoryCheckoutHandler.cs:136-144`) → matcher → `HandleStockReleaseStatusAsync`
     (`CheckoutProcessManager.cs:392-419`): `Released` og samme checkout → `FinishStockRelease`
     (`:402-408`, `CheckoutProcess.cs:94-100`) → `ReleasingBasket` → `Failed`.
6. Kompensationen er korrekt: den sene reservation frigives igen.

**Inventory nede under `ConfirmStockReservation`** (checkout i `AwaitingStockConfirmation`, lager
reserveret, ordre `PendingInventory`): `CancelAsync` behandler tilstanden som de andre ventetilstande
(`CheckoutProcessManager.cs:134-149`) → ordren afvises → `ReleasingStock` → `ReleaseStockReservation`
lægger sig bag `ConfirmStockReservation`. Når Inventory kommer tilbage, bekræftes reservationen først
(reply ignoreres – gammelt CorrelationId), og derefter **frigives den igen**, fordi Inventorys
`ReleaseAsync` kun har en vagt mod `IsReleased`, ikke mod `Confirmed` (`src/InventoryService.api/Services/StockService.cs:161-170`).
Slutresultat: ordre `Rejected`, lager frit, checkout `Failed` – konsistent.

**Hvis frigivelsen kommer før reservationen** (fx fordi `ReserveStock` aldrig blev sendt pga. crash):
Inventory opretter en "tom" reservation med status `Released` (`StockService.cs:152-159`,
`StockReservation.RecordEarlyRelease`). Kommer `ReserveStock` senere for samme ordre og checkout,
returneres den frigivne reservation (`:77-78`), og handleren svarer `StockReservationRejected`
med kode `ReservationReleased` (`InventoryCheckoutHandler.cs:78-80`). Det er en **tombstone**, der
forhindrer en sen reservation i at binde lager.

### 3.3.7 Inventory svarer forkert eller crasher

| Scenarie | Faktisk forløb |
|---|---|
| Ikke nok lager | En afvist reservation gemmes (`StockService.cs:113-117`) → `StockReservationRejected { code: "InsufficientStock" … }` → Order afviser ordren (`CheckoutProcessManager.cs:297-301`) → koden er ikke en "mismatch", så `ReleasingBasket` (`:303-305`) → `Failed`. Lager skal ikke frigives, for intet blev reserveret |
| `CheckoutBindingMismatch` / `ReservationItemsMismatch` | Order går til `ReleasingStock` (`:303-304`) – for en sikkerheds skyld |
| `StockConfirmationRejected` | Ordre afvises, `ReleasingStock` (`:310-326`) |
| `StockReleaseRejected` | Checkout bliver i `ReleasingStock`, `RecoveryStatus = NeedsAttention`, `ExpectedCorrelationId = null` (`:345-349`, `CheckoutProcess.cs:87-92`); afstemningen prøver igen efter 30 s |
| Status-svar giver ingen mening (fx ordre bekræftet, andet OrderId) | `MarkStockReleaseConflictAsync` → `NeedsAttention` (`:396-399`, `:418`) |
| Teknisk fejl (DB, broker) | Retry i consumeren efter 2, 5 og 15 s (`InventoryCheckoutRequestConsumer.cs:15-16`, `:85-97`); replyet huskes i variablen `reply`, så en genudsendelse **ikke** udfører forretningslogikken igen (`if (reply is null) { … reply = await handler.HandleAsync(…) }`, `:69-74`). Efter 4 forsøg (1 + 3 retries) → nack uden requeue (`:87-92`, `:44-46`) → DLQ hvis policy findes. Mangler `order.checkout.replies` (Order aldrig startet), returnerer brokeren replyet (`mandatory: true`), publish kaster, og samme retry-forløb sker |
| Ugyldig kuvert/JSON | `JsonException`/`ArgumentException` → ingen retry, nack straks (`:79-84`) |
| Crash før ack | Redelivery. `ReserveAsync` finder den eksisterende reservation (`StockService.cs:74-85`) og svarer det samme → idempotent |
| Samtidige ændringer på samme vare | Optimistisk concurrency → `InventoryConcurrencyException` → op til 5 forsøg i `InTransactionAsync` (`StockService.cs:204-223`) |

### 3.3.8 OrderService crasher midt i et trin

| Crash-tidspunkt | Konsekvens |
|---|---|
| Efter `ExpectReply` er gemt, før publish (`CheckoutProcessManager.cs:447-450`) | Ingen request sendt. I de fire ventetilstande venter checkouten til deadline → kompensation (3.3.1); i `ReleasingStock` gensender afstemningen efter 30 s. Men sker det for `CompleteBasketCheckout` (`:599-612`) eller `ReleaseBasketCheckout` (`:664-677`), **hænger checkouten for evigt** – ingen deadline og ingen gensendelse i de tilstande. Kommentaren `:440-443` beskriver afvejningen |
| Efter tilstandsskift er gemt, før næste request er sendt (fx `:218-222`) | Replyet er ikke acket → leveres igen ved genstart. CorrelationId passer stadig, men tilstanden er flyttet, så `case … when` matcher ikke → ack og ignoreret. Checkouten "hænger" i den nye tilstand uden afsendt request → deadline → kompensation. **Ingen fremad-genopretning** |
| Efter `Order` er oprettet, før `ReserveStock` (`:507-513`) | Ordre `PendingInventory` uden reservation. Deadline → `Reject` → `ReleasingStock` → Inventory opretter en `Released`-tombstone (3.3.6) → `ReleasingBasket` → `Failed` |
| Samtidigt reply og deadline på samme checkout | `RowVersion` (`CheckoutProcessConfiguration.cs:22`) giver `DbUpdateConcurrencyException` til den ene. Rammer det consumeren → nack → reply i DLQ; rammer det workeren → logges (`CheckoutDeadlineWorker.cs:92-95`) og prøves igen om 10 s |
| Order nede i længere tid | Replies venter i den durable `order.checkout.replies` (`OrderCheckoutReplyConsumer.cs:62-68`). Ved genstart kører consumeren backloggen igennem, og workeren tager sit første tick efter 10 s (`CheckoutDeadlineWorker.cs:15`, `:28-30`). Checkouts, hvis deadline er overskredet, bliver annulleret af workeren – hvis consumeren ikke når at behandle replyet først. Kapløbet afgøres af `RowVersion` (rækken ovenfor) |

### 3.3.9 RabbitMQ er nede

- **Ved opstart af Order**: `IConnection` oprettes synkront i en singleton-factory
  (`Program.cs:27-39`). Hosted services (`OrderCheckoutReplyConsumer`) kræver den, så servicen kan
  ikke starte uden broker (**Usikker** på præcis fejlmeddelelse; mekanismen følger af
  `GetAwaiter().GetResult()` ved første resolve).
- **Ved start af checkout**: `SendAsync` kaster i `StartCheckoutEndpoint` (`:57`) → HTTP 500 →
  `CheckoutApiClient` returnerer `Unavailable` (`CheckoutApiClient.cs:51`) → Web viser "We could not
  start your checkout right now" (`src/Web/Pages/Basket/Checkout.cshtml.cs:150`). Men `CheckoutProcess` **er
  allerede gemt** (`StartCheckoutEndpoint.cs:54`) med `ExpectedCorrelationId`. Klikker kunden igen
  med samme `CheckoutKey`, ser endpointet en eksisterende checkout med samme indhold og svarer **202
  uden at sende noget** (`:36-42`). Kunden ser "Processing", indtil deadline udløber. Er brokeren
  stadig nede, fejler `SendReleaseBasketAsync` i workeren (logges, `CheckoutDeadlineWorker.cs:92-95`),
  men tilstanden `ReleasingBasket` er allerede gemt af `FailAsync` → checkouten hænger (3.3.1, "Hul").
- **Under behandling af et reply**: Publish af næste request fejler → exception → nack → replyet
  havner i DLQ (hvis kanalen stadig lever). Den nye tilstand og det nye `ExpectedCorrelationId` er
  allerede gemt (fx `:218-220` og `:473-478`). Er den nye tilstand en af de fire ventetilstande, redder
  deadlinen det; er den `OrderConfirmedCleanupPending` (efter `:284-285`) eller `ReleasingBasket`,
  **hænger checkouten** (ingen deadline, ingen gensendelse).

### 3.3.10 Opsummering: hvem redder hvad?

| Mekanisme | Redder |
|---|---|
| Durable kø + persistent besked + publisher confirms (Order, Inventory) | Beskeder overlever broker-genstart og services, der er nede |
| Manuel ack efter behandling | Beskeder overlever en crash i consumeren (redelivery) |
| `ExpectedCorrelationId` + `case … when State` | Dubletter og forsinkede replies ignoreres (idempotent modtagelse af replies) |
| Deadline-worker (2 min) | Hængende checkouts i de fire ventetilstande annulleres og kompenseres |
| Lager-afstemning (30 s) | Uafklaret lagerfrigivelse undersøges igen |
| Tombstone i Inventory | Sen reservation efter frigivelse binder ikke lager |
| Retry i Inventory (2/5/15 s + 5 DB-forsøg) | Forbigående tekniske fejl |
| **Ikke dækket** | Hængende `ReleasingBasket` og `OrderConfirmedCleanupPending` (og dermed blokeret køber, 3.3.1); tabte beskeder i Basket/Catalog (ingen DLX); manglende outbox mellem DB-commit og publish |

---

## 3.4 Andre vigtige flows

### 3.4.1 Monolittens gamle checkout (`UseOrderService = false`, standard)

1. `CheckoutModel.OnPost` opdaterer mængder (`src/Web/Pages/Basket/Checkout.cshtml.cs:75-76`).
2. `_orderService.CreateOrderAsync(BasketModel.Id, new Address("123 Main St.", …))` (`:85`) →
   `src/ApplicationCore/Services/OrderService.cs:30-52`: læser kurven og katalogvarerne fra
   `CatalogDb`, bygger `Order` med snapshot og gemmer den i **samme database**.
3. `_basketService.DeleteBasketAsync(BasketModel.Id)` (`:86`) og redirect til `Success` (`:95`).

Alt sker **synkront i én proces og én database** – ingen beskeder, ingen saga, ingen kompensation.
Det er "før"-billedet, som sagaen erstatter. Sammenligningen er god til eksamen: i monolitten
garanterer databasen konsistensen; i microservices skal sagaen gøre det med beskeder og
kompenserende handlinger.

### 3.4.2 "My orders" via OrderService

```mermaid
sequenceDiagram
    actor K as Kunde
    participant W as Web (OrderController)
    participant O as OrderService
    K->>W: GET /order/my-orders
    alt UseOrderService = true
        W->>O: GET api/orders?buyerId={brugernavn}
        O-->>W: [OrderSummaryDto] (inkl. Status)
        W-->>K: Ordreliste (PendingInventory vises som "Processing")
    else UseOrderService = false
        W->>W: MediatR GetMyOrders → CatalogDb
        W-->>K: Ordreliste (gamle ordrer)
    end
```

- `OrderController.MyOrders` (`src/Web/Controllers/OrderController.cs:35-57`): flaget vælger
  `_orderApiClient.GetOrdersAsync(User.Identity.Name)` (`:41-46`) eller MediatR-handleren (`:54`).
  `HttpRequestException` → 503 "Your orders are temporarily unavailable" (`:47-51`).
- `OrderApiClient.GetOrderAsync` laver et **ejerskabstjek**: henter først købers liste og kun derefter
  ordren (`src/Web/Services/OrderApiClient.cs:44-61`). Monolit-stien har ikke det tjek
  (`src/Web/Features/OrderDetails/GetOrderDetailsHandler.cs:21` + `OrderWithItemsByIdSpec`, arvet fra eShopOnWeb).
- OrderService-siden: `OrderListByBuyerEndpoint` (`src/OrderService.api/Endpoints/OrderEndpoints/OrderListByBuyerEndpoint.cs:15-46`)
  og `OrderGetByIdEndpoint` (`OrderGetByIdEndpoint.cs:15-57`) – rene læsninger fra Orders egen database.
- Views genbruges uændret, fordi `OrderApiClient` mapper til monolittens view-modeller – brugeren kan
  ikke se, at data kommer fra en anden service (Strangler Fig på læsesiden).

### 3.4.3 Admin: katalog-CRUD gennem gatewayen (strangler-routing)

```mermaid
sequenceDiagram
    actor A as Admin (BlazorAdmin i browseren)
    participant G as ApiGateway (YARP)
    participant C as CatalogService
    participant P as PublicApi (monolit)
    A->>G: POST /api/catalog-items (Bearer-token)
    G->>G: Rate limit "api" (60/min/IP)
    G->>G: ServiceToggleMiddleware (Catalog er aldrig disabled)
    G->>G: Circuit breaker for valgt cluster
    alt UseCatalogService = true (Production)
        G->>C: POST /api/catalog-items
        C-->>G: 201 Created
    else UseCatalogService = false (lokalt standard)
        G->>P: POST /api/catalog-items (JWT valideres her)
        P-->>G: 201 Created
    end
    G-->>A: 201 Created
```

1. BlazorAdmin bygger URL'en som `{ApiBase}catalog-items` (`src/BlazorAdmin/Services/HttpService.cs:22`,
   `CatalogItemService.cs:31-84`); `ApiBase` er gatewayen (`src/BlazorAdmin/wwwroot/appsettings.Production.json:3`).
2. Gatewayens pipeline (`src/ApiGateway/Program.cs:72-102`): forwarded headers → (HSTS) → routing →
   **rate limiter** → **service toggle** → **circuit breaker** → **request timeout** →
   **proxy-timeout-normalisering** → YARP.
3. Routen `catalog-items` (Order -5) vinder over `public-api` (Order 0) (`src/ApiGateway/appsettings.json:50-60`, `:124-133`).
4. `ServiceRoutingFilter` har ved opstart sat `ClusterId` til `catalog-service` eller `monolith-api`
   (`ServiceRoutingFilter.cs:18-34`).
5. Klienten kan ikke se forskel – CatalogService har samme ruter og DTO'er som PublicApi.

**Forskel at kende:** Med Catalog slået til forsvinder JWT-tjekket, fordi CatalogService ikke
validerer tokens (2.3.1). Gatewayen videresender bare `Authorization`-headeren.

### 3.4.4 Admin: lagerstyring (Inventory over HTTP)

1. "Manage stock" i BlazorAdmin (`src/BlazorAdmin/Pages/CatalogItemPage/List.razor:54-56`,
   `ManageStock.razor`) → `InventoryStockService` (`src/BlazorAdmin/Services/InventoryStockService.cs:15-42`).
2. `GET/POST/PUT/DELETE {ApiBase}inventory…` → gateway-route `inventory-api`
   (`src/ApiGateway/appsettings.json:96-108`) → Inventory (`src/InventoryService.api/Endpoints/InventoryEndpoints.cs:25-34`).
3. 409 (fx "On-hand stock cannot be lower than reserved stock") og 404 vises som brugerbeskeder
   (`ManageStock.razor`, ifølge monolit-noterne `:165-174`).

Her ses **synkron** kommunikation (HTTP request/response) brugt bevidst: admin skal have et svar med
det samme, og der er ingen langvarig proces. Til sammenligning bruger checkout **asynkron** messaging.

### 3.4.5 Login og overførsel af anonym kurv (kun monolit)

`Login.cshtml.cs` (`src/Web/Areas/Identity/Pages/Account/Login.cshtml.cs:106-117`) kalder monolittens
`BasketService.TransferBasketAsync` (`:114`), som flytter kurven fra cookie-id til brugernavn i
`CatalogDb`. BasketService har et tilsvarende endpoint (`POST /basket/transfer`,
`src/BasketService.api/Endpoints/BasketEndpoints.cs:25-26`) og en besked (`TransferBasketMessage`),
men Web bruger dem ikke. Login-POST går gennem gatewayens `web-login`-route med rate limit 10/min
(`src/ApiGateway/appsettings.json:37-49`).

### 3.4.6 Baggrundsflow: deadline og afstemning (OrderService)

```mermaid
flowchart TD
    T[PeriodicTimer hvert 10 s<br/>CheckoutDeadlineWorker.cs:28-30] --> A[CancelExpiredCheckoutsAsync<br/>ExpiredCheckoutsSpec: DeadlineAt < nu og ventetilstand]
    A --> B{Ordre findes?}
    B -- nej --> RB[ReleasingBasket → ReleaseBasketCheckout]
    B -- ja, ikke Confirmed --> RS[Order.Reject + ReleasingStock → ReleaseStockReservation]
    T --> R[ReconcileStockReleasesAsync<br/>StockReleaseRecoveryDueSpec: ReleasingStock og due]
    R --> Q[GetStockReservationStatus → Inventory<br/>RecoveryStatus = Retrying]
    Q --> S{StatusReturned}
    S -- Released --> RB
    S -- Reserved/Confirmed/Rejected/Absent --> RS
    S -- uforklarlig --> NA[RecoveryStatus = NeedsAttention]
```

Koden: `src/OrderService.api/Workers/CheckoutDeadlineWorker.cs:26-97`,
`CheckoutProcessManager.CancelAsync` (`:125-154`), `ReconcileStockReleaseAsync` (`:156-177`),
`HandleStockReleaseStatusAsync` (`:392-419`). Hver checkout behandles i sit eget DI-scope, så én
fejl ikke stopper de andre (`CheckoutDeadlineWorker.cs:85-88`). Det er Process Managerens **timer**:
i EIP-bogen skal en Process Manager kunne reagere på, at en besked *ikke* kommer.
