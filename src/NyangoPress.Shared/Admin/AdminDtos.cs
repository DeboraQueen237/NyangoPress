namespace NyangoPress.Shared.Admin;

public sealed record EmployeeListDto(
    Guid Id,
    string UserName,
    string FullName,
    string Email,
    string? PhoneNumber,
    string Role,
    bool IsActive,
    DateTimeOffset? LastLoginAt);

public sealed record EmployeeDetailDto(
    Guid Id,
    string UserName,
    string FullName,
    string Email,
    string? PhoneNumber,
    string Role,
    bool IsActive,
    bool MustChangePassword,
    DateTimeOffset? LastLoginAt,
    string? WhatsAppNumber,
    string? Address,
    string Language,
    DateOnly? HireDate,
    string? Notes,
    bool HasPhoto,
    DateTimeOffset CreatedAt);

public sealed record CreateEmployeeDto(
    string UserName,
    string FullName,
    string Email,
    string Role,
    string? PhoneNumber = null,
    string? WhatsAppNumber = null,
    string? Address = null,
    string Language = "fr",
    DateOnly? HireDate = null);

public sealed record CreateEmployeeResultDto(
    EmployeeDetailDto Employee,
    string? TemporaryPassword);

public sealed record UpdateEmployeeDto(
    string FullName,
    string Email,
    string Role,
    string? PhoneNumber = null,
    string? WhatsAppNumber = null,
    string? Address = null,
    DateOnly? HireDate = null,
    string? Notes = null);

public sealed record ProfileViewDto(
    Guid Id,
    string UserName,
    string FullName,
    string Email,
    string? PhoneNumber,
    string Role,
    string? WhatsAppNumber,
    string? Address,
    string Language,
    string Theme,
    bool HasPhoto);

public sealed record UpdateProfileDto(
    string FullName,
    string? PhoneNumber,
    string? WhatsAppNumber,
    string? Address,
    string Language,
    string Theme);

public sealed record SettingItemDto(
    string Key,
    string Category,
    string Label,
    string Type,
    string Value,
    bool IsDefault,
    bool ReadOnly);

public sealed record UpdateSettingsDto(Dictionary<string, string?> Values);

public sealed record PublicCompanyDto(
    string Name,
    string Phone,
    string Email,
    string Address,
    string CurrencyCode,
    bool HasLogo);

public sealed record AuditLogItemDto(
    Guid Id,
    DateTimeOffset At,
    Guid? UserId,
    string? UserName,
    string? IpAddress,
    string Action,
    string? EntityName,
    string? EntityId);

public sealed record AuditLogDetailDto(
    Guid Id,
    DateTimeOffset At,
    Guid? UserId,
    string? UserName,
    string? IpAddress,
    string Action,
    string? EntityName,
    string? EntityId,
    string? OldValues,
    string? NewValues);

public sealed record EquipmentItemDto(
    Guid Id,
    string Name,
    string Code,
    string? Category,
    string? Brand,
    string? SerialNumber,
    string Status,
    DateOnly? PurchaseDate,
    int? MaintenanceIntervalDays,
    DateOnly? LastMaintenanceOn,
    DateOnly? NextMaintenanceDue,
    string? Notes,
    bool IsActive,
    IReadOnlyList<EquipmentMaintenanceEntryDto> Maintenances);

public sealed record EquipmentMaintenanceEntryDto(
    Guid Id,
    DateOnly PerformedOn,
    string Description,
    decimal Cost,
    string? Provider,
    bool IsRepair);

public sealed record SaveEquipmentDto(
    string Name,
    string Code,
    string? Category,
    string? Brand,
    string? SerialNumber,
    string Status,
    DateOnly? PurchaseDate,
    int? MaintenanceIntervalDays,
    DateOnly? LastMaintenanceOn,
    string? Notes,
    bool IsActive = true);

public sealed record RecordMaintenanceDto(
    DateOnly PerformedOn,
    string Description,
    decimal Cost,
    string? Provider,
    bool IsRepair,
    string? NewStatus);

public sealed record AffluenceForecastViewDto(
    int HistoryDays,
    string Method,
    IReadOnlyList<AffluenceDayViewDto> Days);

public sealed record AffluenceDayViewDto(
    DateOnly Date,
    string DayOfWeek,
    int Expected,
    int Scheduled,
    string Level);

public sealed record ReorderSuggestionViewDto(
    Guid ProductId,
    string ProductName,
    string Unit,
    decimal QuantityOnHand,
    decimal MinThreshold,
    decimal OnOrder,
    decimal SuggestedQuantity,
    Guid? SupplierId,
    string? SupplierName,
    decimal UnitCost);

public sealed record InventorySessionSummaryViewDto(
    Guid Id,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? ClosedAt,
    int ProductCount,
    int CountedCount);

public sealed record InventoryLineViewDto(
    Guid ProductId,
    string ProductName,
    string Unit,
    decimal ExpectedQuantity,
    decimal? CountedQuantity,
    decimal? Difference,
    decimal DifferenceValue);

public sealed record InventorySessionDetailViewDto(
    Guid Id,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? ClosedAt,
    string? Notes,
    IReadOnlyList<InventoryLineViewDto> Lines,
    int CountedCount,
    int DifferenceCount,
    decimal DifferenceValue);

public sealed record InventoryCountInputDto(Guid ProductId, decimal CountedQuantity);
