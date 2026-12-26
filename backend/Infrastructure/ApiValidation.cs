using System.Text.RegularExpressions;

namespace Emprendemos.Infrastructure;

public static partial class ApiValidation
{
    public static string? Required(string? value, string field, int maxLength = 500)
    {
        if (string.IsNullOrWhiteSpace(value)) return $"{field} es obligatorio.";
        if (value.Trim().Length > maxLength) return $"{field} supera el máximo de {maxLength} caracteres.";
        return null;
    }

    public static string? OptionalEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Length > 250 || !EmailRegex().IsMatch(value)) return "El correo no tiene un formato válido.";
        return null;
    }

    public static IResult Problem(IEnumerable<string?> errors)
    {
        var list = errors.Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().Distinct().ToArray();
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = list });
    }

    [GeneratedRegex("^[^\\s@]+@[^\\s@]+\\.[^\\s@]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();
}
