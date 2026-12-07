# ER-diagram — hele solution'en (database-per-service)

Hver service har sin egen database. Der er **ingen foreign keys på tværs af
services** — kun logiske referencer (stiplede linjer) via `CatalogItemId`,
`BasketId`, `OrderId` og `CheckoutId`, som holdes konsistente via
RabbitMQ-beskeder og ikke af databasen.

```mermaid
erDiagram
    %% ===== CatalogService (CatalogDb) =====
    CatalogBrand ||--o{ CatalogItem : "har"
    CatalogType  ||--o{ CatalogItem : "har"

    CatalogItem {
        int Id PK
        string Name
        string Description
        decimal Price
        string PictureUri
        int CatalogTypeId FK
        int CatalogBrandId FK
    }
    CatalogBrand {
        int Id PK
        string Brand
    }
    CatalogType {
        int Id PK
        string Type
    }

    %% ===== BasketService (BasketDb) =====
    Basket ||--o{ BasketItem : "indeholder"

    Basket {
        int Id PK
        string BuyerId
    }
    BasketItem {
        int Id PK
        int BasketId FK
        int CatalogItemId "logisk ref -> Catalog"
        decimal UnitPrice
        int Quantity
    }

    %% ===== OrderService (OrderDb) =====
    Order ||--o{ OrderItem : "indeholder"
    CheckoutProcess ||--o{ CheckoutLine : "indeholder"
    CheckoutProcess ||--o| Order : "resulterer i (CheckoutId, unik)"

    Order {
        int Id PK
        string BuyerId
        datetimeoffset OrderDate
        string Status
        guid CheckoutId "unik, nullable"
        string ShipToAddress "owned: Street, City, State, Country, ZipCode"
    }
    OrderItem {
        int Id PK
        int OrderId FK
        decimal UnitPrice
        int Units
        string ItemOrdered "owned: CatalogItemId, ProductName, PictureUri"
    }
    CheckoutProcess {
        guid CheckoutId PK
        string State
        int BasketId "logisk ref -> Basket"
        string BuyerId
        string ShipToAddress "owned"
        datetimeoffset CreatedAt
        datetimeoffset DeadlineAt
        string FailureReason
        guid ExpectedCorrelationId
        datetimeoffset StockRecoveryDueAt
        string RecoveryStatus
        byte_array RowVersion
    }
    CheckoutLine {
        int Id PK
        guid CheckoutId FK
        int CatalogItemId "logisk ref -> Catalog"
        int Quantity
        string ProductName
        decimal UnitPrice
        string PictureUri
    }

    %% ===== InventoryService (InventoryDb) =====
    StockReservation ||--o{ ReservationItem : "indeholder"

    InventoryItem {
        int Id PK
        int CatalogItemId "logisk ref -> Catalog"
        int Quantity
        int ReservedQuantity
        byte_array RowVersion
    }
    StockReservation {
        int Id PK
        int OrderId "logisk ref -> Order"
        guid CheckoutId "unik, logisk ref -> Checkout"
        string Status
        string RejectionCode
        string RejectionReason
        byte_array RowVersion
    }
    ReservationItem {
        int Id PK
        int ReservationId FK
        int CatalogItemId "logisk ref -> Catalog"
        int Quantity
    }
```

## Logiske referencer på tværs af services (ingen FK)

| Fra | Felt | Til | Holdes konsistent via |
|---|---|---|---|
| BasketItem | `CatalogItemId` | CatalogItem | Basket slår pris/navn op via Catalog API |
| CheckoutProcess | `BasketId` | Basket | Checkout-beskeder (RabbitMQ) |
| CheckoutLine / OrderItem | `CatalogItemId` | CatalogItem | Navn/pris/billede **kopieres** ind (snapshot) |
| InventoryItem / ReservationItem | `CatalogItemId` | CatalogItem | Samme id-rum, ingen constraint |
| StockReservation | `OrderId`, `CheckoutId` | Order / CheckoutProcess | Reservations-beskeder (RabbitMQ) |

> Identity-databasen (brugere/login) ligger stadig i monolitten og er ikke med
> her. `BuyerId` i Basket/Order/Checkout er en streng-reference til brugeren.
