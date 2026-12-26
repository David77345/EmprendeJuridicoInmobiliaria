using System.Globalization;

namespace Emprendemos.Domain;

public static class ContractNumberGenerator
{
    public static string Format(int year, int sequence)
    {
        if (year < 2000 || year > 9999) throw new ArgumentOutOfRangeException(nameof(year));
        if (sequence <= 0) throw new ArgumentOutOfRangeException(nameof(sequence));
        return $"ESJ-{year.ToString(CultureInfo.InvariantCulture)}-{sequence:00000}";
    }
}
