using Emprendemos.Domain;

namespace Emprendemos.Tests;

public sealed class FinanceCalculatorTests
{
    [Theory]
    [InlineData("0.001", false)]
    [InlineData("0.005", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("100000000000000000", false)]
    public void MonetaryAmountsMustRemainPositiveAfterRounding(string value,bool valid)
        => Assert.Equal(valid,FinanceCalculator.IsValidAmount(decimal.Parse(value,System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void MoneyRoundsHalfCentsConsistently()
        => Assert.Equal(1.01m,FinanceCalculator.RoundMoney(1.005m));

    [Fact]
    public void Outstanding_NeverBecomesNegative()
    {
        Assert.Equal(0m, FinanceCalculator.Outstanding(100m, 120m));
    }

    [Fact]
    public void PartialAllocationProducesPartialStatus()
    {
        Assert.Equal("PartiallyPaid", FinanceCalculator.ChargeStatus(1_000m, 250m, new DateOnly(2026, 8, 1), new DateOnly(2026, 7, 24)));
        Assert.Equal("PartiallyAllocated", FinanceCalculator.PaymentStatus(1_000m, 250m));
    }

    [Fact]
    public void UnpaidPastDueChargeIsOverdue()
    {
        Assert.Equal("Overdue", FinanceCalculator.ChargeStatus(1_000m, 0m, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 24)));
    }
}
