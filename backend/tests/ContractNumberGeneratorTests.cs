using Emprendemos.Domain;

namespace Emprendemos.Tests;

public sealed class ContractNumberGeneratorTests
{
    [Theory]
    [InlineData(2026,1,"ESJ-2026-00001")]
    [InlineData(2027,125,"ESJ-2027-00125")]
    public void FormatsAnnualSequence(int year,int sequence,string expected)
        => Assert.Equal(expected,ContractNumberGenerator.Format(year,sequence));
}
