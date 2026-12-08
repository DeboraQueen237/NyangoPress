using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;
using NyangoPress.Shared.Admin;
using NyangoPress.Shared.Auctions;
using NyangoPress.Shared.Catalog;
using NyangoPress.Shared.Common;
using NyangoPress.Shared.Customers;
using NyangoPress.Shared.Delivery;
using NyangoPress.Shared.Inventory;
using NyangoPress.Shared.Knowledge;
using NyangoPress.Shared.Notifications;
using NyangoPress.Shared.Orders;
using NyangoPress.Shared.Suppliers;
using NyangoPress.Shared.Tracking;

namespace NyangoPress.UI.Services;

public sealed record ApiCallResult<T>(bool IsSuccess, T? Data, ApiError? Error)
{
    public static ApiCallResult<T> Ok(T? data) => new(true, data, null);
    public static ApiCallResult<T> Fail(ApiError error) => new(false, default, error);
}

public sealed record CatalogOptionsResponse(
    IReadOnlyList<GarmentOptionDto> Garments,
    IReadOnlyList<ServiceOptionDto> Services);

public sealed class ApiClient
{
    private readonly HttpClient http;
    private readonly AuthSessionService session;

    public ApiClient(HttpClient http, AuthSessionService session)
    {
        this.http = http;
        this.session = session;
    }

    public string CurrentBaseUrl => http.BaseAddress?.ToString().TrimEnd('/') ?? "http://localhost:5059";

