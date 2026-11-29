namespace NyangoPress.Shared.Common;

/// <summary>
/// Role codes aligned with Domain.Identity.Roles and JWT role claims.
/// </summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Cashier = "Cashier";
    public const string Operator = "Operator";
    public const string Driver = "Driver";
    public const string Customer = "Customer";

    public static readonly string[] AllStaff = [Admin, Manager, Cashier, Operator, Driver];

    public static string FromAlias(string roleOrCode) => roleOrCode.Trim().ToUpperInvariant() switch
    {
        "ADM" or "ADMIN" => Admin,
        "MGR" or "MANAGER" => Manager,
        "CAI" or "CASHIER" or "CAISSIER" => Cashier,
        "OPE" or "OPERATOR" => Operator,
        "LIV" or "DRIVER" or "LIVREUR" => Driver,
        "CLI" or "CUSTOMER" or "CLIENT" => Customer,
        _ => roleOrCode.Trim(),
    };
}
