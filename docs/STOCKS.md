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

## Outils J5-J7

| Route | Droit | Rôle |
|---|---|---|
| `GET /api/stock/reorder-suggestions` | ManageStock | Produits à recommander. Quantité = max(QuantiteReappro, 2 × seuil − stock) − déjà en commande ; 0 si stock + en commande > seuil |
| `POST /api/stock/reorder-suggestions/purchase-orders` | ManageSuppliers | Un bon de commande **brouillon** par fournisseur par défaut |
| `GET/POST /api/stock/inventories`, `PUT …/{id}/counts`, `POST …/{id}/validate`, `POST …/{id}/cancel` | ManageStock | Inventaire physique : une session ouverte à la fois ; la validation crée des mouvements `InventoryCount` pour chaque écart |
| `POST /api/stock/products/import?dryRun=true` | ManageStock | Import CSV (champ `file`, 2 Mo max, tout ou rien). Modèle : `GET /api/stock/products/import/template` |
| `/api/equipment` (CRUD), `POST /api/equipment/{id}/maintenances`, `GET /api/equipment/maintenance-due?withinDays=7` | ManageStock | Équipements et entretiens |
| `GET /api/stain-guide?q=&fabric=` (StockOutflow), `POST/PUT` (ManageStock) | — | Assistant détachage (14 fiches par défaut, ajoutées au démarrage si la table est vide) |
| `GET /api/forecast/affluence?days=14` | ManageStock | Prévision des retraits par jour (Calme / Normal / Chargé) |

### Format du CSV d'import

`Nom;Reference;Unite;Seuil;QuantiteReappro;CoutUnitaire;StockInitial;Fournisseur` — séparateur `;` ou `,`, accents et majuscules ignorés dans les en-têtes, nombres « 2 500,50 » ou « 2500.50 ». `Fournisseur` = nom exact d'un fournisseur actif. Réponse 200 si tout est bon, 422 avec la liste des erreurs (ligne, colonne, message) sinon.

## À venir

- J3 bis : PDF du bon de commande (dès que `IDocumentService` de Dev 3 est disponible).