    public void UpdateBaseUrl(string baseUrl)
    {
        if (!string.IsNullOrWhiteSpace(baseUrl) && Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var uri))
        {
            http.BaseAddress = uri;
        }
    }
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record CoreLoginPayload(string UserNameOrEmail, string Password);

    private sealed record CoreUserSummary(
        Guid Id,
        string UserName,
        string FullName,
        string? Email,
        string Role);

    private sealed record CoreAuthResponse(
        bool RequiresTwoFactor,
        string? AccessToken,
        DateTimeOffset? AccessTokenExpiresAt,
        string? RefreshToken,
        bool MustChangePassword,
        CoreUserSummary? User);

    private void ApplyAuth()
    {
        if (!string.IsNullOrWhiteSpace(session.AccessToken))
        {
            http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", session.AccessToken);
        }
        else
        {
            http.DefaultRequestHeaders.Authorization = null;
        }
    }

    private static JsonContent ToJson<T>(T value) => JsonContent.Create(value, options: JsonOptions);

    private async Task<ApiCallResult<T>> SendAsync<T>(HttpRequestMessage req, CancellationToken ct = default)
    {
        ApplyAuth();
        try
        {
            using var response = await http.SendAsync(req, ct);
            if (response.IsSuccessStatusCode)
            {
                if (typeof(T) == typeof(bool) && response.Content.Headers.ContentLength == 0)
                    return ApiCallResult<T>.Ok((T)(object)true);

                var data = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
                return ApiCallResult<T>.Ok(data);
            }

            ApiError? apiError = null;
            try
            {
                var raw = await response.Content.ReadAsStringAsync(ct);
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    using var doc = JsonDocument.Parse(raw);
                    var root = doc.RootElement;
                    var code = root.TryGetProperty("code", out var cProp) && cProp.ValueKind == JsonValueKind.String
                        ? cProp.GetString()
                        : null;
                    var msg = root.TryGetProperty("message", out var mProp) && mProp.ValueKind == JsonValueKind.String
                        ? mProp.GetString()
                        : root.TryGetProperty("title", out var tProp) && tProp.ValueKind == JsonValueKind.String
                            ? tProp.GetString()
                            : root.TryGetProperty("detail", out var dProp) && dProp.ValueKind == JsonValueKind.String
                                ? dProp.GetString()
                                : null;
                    if (!string.IsNullOrWhiteSpace(msg))
                    {
                        apiError = new ApiError(code ?? $"HTTP.{(int)response.StatusCode}", msg);
                    }
                }
            }
            catch
            {
                // Ignore non-JSON bodies
            }

            apiError ??= new ApiError(
                $"HTTP.{(int)response.StatusCode}",
                response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                    ? "Session expirée ou non authentifiée."
                    : response.StatusCode == System.Net.HttpStatusCode.Forbidden
                        ? "Accès refusé pour votre rôle."
                        : $"Erreur serveur ({(int)response.StatusCode}).");

            return ApiCallResult<T>.Fail(apiError);
        }
        catch (Exception ex)
        {
            return ApiCallResult<T>.Fail(new ApiError("Network.Error", $"Connexion API impossible : {ex.Message}"));
        }
    }

    // Auth
    public async Task<ApiCallResult<AuthResponse>> DemoLoginAsync(string roleCode, string? displayName = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/demo-login")
        {
            Content = ToJson(new DemoLoginRequest(roleCode, displayName))
        };
        var res = await SendAsync<AuthResponse>(req);
        if (res.IsSuccess && res.Data is not null) session.SetSession(res.Data);
        return res;
    }

    public async Task<ApiCallResult<AuthResponse>> LoginAsync(string identifier, string password)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = ToJson(new CoreLoginPayload(identifier, password))
        };
        var res = await SendAsync<CoreAuthResponse>(req);
        if (!res.IsSuccess || res.Data is null || string.IsNullOrWhiteSpace(res.Data.AccessToken) || res.Data.User is null)
        {
            return ApiCallResult<AuthResponse>.Fail(res.Error ?? new ApiError("Auth.Failed", "Identifiants invalides."));
        }

        var defaultRoute = res.Data.User.Role switch
        {
            Roles.Operator => "/production",
            Roles.Driver => "/driver",
            Roles.Customer => "/suivi",
            Roles.Cashier => "/orders/new",
            _ => "/dashboard"
        };

        var mapped = new AuthResponse(
            res.Data.AccessToken,
            res.Data.AccessTokenExpiresAt ?? DateTimeOffset.UtcNow.AddMinutes(15),
            new UserInfoDto(
                res.Data.User.Id,
                res.Data.User.FullName,
                res.Data.User.Email ?? string.Empty,
                res.Data.User.Role,
                Guid.Empty,
                defaultRoute));

        session.SetSession(mapped);
        return ApiCallResult<AuthResponse>.Ok(mapped);
    }

    // Customers
    public Task<ApiCallResult<PagedResult<CustomerSummaryDto>>> GetCustomersAsync(CustomerQueryParams q)
    {
        var url = QueryHelpers.AddQueryString("/api/customers", new Dictionary<string, string?>
        {
            ["search"] = q.Search,
            ["type"] = q.Type?.ToString(),
            ["page"] = q.Page.ToString(),
            ["pageSize"] = q.PageSize.ToString(),
            ["sortBy"] = q.SortBy,
            ["sortDesc"] = q.SortDesc.ToString()
        });
        return SendAsync<PagedResult<CustomerSummaryDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<CustomerDto>> GetCustomerAsync(Guid id)
        => SendAsync<CustomerDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/customers/{id}"));

    public Task<ApiCallResult<CustomerHistoryDto>> GetCustomerHistoryAsync(Guid id)
        => SendAsync<CustomerHistoryDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/customers/{id}/history"));

    public Task<ApiCallResult<IReadOnlyList<DuplicateMatchDto>>> CheckCustomerDuplicatesAsync(string fullName, string phone, Guid? excludeId = null)
    {
        var url = QueryHelpers.AddQueryString("/api/customers/duplicates", new Dictionary<string, string?>
        {
            ["fullName"] = fullName,
            ["phone"] = phone,
            ["excludeId"] = excludeId?.ToString()
        });
        return SendAsync<IReadOnlyList<DuplicateMatchDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<CustomerDto>> CreateCustomerAsync(CreateCustomerRequest request)
        => SendAsync<CustomerDto>(new HttpRequestMessage(HttpMethod.Post, "/api/customers") { Content = ToJson(request) });

    public Task<ApiCallResult<CustomerDto>> UpdateCustomerAsync(Guid id, UpdateCustomerRequest request)
        => SendAsync<CustomerDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/customers/{id}") { Content = ToJson(request) });

    public Task<ApiCallResult<CustomerDto>> UpdateCustomerPreferencesAsync(Guid id, UpdateContactPreferenceRequest request)
        => SendAsync<CustomerDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/customers/{id}/preferences") { Content = ToJson(request) });

    public Task<ApiCallResult<CustomerDto>> UpsertCompanyContractAsync(Guid id, UpsertCompanyContractRequest request)
        => SendAsync<CustomerDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/customers/{id}/contract") { Content = ToJson(request) });

    public Task<ApiCallResult<CustomerDto>> MergeCustomersAsync(MergeCustomersRequest request)
        => SendAsync<CustomerDto>(new HttpRequestMessage(HttpMethod.Post, "/api/customers/merge") { Content = ToJson(request) });

    public async Task<byte[]?> DownloadBytesAsync(string url)
    {
        ApplyAuth();
        using var resp = await http.GetAsync(url);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadAsByteArrayAsync() : null;
    }

    public async Task<ApiCallResult<CustomerImportResultDto>> ImportCustomersAsync(Stream stream, string fileName)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/customers/import") { Content = content };
        return await SendAsync<CustomerImportResultDto>(req);
    }

    // Orders & Catalog & Production & Storage
    public Task<ApiCallResult<CatalogOptionsResponse>> GetCatalogOptionsAsync()
        => SendAsync<CatalogOptionsResponse>(new HttpRequestMessage(HttpMethod.Get, "/api/catalog/options"));

    public Task<ApiCallResult<PagedResult<OrderSummaryDto>>> GetOrdersAsync(OrderQueryParams q)
    {
        var url = QueryHelpers.AddQueryString("/api/orders", new Dictionary<string, string?>
        {
            ["search"] = q.Search,
            ["status"] = q.Status?.ToString(),
            ["expressOnly"] = q.ExpressOnly?.ToString(),
            ["customerId"] = q.CustomerId?.ToString(),
            ["page"] = q.Page.ToString(),
            ["pageSize"] = q.PageSize.ToString()
        });
        return SendAsync<PagedResult<OrderSummaryDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<OrderDto>> GetOrderAsync(Guid id)
        => SendAsync<OrderDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/orders/{id}"));

    public Task<ApiCallResult<OrderPricePreviewDto>> PreviewOrderPriceAsync(OrderPricePreviewRequest request)
        => SendAsync<OrderPricePreviewDto>(new HttpRequestMessage(HttpMethod.Post, "/api/orders/preview-price") { Content = ToJson(request) });

    public Task<ApiCallResult<EstimatePickupDateResponse>> EstimatePickupDateAsync(EstimatePickupDateRequest request)
        => SendAsync<EstimatePickupDateResponse>(new HttpRequestMessage(HttpMethod.Post, "/api/orders/estimate-pickup-date") { Content = ToJson(request) });

    public Task<ApiCallResult<OrderDto>> CreateOrderAsync(CreateOrderRequest request)
        => SendAsync<OrderDto>(new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = ToJson(request) });

    public Task<ApiCallResult<OrderDto>> PickupOrderAsync(Guid orderId, PickupOrderRequest request)
        => SendAsync<OrderDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{orderId}/pickup") { Content = ToJson(request) });

    public Task<ApiCallResult<OrderDto>> CancelOrderAsync(Guid orderId, CancelOrderRequest request)
        => SendAsync<OrderDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{orderId}/cancel") { Content = ToJson(request) });

    public Task<ApiCallResult<ClaimDto>> OpenClaimAsync(Guid orderId, CreateClaimRequest request)
        => SendAsync<ClaimDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{orderId}/claims") { Content = ToJson(request) });

    public Task<ApiCallResult<ClaimDto>> ResolveClaimAsync(Guid claimId, ResolveClaimRequest request)
        => SendAsync<ClaimDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/orders/claims/{claimId}/resolve") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<ProductionItemCardDto>>> GetProductionQueueAsync(ItemStatus? status = null, string? serviceCode = null)
    {
        var url = QueryHelpers.AddQueryString("/api/production/queue", new Dictionary<string, string?>
        {
            ["status"] = status?.ToString(),
            ["serviceCode"] = serviceCode
        });
        return SendAsync<IReadOnlyList<ProductionItemCardDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<OrderItemDto>> AdvanceItemStatusAsync(Guid itemId, AdvanceItemStatusRequest request)
        => SendAsync<OrderItemDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/production/items/{itemId}/status") { Content = ToJson(request) });

    public Task<ApiCallResult<QrScanResultDto>> ScanQrAsync(QrScanRequest request)
        => SendAsync<QrScanResultDto>(new HttpRequestMessage(HttpMethod.Post, "/api/production/scan") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<StorageLocationDto>>> GetStorageLocationsAsync(bool? occupiedOnly = null, string? search = null)
    {
        var url = QueryHelpers.AddQueryString("/api/storage/locations", new Dictionary<string, string?>
        {
            ["occupiedOnly"] = occupiedOnly?.ToString(),
            ["search"] = search
        });
        return SendAsync<IReadOnlyList<StorageLocationDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<StorageLocationDto>> CreateStorageLocationAsync(CreateStorageLocationRequest request)
        => SendAsync<StorageLocationDto>(new HttpRequestMessage(HttpMethod.Post, "/api/storage/locations") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<StorageLocationDto>>> BulkCreateStorageLocationsAsync(BulkCreateStorageLocationsRequest request)
        => SendAsync<IReadOnlyList<StorageLocationDto>>(new HttpRequestMessage(HttpMethod.Post, "/api/storage/locations/bulk") { Content = ToJson(request) });

    public Task<ApiCallResult<StorageLocationDto>> ReleaseStorageLocationAsync(Guid locationId)
        => SendAsync<StorageLocationDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/storage/locations/{locationId}/release"));

    public Task<ApiCallResult<IReadOnlyList<UnassignedStorageItemDto>>> GetUnassignedStorageItemsAsync(string? search = null)
    {
        var url = string.IsNullOrWhiteSpace(search)
            ? "/api/storage/unassigned-items"
            : $"/api/storage/unassigned-items?search={Uri.EscapeDataString(search)}";
        return SendAsync<IReadOnlyList<UnassignedStorageItemDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<OrderItemDto>> AssignStorageAsync(Guid itemId, AssignStorageRequest request)
        => SendAsync<OrderItemDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/storage/items/{itemId}/assign") { Content = ToJson(request) });

    public Task<ApiCallResult<OrderItemDto>> AutoAssignStorageAsync(Guid itemId)
        => SendAsync<OrderItemDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/storage/items/{itemId}/auto-assign"));

    public Task<byte[]?> DownloadOrderInvoicePdfAsync(Guid orderId) => DownloadBytesAsync($"/api/orders/{orderId}/invoice.pdf");
    public Task<byte[]?> DownloadOrderTicketPdfAsync(Guid orderId) => DownloadBytesAsync($"/api/orders/{orderId}/ticket.pdf");
    public Task<byte[]?> DownloadOrderTagsPdfAsync(Guid orderId) => DownloadBytesAsync($"/api/orders/{orderId}/tags.pdf");
    public Task<byte[]?> DownloadPurchaseOrderPdfAsync(Guid poId) => DownloadBytesAsync($"/api/purchase-orders/{poId}/pdf");

    // Delivery & Public Portal
    public Task<ApiCallResult<IReadOnlyList<DeliveryZoneDto>>> GetDeliveryZonesAsync(bool activeOnly = false)
        => SendAsync<IReadOnlyList<DeliveryZoneDto>>(new HttpRequestMessage(HttpMethod.Get, $"/api/delivery/zones?activeOnly={activeOnly}"));

    public Task<ApiCallResult<DeliveryZoneDto>> CreateDeliveryZoneAsync(UpsertDeliveryZoneRequest request)
        => SendAsync<DeliveryZoneDto>(new HttpRequestMessage(HttpMethod.Post, "/api/delivery/zones") { Content = ToJson(request) });

    public Task<ApiCallResult<DeliveryZoneDto>> UpdateDeliveryZoneAsync(Guid id, UpsertDeliveryZoneRequest request)
        => SendAsync<DeliveryZoneDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/delivery/zones/{id}") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<DeliveryOrderDto>>> GetDeliveriesAsync(DeliveryStatus? status = null, Guid? driverId = null)
    {
        var path = session.HasAnyRole(Roles.Driver) ? "/api/delivery/driver/missions" : "/api/delivery/missions";
        var url = QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
        {
            ["status"] = status?.ToString(),
            ["driverId"] = driverId?.ToString()
        });
        return SendAsync<IReadOnlyList<DeliveryOrderDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<DeliveryOrderDto>> AssignDeliveryAsync(Guid deliveryId, AssignDeliveryRequest request)
        => SendAsync<DeliveryOrderDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/delivery/missions/{deliveryId}/assign") { Content = ToJson(request) });

    public Task<ApiCallResult<DeliveryOrderDto>> UpdateDeliveryStatusAsync(Guid deliveryId, UpdateDeliveryStatusRequest request)
        => SendAsync<DeliveryOrderDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/delivery/missions/{deliveryId}/status") { Content = ToJson(request) });

    public Task<ApiCallResult<DeliveryOrderDto>> CompleteDeliveryAsync(Guid deliveryId, CompleteDeliveryRequest request)
        => SendAsync<DeliveryOrderDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/delivery/missions/{deliveryId}/complete") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<DeliveryTourDto>>> GetDeliveryToursAsync()
    {
        var path = session.HasAnyRole(Roles.Driver) ? "/api/delivery/driver/tours" : "/api/delivery/tours";
        return SendAsync<IReadOnlyList<DeliveryTourDto>>(new HttpRequestMessage(HttpMethod.Get, path));
    }

    public Task<ApiCallResult<DeliveryTourDto>> CreateTourAsync(CreateTourRequest request)
        => SendAsync<DeliveryTourDto>(new HttpRequestMessage(HttpMethod.Post, "/api/delivery/tours") { Content = ToJson(request) });

    public Task<ApiCallResult<DeliveryTourDto>> ReorderTourStopsAsync(Guid tourId, ReorderTourStopsRequest request)
        => SendAsync<DeliveryTourDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/delivery/tours/{tourId}/reorder") { Content = ToJson(request) });

    public Task<ApiCallResult<DeliveryTourDto>> StartTourAsync(Guid tourId)
        => SendAsync<DeliveryTourDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/delivery/tours/{tourId}/start"));

    public Task<ApiCallResult<DriverLocationDto>> BroadcastLocationAsync(BroadcastLocationRequest request)
        => SendAsync<DriverLocationDto>(new HttpRequestMessage(HttpMethod.Post, "/api/delivery/location") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<PickupRequestDto>>> GetPickupRequestsAsync()
        => SendAsync<IReadOnlyList<PickupRequestDto>>(new HttpRequestMessage(HttpMethod.Get, "/api/delivery/pickup-requests"));

    public Task<ApiCallResult<PickupRequestDto>> ReviewPickupRequestAsync(Guid id, ReviewPickupRequest request)
        => SendAsync<PickupRequestDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/delivery/pickup-requests/{id}/review") { Content = ToJson(request) });

    public Task<ApiCallResult<PublicOrderTrackingDto>> TrackPublicOrderAsync(string ticketNumber, string code)
        => SendAsync<PublicOrderTrackingDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/public/tracking/{Uri.EscapeDataString(ticketNumber)}?code={Uri.EscapeDataString(code)}"));

    public Task<ApiCallResult<IReadOnlyList<DeliveryZoneDto>>> GetPublicZonesAsync()
        => SendAsync<IReadOnlyList<DeliveryZoneDto>>(new HttpRequestMessage(HttpMethod.Get, "/api/public/zones"));

    public Task<ApiCallResult<PublicPickupRequestResultDto>> SubmitPublicPickupRequestAsync(CreatePickupRequest request)
        => SendAsync<PublicPickupRequestResultDto>(new HttpRequestMessage(HttpMethod.Post, "/api/public/pickup-requests") { Content = ToJson(request) });

    // Auctions
    public Task<ApiCallResult<IReadOnlyList<UnclaimedCandidateDto>>> GetUnclaimedCandidatesAsync()
        => SendAsync<IReadOnlyList<UnclaimedCandidateDto>>(new HttpRequestMessage(HttpMethod.Get, "/api/auctions/unclaimed"));

    public Task<ApiCallResult<DetectUnclaimedResultDto>> DetectUnclaimedAsync(DetectUnclaimedRequest request)
        => SendAsync<DetectUnclaimedResultDto>(new HttpRequestMessage(HttpMethod.Post, "/api/auctions/unclaimed/detect") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<AuctionLotDto>>> GetAuctionLotsAsync()
        => SendAsync<IReadOnlyList<AuctionLotDto>>(new HttpRequestMessage(HttpMethod.Get, "/api/auctions/lots"));

    public Task<ApiCallResult<AuctionLotDto>> CreateAuctionLotAsync(CreateAuctionLotRequest request)
        => SendAsync<AuctionLotDto>(new HttpRequestMessage(HttpMethod.Post, "/api/auctions/lots") { Content = ToJson(request) });

    public Task<ApiCallResult<AuctionLotDto>> OpenAuctionLotAsync(Guid lotId)
        => SendAsync<AuctionLotDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/auctions/lots/{lotId}/open"));

    public Task<ApiCallResult<AuctionLotDto>> PlaceBidAsync(Guid lotId, PlaceBidRequest request)
        => SendAsync<AuctionLotDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/auctions/lots/{lotId}/bids") { Content = ToJson(request) });

    public Task<ApiCallResult<AuctionLotDto>> AwardAuctionLotAsync(Guid lotId, AwardAuctionLotRequest request)
        => SendAsync<AuctionLotDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/auctions/lots/{lotId}/award") { Content = ToJson(request) });

    // Stocks & Products
    public Task<ApiCallResult<IReadOnlyList<ProductStockDto>>> GetStockProductsAsync(bool belowThreshold = false)
        => SendAsync<IReadOnlyList<ProductStockDto>>(new HttpRequestMessage(HttpMethod.Get, $"/api/stock/products?belowThreshold={belowThreshold}"));

    public Task<ApiCallResult<ProductStockDto>> GetProductAsync(Guid id)
        => SendAsync<ProductStockDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/stock/products/{id}"));

    public Task<ApiCallResult<ProductStockDto>> CreateProductAsync(CreateProductRequest request)
        => SendAsync<ProductStockDto>(new HttpRequestMessage(HttpMethod.Post, "/api/stock/products") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<StockMovementDto>>> GetProductMovementsAsync(Guid productId)
        => SendAsync<IReadOnlyList<StockMovementDto>>(new HttpRequestMessage(HttpMethod.Get, $"/api/stock/products/{productId}/movements"));

    public Task<ApiCallResult<StockMovementDto>> RecordStockMovementAsync(Guid productId, RecordMovementRequest request)
        => SendAsync<StockMovementDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/stock/products/{productId}/movements") { Content = ToJson(request) });

    public Task<ApiCallResult<decimal>> GetStockValueAsync()
        => SendAsync<decimal>(new HttpRequestMessage(HttpMethod.Get, "/api/stock/value"));

    // Suppliers & Purchase Orders
    public Task<ApiCallResult<IReadOnlyList<SupplierDto>>> GetSuppliersAsync(bool includeInactive = false)
        => SendAsync<IReadOnlyList<SupplierDto>>(new HttpRequestMessage(HttpMethod.Get, $"/api/suppliers?includeInactive={includeInactive}"));

    public Task<ApiCallResult<SupplierDto>> CreateSupplierAsync(SaveSupplierRequest request)
        => SendAsync<SupplierDto>(new HttpRequestMessage(HttpMethod.Post, "/api/suppliers") { Content = ToJson(request) });

    public Task<ApiCallResult<SupplierDto>> UpdateSupplierAsync(Guid id, SaveSupplierRequest request)
        => SendAsync<SupplierDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/suppliers/{id}") { Content = ToJson(request) });

    public Task<ApiCallResult<IReadOnlyList<PurchaseOrderDto>>> GetPurchaseOrdersAsync(PurchaseOrderStatusDto? status = null)
    {
        var url = status.HasValue ? $"/api/purchase-orders?status={status}" : "/api/purchase-orders";
        return SendAsync<IReadOnlyList<PurchaseOrderDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<PurchaseOrderDto>> CreatePurchaseOrderAsync(CreatePurchaseOrderRequest request)
        => SendAsync<PurchaseOrderDto>(new HttpRequestMessage(HttpMethod.Post, "/api/purchase-orders") { Content = ToJson(request) });

    public Task<ApiCallResult<bool>> SendPurchaseOrderAsync(Guid id)
        => SendAsync<bool>(new HttpRequestMessage(HttpMethod.Post, $"/api/purchase-orders/{id}/send"));

    public Task<ApiCallResult<PurchaseOrderDto>> ReceivePurchaseOrderAsync(Guid id, ReceivePurchaseOrderRequest request)
        => SendAsync<PurchaseOrderDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/purchase-orders/{id}/receive") { Content = ToJson(request) });

    public Task<ApiCallResult<bool>> CancelPurchaseOrderAsync(Guid id, CancelPurchaseOrderRequest request)
        => SendAsync<bool>(new HttpRequestMessage(HttpMethod.Post, $"/api/purchase-orders/{id}/cancel") { Content = ToJson(request) });

    // Stain Guide (Détachage)
    public Task<ApiCallResult<IReadOnlyList<StainGuideDto>>> SearchStainGuideAsync(string? query = null, string? fabric = null)
    {
        var url = QueryHelpers.AddQueryString("/api/stain-guide", new Dictionary<string, string?>
        {
            ["q"] = query,
            ["fabric"] = fabric
        });
        return SendAsync<IReadOnlyList<StainGuideDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<StainGuideDto>> SaveStainGuideAsync(Guid? id, SaveStainGuideRequest request)
    {
        var msg = id.HasValue
            ? new HttpRequestMessage(HttpMethod.Put, $"/api/stain-guide/{id}") { Content = ToJson(request) }
            : new HttpRequestMessage(HttpMethod.Post, "/api/stain-guide") { Content = ToJson(request) };
        return SendAsync<StainGuideDto>(msg);
    }

    // Catalog & Real Garment Recognition
    public Task<ApiCallResult<CatalogBundleDto>> GetPublicCatalogAsync()
        => SendAsync<CatalogBundleDto>(new HttpRequestMessage(HttpMethod.Get, "/api/public/catalog"));

    public Task<ApiCallResult<CatalogBundleDto>> GetCatalogAsync(bool activeOnly = false)
        => SendAsync<CatalogBundleDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/catalog?activeOnly={activeOnly}"));

    public Task<ApiCallResult<IReadOnlyList<GarmentSuggestionDto>>> RecognizeGarmentAsync(RecognizeGarmentRequest request)
        => SendAsync<IReadOnlyList<GarmentSuggestionDto>>(new HttpRequestMessage(HttpMethod.Post, "/api/catalog/recognize-garment") { Content = ToJson(request) });

    public Task<ApiCallResult<CatalogGarmentDto>> SaveCatalogGarmentAsync(Guid? id, UpsertCatalogGarmentRequest request)
        => SendAsync<CatalogGarmentDto>(id.HasValue
            ? new HttpRequestMessage(HttpMethod.Put, $"/api/catalog/garments/{id}") { Content = ToJson(request) }
            : new HttpRequestMessage(HttpMethod.Post, "/api/catalog/garments") { Content = ToJson(request) });

    public Task<ApiCallResult<CatalogServiceDto>> SaveCatalogServiceAsync(Guid? id, UpsertCatalogServiceRequest request)
        => SendAsync<CatalogServiceDto>(id.HasValue
            ? new HttpRequestMessage(HttpMethod.Put, $"/api/catalog/services/{id}") { Content = ToJson(request) }
            : new HttpRequestMessage(HttpMethod.Post, "/api/catalog/services") { Content = ToJson(request) });

    public Task<ApiCallResult<CatalogPriceDto>> SaveCatalogPriceAsync(UpsertCatalogPriceRequest request)
        => SendAsync<CatalogPriceDto>(new HttpRequestMessage(HttpMethod.Put, "/api/catalog/prices") { Content = ToJson(request) });

    public Task<ApiCallResult<CatalogPromotionDto>> SaveCatalogPromotionAsync(Guid? id, UpsertCatalogPromotionRequest request)
        => SendAsync<CatalogPromotionDto>(id.HasValue
            ? new HttpRequestMessage(HttpMethod.Put, $"/api/catalog/promotions/{id}") { Content = ToJson(request) }
            : new HttpRequestMessage(HttpMethod.Post, "/api/catalog/promotions") { Content = ToJson(request) });

    public Task<ApiCallResult<CatalogSurchargeDto>> SaveCatalogSurchargeAsync(Guid? id, UpsertCatalogSurchargeRequest request)
        => SendAsync<CatalogSurchargeDto>(id.HasValue
            ? new HttpRequestMessage(HttpMethod.Put, $"/api/catalog/surcharges/{id}") { Content = ToJson(request) }
            : new HttpRequestMessage(HttpMethod.Post, "/api/catalog/surcharges") { Content = ToJson(request) });

    // Notifications & Real Campaigns
    public sealed record UnreadCountResponse(int Count);
    public sealed record OutboxFlushResponse(int PendingBefore, int PendingAfter, int Processed);

    public Task<ApiCallResult<IReadOnlyList<InAppAlertDto>>> GetMyNotificationsAsync(bool unreadOnly = false, int take = 30)
        => SendAsync<IReadOnlyList<InAppAlertDto>>(new HttpRequestMessage(HttpMethod.Get, $"/api/me/notifications?unreadOnly={unreadOnly}&take={take}"));

    public Task<ApiCallResult<UnreadCountResponse>> GetUnreadNotificationCountAsync()
        => SendAsync<UnreadCountResponse>(new HttpRequestMessage(HttpMethod.Get, "/api/me/notifications/unread-count"));

    public Task<ApiCallResult<bool>> MarkNotificationReadAsync(Guid id)
        => SendAsync<bool>(new HttpRequestMessage(HttpMethod.Post, $"/api/me/notifications/{id}/read"));

    public Task<ApiCallResult<object>> MarkAllNotificationsReadAsync()
        => SendAsync<object>(new HttpRequestMessage(HttpMethod.Post, "/api/me/notifications/read-all"));

    public Task<ApiCallResult<IReadOnlyList<OutboxMessageDto>>> GetOutboxMessagesAsync(string? status = null, int take = 60)
    {
        var url = string.IsNullOrWhiteSpace(status)
            ? $"/api/notifications/messages?take={take}"
            : $"/api/notifications/messages?status={Uri.EscapeDataString(status)}&take={take}";
        return SendAsync<IReadOnlyList<OutboxMessageDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<object>> ResendOutboxMessageAsync(Guid id)
        => SendAsync<object>(new HttpRequestMessage(HttpMethod.Post, $"/api/notifications/messages/{id}/resend"));

    public Task<ApiCallResult<OutboxFlushResponse>> ProcessOutboxNowAsync()
        => SendAsync<OutboxFlushResponse>(new HttpRequestMessage(HttpMethod.Post, "/api/notifications/process-outbox"));

    public Task<ApiCallResult<object>> SendTestNotificationAsync(SendTestDispatchRequest request)
        => SendAsync<object>(new HttpRequestMessage(HttpMethod.Post, "/api/notifications/test") { Content = ToJson(request) });

    public Task<ApiCallResult<CampaignSummaryDto>> GetCampaignSummaryAsync()
        => SendAsync<CampaignSummaryDto>(new HttpRequestMessage(HttpMethod.Get, "/api/campaigns/summary"));

    public Task<ApiCallResult<ReminderConfigDto>> SaveCampaignRemindersAsync(SaveReminderConfigRequest request)
        => SendAsync<ReminderConfigDto>(new HttpRequestMessage(HttpMethod.Put, "/api/campaigns/reminders") { Content = ToJson(request) });

    public Task<ApiCallResult<OutboxRunResultDto>> RunCampaignRemindersNowAsync()
        => SendAsync<OutboxRunResultDto>(new HttpRequestMessage(HttpMethod.Post, "/api/campaigns/reminders/run"));

    public Task<ApiCallResult<SendCampaignResultDto>> SendCampaignAsync(SendCampaignRequest request)
        => SendAsync<SendCampaignResultDto>(new HttpRequestMessage(HttpMethod.Post, "/api/campaigns/send") { Content = ToJson(request) });

    // Equipment & Forecast
    public Task<ApiCallResult<IReadOnlyList<EquipmentItemDto>>> GetEquipmentAsync(bool includeInactive = false)
        => SendAsync<IReadOnlyList<EquipmentItemDto>>(new HttpRequestMessage(HttpMethod.Get, $"/api/equipment?includeInactive={includeInactive}"));

    public Task<ApiCallResult<IReadOnlyList<EquipmentItemDto>>> GetEquipmentMaintenanceDueAsync(int withinDays = 7)
        => SendAsync<IReadOnlyList<EquipmentItemDto>>(new HttpRequestMessage(HttpMethod.Get, $"/api/equipment/maintenance-due?withinDays={withinDays}"));

    public Task<ApiCallResult<EquipmentItemDto>> SaveEquipmentAsync(Guid? id, SaveEquipmentDto request)
        => SendAsync<EquipmentItemDto>(id.HasValue
            ? new HttpRequestMessage(HttpMethod.Put, $"/api/equipment/{id}") { Content = ToJson(request) }
            : new HttpRequestMessage(HttpMethod.Post, "/api/equipment") { Content = ToJson(request) });

    public Task<ApiCallResult<EquipmentItemDto>> RecordEquipmentMaintenanceAsync(Guid id, RecordMaintenanceDto request)
        => SendAsync<EquipmentItemDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/equipment/{id}/maintenances") { Content = ToJson(request) });

    public Task<ApiCallResult<AffluenceForecastViewDto>> GetAffluenceForecastAsync(int days = 7)
        => SendAsync<AffluenceForecastViewDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/forecast/affluence?days={days}"));

    // Inventory Tools (Reorder & Physical Inventory Sessions)
    public sealed record CreatePoIdsResponse(IReadOnlyList<Guid> PurchaseOrderIds);

    public Task<ApiCallResult<IReadOnlyList<ReorderSuggestionViewDto>>> GetReorderSuggestionsAsync()
        => SendAsync<IReadOnlyList<ReorderSuggestionViewDto>>(new HttpRequestMessage(HttpMethod.Get, "/api/stock/reorder-suggestions"));

    public Task<ApiCallResult<CreatePoIdsResponse>> CreateReorderPurchaseOrdersAsync()
        => SendAsync<CreatePoIdsResponse>(new HttpRequestMessage(HttpMethod.Post, "/api/stock/reorder-suggestions/purchase-orders"));

    public Task<ApiCallResult<IReadOnlyList<InventorySessionSummaryViewDto>>> GetInventorySessionsAsync()
        => SendAsync<IReadOnlyList<InventorySessionSummaryViewDto>>(new HttpRequestMessage(HttpMethod.Get, "/api/inventories"));

    public Task<ApiCallResult<InventorySessionDetailViewDto>> GetInventorySessionAsync(Guid id)
        => SendAsync<InventorySessionDetailViewDto>(new HttpRequestMessage(HttpMethod.Get, $"/api/inventories/{id}"));

    public Task<ApiCallResult<InventorySessionDetailViewDto>> StartInventorySessionAsync(string? notes = null)
        => SendAsync<InventorySessionDetailViewDto>(new HttpRequestMessage(HttpMethod.Post, "/api/inventories") { Content = ToJson(new { Notes = notes }) });

    public Task<ApiCallResult<InventorySessionDetailViewDto>> RecordInventoryCountsAsync(Guid id, IReadOnlyList<InventoryCountInputDto> counts)
        => SendAsync<InventorySessionDetailViewDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/inventories/{id}/counts") { Content = ToJson(counts) });

    public Task<ApiCallResult<InventorySessionDetailViewDto>> ValidateInventorySessionAsync(Guid id)
        => SendAsync<InventorySessionDetailViewDto>(new HttpRequestMessage(HttpMethod.Post, $"/api/inventories/{id}/validate"));

    public Task<ApiCallResult<bool>> CancelInventorySessionAsync(Guid id)
        => SendAsync<bool>(new HttpRequestMessage(HttpMethod.Post, $"/api/inventories/{id}/cancel"));

    // Employees & Profile
    public Task<ApiCallResult<PagedResult<EmployeeListDto>>> GetEmployeesAsync(string? search = null, string? role = null, int page = 1, int pageSize = 50)
    {
        var url = QueryHelpers.AddQueryString("/api/employees", new Dictionary<string, string?>
        {
            ["search"] = search,
            ["role"] = role,
            ["page"] = page.ToString(),
            ["pageSize"] = pageSize.ToString()
        });
        return SendAsync<PagedResult<EmployeeListDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<CreateEmployeeResultDto>> CreateEmployeeAsync(CreateEmployeeDto request)
        => SendAsync<CreateEmployeeResultDto>(new HttpRequestMessage(HttpMethod.Post, "/api/employees") { Content = ToJson(request) });

    public Task<ApiCallResult<EmployeeDetailDto>> UpdateEmployeeAsync(Guid id, UpdateEmployeeDto request)
        => SendAsync<EmployeeDetailDto>(new HttpRequestMessage(HttpMethod.Put, $"/api/employees/{id}") { Content = ToJson(request) });

    public Task<ApiCallResult<bool>> SetEmployeeActiveAsync(Guid id, bool active)
        => SendAsync<bool>(new HttpRequestMessage(HttpMethod.Post, $"/api/employees/{id}/{(active ? "activate" : "deactivate")}"));

    public Task<ApiCallResult<ProfileViewDto>> GetMyProfileAsync()
        => SendAsync<ProfileViewDto>(new HttpRequestMessage(HttpMethod.Get, "/api/profile"));

    public Task<ApiCallResult<ProfileViewDto>> UpdateMyProfileAsync(UpdateProfileDto request)
        => SendAsync<ProfileViewDto>(new HttpRequestMessage(HttpMethod.Put, "/api/profile") { Content = ToJson(request) });

    // Settings & Audit
    public Task<ApiCallResult<PublicCompanyDto>> GetPublicCompanyAsync()
        => SendAsync<PublicCompanyDto>(new HttpRequestMessage(HttpMethod.Get, "/api/public/company"));

    public Task<ApiCallResult<IReadOnlyList<SettingItemDto>>> GetSettingsAsync()
        => SendAsync<IReadOnlyList<SettingItemDto>>(new HttpRequestMessage(HttpMethod.Get, "/api/settings"));

    public Task<ApiCallResult<IReadOnlyList<SettingItemDto>>> UpdateSettingsAsync(UpdateSettingsDto request)
        => SendAsync<IReadOnlyList<SettingItemDto>>(new HttpRequestMessage(HttpMethod.Put, "/api/settings") { Content = ToJson(request) });

    public Task<ApiCallResult<PagedResult<AuditLogItemDto>>> GetAuditLogsAsync(string? search = null, string? action = null, int page = 1, int pageSize = 50)
    {
        var url = QueryHelpers.AddQueryString("/api/audit", new Dictionary<string, string?>
        {
            ["search"] = search,
            ["action"] = action,
            ["page"] = page.ToString(),
            ["pageSize"] = pageSize.ToString()
        });
        return SendAsync<PagedResult<AuditLogItemDto>>(new HttpRequestMessage(HttpMethod.Get, url));
    }

    public Task<ApiCallResult<IReadOnlyList<string>>> GetAuditActionsAsync()
        => SendAsync<IReadOnlyList<string>>(new HttpRequestMessage(HttpMethod.Get, "/api/audit/actions"));

    public async Task<byte[]?> DownloadAuditCsvAsync(string? search = null, string? action = null)
    {
        ApplyAuth();
        var url = QueryHelpers.AddQueryString("/api/audit/export", new Dictionary<string, string?>
        {
            ["search"] = search,
            ["action"] = action
        });
        var resp = await http.GetAsync(url);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadAsByteArrayAsync() : null;
    }
}
