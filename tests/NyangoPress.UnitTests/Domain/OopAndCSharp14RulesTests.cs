using FluentAssertions;
using NyangoPress.Domain.Catalog;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Customers;
using NyangoPress.Domain.Orders;
using Xunit;

namespace NyangoPress.UnitTests.Domain;

/// <summary>
/// Vérifie les 4 piliers de la POO (Abstraction, Encapsulation, Héritage, Polymorphisme),
/// le mot-clé C# 14 `field`, IComparable&lt;T&gt;, les clauses de garde et les exceptions métier.
/// </summary>
public sealed class OopAndCSharp14RulesTests
{
    [Fact]
    public void Encapsulation_CSharp14Field_NormalizesGarmentAndCustomerProperties()
    {
        // Arrange & Act
        var garment = new GarmentType
        {
            Code = "  kaba_lux  ",
            Name = "  Kaba Ngondo  ",
            Category = "  "
        };
        var customer = new Customer
        {
            CustomerCode = "CLI-001",
            FullName = "  Amina Mbarga  ",
            Phone = "+237699001122"
        };

        // Assert
        garment.Code.Should().Be("KABA_LUX");
        garment.Name.Should().Be("Kaba Ngondo");
        garment.Category.Should().Be("Hauts");
        customer.FullName.Should().Be("Amina Mbarga");
    }

    [Fact]
    public void Polymorphism_BaseEntityDescribeAndToString_DispatchesToConcreteTypes()
    {
        // Arrange
        List<BaseEntity> entities =
        [
            new GarmentType { Code = "SUIT", Name = "Costume", Category = "Tenues" },
            new Customer { CustomerCode = "CLI-042", FullName = "Jean Paul", Phone = "+237670000001" },
            new StorageLocation { Aisle = "A", Rack = "1", HangerNumber = "03", Code = "A-1-03", IsOccupied = true },
            new Order { TicketNumber = "NP-2026-0099", InvoiceNumber = "FAC-2026-0099", TotalFcfa = 12_500m }
        ];

        // Act
        var descriptions = entities.Select(e => e.ToString()).ToList();

        // Assert
        descriptions[0].Should().Contain("Costume").And.Contain("SUIT");
        descriptions[1].Should().Contain("Jean Paul").And.Contain("CLI-042");
        descriptions[2].Should().Contain("A-1-03").And.Contain("Occupé");
        descriptions[3].Should().Contain("NP-2026-0099").And.Contain("FAC-2026-0099");
    }

    [Fact]
    public void StorageLocation_IComparable_SortsNaturallyByAisleRackAndHanger()
    {
        // Arrange
        List<StorageLocation> locations =
        [
            new() { Aisle = "b", Rack = "1", HangerNumber = "2", Code = "B-1-02" },
            new() { Aisle = "a", Rack = "1", HangerNumber = "10", Code = "A-1-10" },
            new() { Aisle = "a", Rack = "1", HangerNumber = "2", Code = "A-1-02" },
            new() { Aisle = "a", Rack = "1", HangerNumber = "1", Code = "A-1-01" }
        ];

        // Act
        locations.Sort();

        // Assert
        locations.Select(l => l.Code).Should().Equal("A-1-01", "A-1-02", "A-1-10", "B-1-02");
    }

    [Fact]
    public void StorageLocation_AssignItemWhenOccupied_ThrowsDomainRuleException()
    {
        // Arrange
        var loc = new StorageLocation { Aisle = "A", Rack = "1", HangerNumber = "01", Code = "A-1-01" };
        var firstItem = Guid.CreateVersion7();
        var secondItem = Guid.CreateVersion7();
        loc.AssignItem(firstItem);

        // Act
        var act = () => loc.AssignItem(secondItem);

        // Assert
        act.Should().Throw<StorageLocationOccupiedException>()
            .Which.Code.Should().Be("Storage.Occupied");

        loc.Release();
        loc.IsOccupied.Should().BeFalse();
        loc.AssignItem(secondItem);
        loc.CurrentOrderItemId.Should().Be(secondItem);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-500)]
    public void Order_RecordPayment_WithNonPositiveAmount_ThrowsArgumentOutOfRange(int invalidAmount)
    {
        // Arrange
        var order = new Order { TotalFcfa = 5_000m };

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => order.RecordPayment(invalidAmount));
    }

    [Fact]
    public void Order_RecordPayment_UsesExactDecimalAndUpdatesBalance()
    {
        // Arrange
        var order = new Order { TotalFcfa = 7_500m, StorageFeeFcfa = 500m };

        // Act
        order.RecordPayment(3_000m);
        order.RecordPayment(5_000m);

        // Assert
        order.TotalDueFcfa.Should().Be(8_000m);
        order.BalanceFcfa.Should().Be(0m);
        order.IsFullyPaid.Should().BeTrue();
    }

    [Fact]
    public void Customer_AddLoyaltyPoints_RejectsNegativeValues()
    {
        // Arrange
        var customer = new Customer { FullName = "Debora" };

        // Act
        customer.AddLoyaltyPoints(120);

        // Assert
        customer.LoyaltyPoints.Should().Be(120);
        Assert.Throws<ArgumentOutOfRangeException>(() => customer.AddLoyaltyPoints(-10));
    }
}
