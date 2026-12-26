namespace Emprendemos.Domain;

public static class FinanceCalculator
{
    public const decimal MaximumAmount = 99_999_999_999_999_999.99m;

    public static decimal RoundMoney(decimal amount)
        => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static bool IsValidAmount(decimal amount)
        => amount > 0m && amount <= MaximumAmount && RoundMoney(amount) > 0m;

    public static bool IsOpenCharge(string status) => status is not ("Reversed" or "Archived");
    public static bool IsAvailablePayment(string status) => status is not ("Reversed" or "Refunded");

    public static decimal Outstanding(decimal chargeAmount, decimal allocatedAmount)
        => Math.Max(0m, decimal.Round(chargeAmount - allocatedAmount, 2, MidpointRounding.AwayFromZero));

    public static decimal Available(decimal paymentAmount, decimal allocatedAmount)
        => Math.Max(0m, decimal.Round(paymentAmount - allocatedAmount, 2, MidpointRounding.AwayFromZero));

    public static string ChargeStatus(decimal amount, decimal allocated, DateOnly dueDate, DateOnly today)
    {
        var outstanding = Outstanding(amount, allocated);
        if (outstanding == 0m) return "Paid";
        if (allocated > 0m) return "PartiallyPaid";
        return dueDate < today ? "Overdue" : "Posted";
    }

    public static string PaymentStatus(decimal amount, decimal allocated)
    {
        var available = Available(amount, allocated);
        if (available == 0m) return "FullyAllocated";
        if (allocated > 0m) return "PartiallyAllocated";
        return "Confirmed";
    }
}
