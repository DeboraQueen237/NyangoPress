using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Orders;

public class StorageLocation : Dev2Entity, IComparable<StorageLocation>
{
    public string Aisle
    {
        get;
        set => field = value?.Trim().ToUpperInvariant() ?? string.Empty;
    } = string.Empty;

    public string Rack
    {
        get;
        set => field = value?.Trim().ToUpperInvariant() ?? string.Empty;
    } = string.Empty;

    public string HangerNumber
    {
        get;
        set => field = value?.Trim().ToUpperInvariant() ?? string.Empty;
    } = string.Empty;

    public string Code { get; set; } = string.Empty;
    public bool IsOccupied { get; set; }
    public Guid? CurrentOrderItemId { get; set; }

    public void AssignItem(Guid orderItemId)
    {
        if (IsOccupied && CurrentOrderItemId != orderItemId)
        {
            throw new StorageLocationOccupiedException(Code);
        }

        IsOccupied = true;
        CurrentOrderItemId = orderItemId;
    }

    public void Release()
    {
        IsOccupied = false;
        CurrentOrderItemId = null;
    }

    public int CompareTo(StorageLocation? other)
    {
        if (other is null) return 1;

        var aisleCmp = string.Compare(Aisle, other.Aisle, StringComparison.OrdinalIgnoreCase);
        if (aisleCmp != 0) return aisleCmp;

        var rackCmp = CompareNatural(Rack, other.Rack);
        if (rackCmp != 0) return rackCmp;

        return CompareNatural(HangerNumber, other.HangerNumber);
    }

    public override string Describe()
        => $"{Code} ({(IsOccupied ? "Occupé" : "Libre")})";

    public static string BuildCode(string aisle, string rack, string hangerNumber)
        => $"{aisle.Trim().ToUpperInvariant()}-{rack.Trim().ToUpperInvariant()}-{hangerNumber.Trim().ToUpperInvariant()}";

    private static int CompareNatural(string left, string right)
    {
        if (int.TryParse(left, out var lNum) && int.TryParse(right, out var rNum))
            return lNum.CompareTo(rNum);
        return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
    }
}
