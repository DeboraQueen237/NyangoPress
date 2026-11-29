# Stocks, fournisseurs et bons de commande (M10 / SUP) — Dev 5

## Contrats partagés (Application)

| Interface | Utilisée par | Rôle |
|---|---|---|
| `IStockService` | Dev 3 (rapports), Dev 4 (tableaux de bord) | Lecture du stock, mouvements, valeur du stock |
| `IProductService` | UI (Dev 4) | Catalogue : créer, modifier, désactiver un produit |
| `ISupplierService` | UI (Dev 4) | Fiches fournisseurs |
| `IPurchaseOrderService` | Dev 3 (dépenses), UI | Bons de commande : brouillon, envoi, réception, annulation |

`Inventory:UseFake = true` remet les données d'exemple pour `IStockService` uniquement. La valeur par défaut est `false` : tout est en base.

## Règles métier

- Le stock ne devient **jamais négatif** (domaine + contrainte SQL `ck_products_quantity_non_negative`).
- On ne modifie **jamais** une quantité directement : on ajoute un mouvement (historique immuable, auteur obligatoire).
- Le signe dépend du type : `Entry` = +, `Consumption` / `Loss` = −, `Adjustment` / `InventoryCount` = signe saisi.
- `PurchaseReceipt` est réservé à la réception d'un bon de commande.
- Deux sorties simultanées sur le même produit : verrou optimiste (`xmin`), nouvelle tentative automatique.
- Un produit ou un fournisseur n'est jamais supprimé, seulement désactivé.
- Bon de commande : `Draft → Sent → PartiallyReceived → Received`, `Cancelled` tant que rien n'est reçu. Numéro `BC-AAAA-NNNN`.

## Endpoints

| Méthode | Route | Politique |
|---|---|---|
| GET | `/api/stock/products?belowThreshold=true` | StockOutflow |
| GET | `/api/stock/products/{id}` | StockOutflow |
| POST | `/api/stock/products` | ManageStock |
| PUT | `/api/stock/products/{id}` | ManageStock |
| DELETE | `/api/stock/products/{id}` (désactive) | ManageStock |
| GET | `/api/stock/products/{id}/movements?from=&to=` | StockOutflow |
| POST | `/api/stock/products/{id}/movements` | StockOutflow (opérateur : Consumption / Loss seulement) |
| GET | `/api/stock/value` | ManageStock |
| GET/POST | `/api/suppliers` | ManageSuppliers |
| GET/PUT/DELETE | `/api/suppliers/{id}` | ManageSuppliers |
| GET/POST | `/api/purchase-orders` | ManageSuppliers |
| GET | `/api/purchase-orders/{id}` | ManageSuppliers |
| POST | `/api/purchase-orders/{id}/send` | ManageSuppliers |
| POST | `/api/purchase-orders/{id}/receive` | ManageSuppliers |
| POST | `/api/purchase-orders/{id}/cancel` | ManageSuppliers |

Codes d'erreur : 400 saisie invalide, 404 introuvable, 409 règle métier (stock insuffisant, statut incompatible, référence déjà prise).

## À venir

- J3 bis : PDF du bon de commande (dès que `IDocumentService` de Dev 3 est disponible).
- J4 : alerte « stock bas » / « rupture » au manager (événement `StockBelowThreshold`), suggestions de réapprovisionnement.
