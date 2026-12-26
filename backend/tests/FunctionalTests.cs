using System.Net;
using System.Text;
using System.Text.Json;
using Emprendemos.Domain;

namespace Emprendemos.Tests;

public sealed class FunctionalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<Guid> PostIdAsync(HttpClient client, string path, object body)
        => (await JsonAsync(await client.PostAsJsonAsync(path, body))).GetProperty("id").GetGuid();

    private static object ContractBody(Guid unitId, string status = "Draft", decimal rent = 1000m) => new
    {
        contractType = "Individual", propertyUnitId = unitId, startDate = "2027-01-01", endDate = "2027-12-31",
        status, rentAmount = rent, paymentDay = 5, destinationType = "Residential", paymentTiming = "Advance"
    };

    private static async Task<(Guid Property, Guid Unit, Guid Contract)> CreateContractAsync(HttpClient client)
    {
        var property = await PostIdAsync(client, "/api/properties", new
        {
            propertyType = "Building", name = "Inmueble de prueba " + Guid.NewGuid(), address = "Dirección ficticia", city = "Prueba"
        });
        var unit = await PostIdAsync(client, $"/api/properties/{property}/units", new { unitType = "Apartment", unitNumber = "101" });
        var contract = await PostIdAsync(client, "/api/contracts", ContractBody(unit));
        return (property, unit, contract);
    }

    private static async Task<Guid> AddPartyAsync(HttpClient client, Guid contract, string role)
    {
        var party = await PostIdAsync(client, "/api/parties", new
        {
            partyType = "Person", displayName = "Persona ficticia " + Guid.NewGuid(), identificationType = "CC",
            identificationNumber = Guid.NewGuid().ToString("N"), primaryEmail = "prueba@example.invalid"
        });
        return await PostIdAsync(client, $"/api/contracts/{contract}/parties", new { partyId = party, partyRole = role, isPrimary = true });
    }

    private static async Task ActivateAsync(HttpClient client, Guid contract)
    {
        await AddPartyAsync(client, contract, "Landlord");
        await AddPartyAsync(client, contract, "Lessee");
        (await client.PostAsJsonAsync($"/api/contracts/{contract}/status", new { status = "Active", reason = "Prueba funcional" })).EnsureSuccessStatusCode();
    }

    private static Task<Guid> ChargeAsync(HttpClient client, Guid contract, decimal amount = 100m)
        => PostIdAsync(client, "/api/finance/charges", new { leaseContractId = contract, concept = "Rent", description = "Canon de prueba", amount, dueDate = "2027-01-05" });

    private static Task<Guid> PaymentAsync(HttpClient client, Guid? contract, decimal amount = 100m)
        => PostIdAsync(client, "/api/finance/payments", new { leaseContractId = contract, amount, paymentDate = "2027-01-05" });

    [Fact]
    public async Task EveryListAndContractDetailCanBeRead()
    {
        using var client = await factory.LoginAsync();
        var data = await CreateContractAsync(client);
        foreach (var path in new[] { "/api/parties", "/api/properties", "/api/properties/units", "/api/contracts", "/api/inventories", "/api/documents", "/api/finance/charges", "/api/finance/payments", "/api/maintenance", "/api/system/dashboard", "/api/system/audit", "/api/system/settings", "/api/system/search?q=prueba", $"/api/contracts/{data.Contract}", $"/api/properties/{data.Property}" })
            await JsonAsync(await client.GetAsync(path));
    }

    [Fact]
    public async Task AuthenticationAndCsrfAreRequired()
    {
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/contracts")).StatusCode);
        using var client = await factory.LoginAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/finance/payments", new { amount = 10 })).StatusCode);
    }

    [Fact]
    public async Task ContractMustStartInDraftAndHavePartiesBeforeActivation()
    {
        using var client = await factory.LoginAsync();
        var data = await CreateContractAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/contracts", ContractBody(data.Unit, "Active"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/contracts/{data.Contract}/status", new { status = "Active", reason = "Prueba" })).StatusCode);
        await ActivateAsync(client, data.Contract);
        var property = await JsonAsync(await client.GetAsync($"/api/properties/{data.Property}"));
        Assert.Equal("Leased", property.GetProperty("units")[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task ActiveContractAndParticipantsCannotBeOverwritten()
    {
        using var client = await factory.LoginAsync();
        var data = await CreateContractAsync(client);
        await ActivateAsync(client, data.Contract);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/contracts/{data.Contract}", ContractBody(data.Unit, "Active", 2000))).StatusCode);
        var detail = await JsonAsync(await client.GetAsync($"/api/contracts/{data.Contract}"));
        var partyLink = detail.GetProperty("parties")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/contracts/{data.Contract}/parties/{partyLink}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/contracts/{data.Contract}/parties", new { partyId = Guid.NewGuid(), partyRole = "Lessee" })).StatusCode);
    }

    [Fact]
    public async Task OverlappingContractsCannotBothActivate()
    {
        using var client = await factory.LoginAsync();
        var data = await CreateContractAsync(client);
        var second = await PostIdAsync(client, "/api/contracts", ContractBody(data.Unit));
        await AddPartyAsync(client, data.Contract, "Landlord"); await AddPartyAsync(client, data.Contract, "Lessee");
        await AddPartyAsync(client, second, "Landlord"); await AddPartyAsync(client, second, "Lessee");
        var results = await Task.WhenAll(new[] { data.Contract, second }.Select(id => client.PostAsJsonAsync($"/api/contracts/{id}/status", new { status = "Active", reason = "Prueba simultánea" })));
        Assert.Single(results.Where(x => x.IsSuccessStatusCode));
        Assert.Single(results.Where(x => x.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task ArchivedPropertyCannotActivateItsDraftContract()
    {
        using var client = await factory.LoginAsync();
        var data = await CreateContractAsync(client);
        await AddPartyAsync(client, data.Contract, "Landlord"); await AddPartyAsync(client, data.Contract, "Lessee");
        (await client.PostAsJsonAsync($"/api/properties/{data.Property}/archive", new { reason = "Prueba" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/contracts/{data.Contract}/status", new { status = "Active", reason = "Prueba" })).StatusCode);
    }

    [Fact]
    public async Task ReversalsRemoveDebtAndAvailableFunds()
    {
        using var client = await factory.LoginAsync();
        var data = await CreateContractAsync(client);
        var charge = await ChargeAsync(client, data.Contract);
        var payment = await PaymentAsync(client, data.Contract);
        (await client.PostAsJsonAsync($"/api/finance/charges/{charge}/reverse", new { reason = "Corrección de prueba" })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/finance/payments/{payment}/reverse", new { reason = "Corrección de prueba" })).EnsureSuccessStatusCode();
        var statement = await client.GetFromJsonAsync<StatementSummary>($"/api/finance/statements/{data.Contract}");
        Assert.NotNull(statement);
        Assert.Equal(0m, statement.TotalCharges); Assert.Equal(0m, statement.TotalPayments);
        Assert.Equal(0m, statement.OutstandingBalance); Assert.Equal(0m, statement.CreditBalance);
        Assert.Equal(0m, Assert.Single(statement.Charges).OutstandingBalance);
        Assert.Equal(0m, Assert.Single(statement.Payments).AvailableAmount);
    }

    [Fact]
    public async Task PartialAllocationAndReversalRebuildStatementAndFilters()
    {
        using var client = await factory.LoginAsync();
        var data = await CreateContractAsync(client);
        var charge = await ChargeAsync(client, data.Contract, 100m);
        var payment = await PaymentAsync(client, null, 150m);
        (await client.PostAsJsonAsync($"/api/finance/payments/{payment}/allocate", new { chargeId = charge, amount = 60 })).EnsureSuccessStatusCode();
        var statement = await client.GetFromJsonAsync<StatementSummary>($"/api/finance/statements/{data.Contract}");
        Assert.Equal(40m, statement!.OutstandingBalance); Assert.Equal(90m, statement.CreditBalance);
        var filtered = await client.GetFromJsonAsync<ChargeItem[]>($"/api/finance/charges?contractId={data.Contract}&status=PartiallyPaid");
        Assert.Equal(charge, Assert.Single(filtered!).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/finance/charges/{charge}/reverse", new { reason = "Prueba" })).StatusCode);
        (await client.PostAsJsonAsync($"/api/finance/payments/{payment}/reverse", new { reason = "Corrección" })).EnsureSuccessStatusCode();
        statement = await client.GetFromJsonAsync<StatementSummary>($"/api/finance/statements/{data.Contract}");
        Assert.Equal(100m, statement!.OutstandingBalance); Assert.Equal(0m, statement.CreditBalance);
        Assert.Equal(0m, statement.TotalAllocated);
    }

    [Fact]
    public async Task AllocationsCannotExceedPaymentOrCrossContracts()
    {
        using var client = await factory.LoginAsync();
        var first = await CreateContractAsync(client); var second = await CreateContractAsync(client);
        var charge = await ChargeAsync(client, first.Contract, 100); var otherCharge = await ChargeAsync(client, second.Contract);
        var payment = await PaymentAsync(client, first.Contract, 50);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/finance/payments/{payment}/allocate", new { chargeId = charge, amount = 51 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/finance/payments/{payment}/allocate", new { chargeId = otherCharge, amount = 20 })).StatusCode);
    }

    [Fact]
    public async Task SimultaneousAllocationsCannotOverpayCharge()
    {
        using var client = await factory.LoginAsync(); var data = await CreateContractAsync(client);
        var charge = await ChargeAsync(client, data.Contract); var first = await PaymentAsync(client, data.Contract, 80); var second = await PaymentAsync(client, data.Contract, 80);
        var results = await Task.WhenAll(new[] { first, second }.Select(id => client.PostAsJsonAsync($"/api/finance/payments/{id}/allocate", new { chargeId = charge, amount = 80 })));
        Assert.Single(results.Where(x => x.IsSuccessStatusCode)); Assert.Single(results.Where(x => x.StatusCode == HttpStatusCode.Conflict));
        var statement = await client.GetFromJsonAsync<StatementSummary>($"/api/finance/statements/{data.Contract}");
        Assert.Equal(20m, statement!.OutstandingBalance); Assert.Equal(80m, statement.TotalAllocated);
    }

    [Theory]
    [InlineData("0.001")]
    [InlineData("-1")]
    [InlineData("0")]
    public async Task InvalidMoneyIsRejectedBeforeDatabase(string value)
    {
        using var client = await factory.LoginAsync(); var data = await CreateContractAsync(client);
        var amount = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/finance/charges", new { leaseContractId = data.Contract, concept = "Rent", description = "Prueba", amount, dueDate = "2027-01-05" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/finance/payments", new { leaseContractId = data.Contract, amount, paymentDate = "2027-01-05" })).StatusCode);
    }

    [Fact]
    public async Task FinancialRulesKeepChronologicalVersions()
    {
        using var client = await factory.LoginAsync(); var data = await CreateContractAsync(client);
        foreach(var path in new[]{"commission","late-interest"})
        {
            object Rule(string from) => path == "commission"
                ? new { calculationType = "Percentage", percentage = 12.5m, effectiveFrom = from }
                : new { formulaType = "ManualRate", annualRate = 15m, graceDays = 3, effectiveFrom = from, requiresManualConfirmation = true };
            (await client.PutAsJsonAsync($"/api/contracts/{data.Contract}/{path}", Rule("2027-01-01"))).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/contracts/{data.Contract}/{path}", Rule("2027-01-01"))).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/contracts/{data.Contract}/{path}", Rule("2026-12-31"))).StatusCode);
            (await client.PutAsJsonAsync($"/api/contracts/{data.Contract}/{path}", Rule("2027-02-01"))).EnsureSuccessStatusCode();
        }
    }

    private static MultipartFormDataContent Upload(string text, Guid? document = null, string? entityType = null, string? entityId = null)
    {
        var form = new MultipartFormDataContent { { new StringContent("Documento ficticio"), "title" }, { new StringContent("Prueba"), "documentType" } };
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "file", "prueba.txt");
        if(document is not null)form.Add(new StringContent(document.ToString()!), "documentId");
        if(entityType is not null)form.Add(new StringContent(entityType), "entityType");
        if(entityId is not null)form.Add(new StringContent(entityId), "entityId");
        return form;
    }

    [Fact]
    public async Task DocumentsVersionAndDownloadWithoutReplacingOriginals()
    {
        using var client = await factory.LoginAsync(); var data = await CreateContractAsync(client);
        using var first = Upload("Original ficticio", entityType: "LeaseContract", entityId: data.Contract.ToString());
        var original = await JsonAsync(await client.PostAsync("/api/documents/upload", first)); var id = original.GetProperty("documentId").GetGuid();
        var originalVersion = original.GetProperty("versionId").GetGuid();
        using var second = Upload("Versión posterior", id); var newer = await JsonAsync(await client.PostAsync("/api/documents/upload", second));
        Assert.Equal(2, newer.GetProperty("versionNumber").GetInt32());
        Assert.Equal("Original ficticio", await client.GetStringAsync($"/api/documents/versions/{originalVersion}/download"));
        using var duplicate = Upload("Original ficticio", id);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/documents/upload", duplicate)).StatusCode);
        var detail = await JsonAsync(await client.GetAsync($"/api/documents/{id}")); Assert.Equal(2, detail.GetProperty("versions").GetArrayLength());
    }

    [Fact]
    public async Task InvalidDocumentLinksAndArchivedUploadsAreRejected()
    {
        using var client = await factory.LoginAsync();
        foreach(var link in new[]{("Party", "malformed"),("Party",Guid.NewGuid().ToString()),("Unknown",Guid.NewGuid().ToString())})
        {
            using var invalid = Upload("Ficticio", entityType:link.Item1,entityId:link.Item2);
            Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsync("/api/documents/upload",invalid)).StatusCode);
        }
        using var first=Upload("Archivo ficticio"); var doc=await JsonAsync(await client.PostAsync("/api/documents/upload",first));var id=doc.GetProperty("documentId").GetGuid();
        (await client.PostAsJsonAsync($"/api/documents/{id}/archive",new{reason="Prueba"})).EnsureSuccessStatusCode();
        using var second=Upload("Otra versión",id);Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsync("/api/documents/upload",second)).StatusCode);
    }

    [Fact]
    public async Task CompletedAndSignedInventoriesKeepTheirItems()
    {
        using var client=await factory.LoginAsync();var data=await CreateContractAsync(client);
        var inspection=await PostIdAsync(client,"/api/inventories",new{leaseContractId=data.Contract,inspectionType="Delivery",inspectionDate="2027-01-01"});
        var item=await PostIdAsync(client,$"/api/inventories/{inspection}/items",new{areaName="Sala",itemName="Puerta",quantity=1,conditionStatus="Good"});
        (await client.PostAsJsonAsync($"/api/inventories/{inspection}/status",new{status="Completed",reason="Prueba"})).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/inventories/{inspection}/status",new{status="Signed",reason="Prueba"})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await client.DeleteAsync($"/api/inventories/{inspection}/items/{item}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync($"/api/inventories/{inspection}/status",new{status="Draft",reason="Prueba"})).StatusCode);
        var detail=await JsonAsync(await client.GetAsync($"/api/inventories/{inspection}"));Assert.Single(detail.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task SupportCanBeDisabledAndItsSessionsAreRevoked()
    {
        using var admin=await factory.LoginAsync();using var support=await factory.LoginAsync(support:true);
        Assert.Equal(HttpStatusCode.Forbidden,(await support.GetAsync("/api/auth/accounts")).StatusCode);
        var accounts=await JsonAsync(await admin.GetAsync("/api/auth/accounts"));
        var id=accounts.EnumerateArray().Single(x=>x.GetProperty("username").GetString()==factory.SupportUsername).GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"/api/auth/accounts/{id}/active",new{isActive=false,reason="Prueba de revocación"})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,(await support.GetAsync("/api/contracts")).StatusCode);
        (await admin.PutAsJsonAsync($"/api/auth/accounts/{id}/active",new{isActive=true,reason="Fin de prueba"})).EnsureSuccessStatusCode();
        using var renewed=await factory.LoginAsync(support:true);
        Assert.Equal(HttpStatusCode.OK,(await renewed.GetAsync("/api/contracts")).StatusCode);
    }

    [Fact]
    public async Task PasswordChangeRevokesOtherSessions()
    {
        using var current=await factory.LoginAsync(support:true);using var other=await factory.LoginAsync(support:true);
        var newPassword=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        (await current.PostAsJsonAsync("/api/auth/change-password",new{currentPassword=factory.SupportPassword,newPassword})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,(await other.GetAsync("/api/contracts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await current.GetAsync("/api/contracts")).StatusCode);
        (await current.PostAsJsonAsync("/api/auth/change-password",new{currentPassword=newPassword,newPassword=factory.SupportPassword})).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task OwnershipPercentagesAreCheckedForFuturePeriods()
    {
        using var client=await factory.LoginAsync();var data=await CreateContractAsync(client);
        var owner=await PostIdAsync(client,"/api/parties",new{partyType="Person",displayName="Propietario ficticio",identificationType="CC",identificationNumber=Guid.NewGuid().ToString("N"),primaryEmail="owner@example.invalid"});
        object Ownership(string start,string end,decimal percentage)=>new{partyId=owner,ownershipPercentage=percentage,startsOn=start,endsOn=end};
        (await client.PostAsJsonAsync($"/api/properties/{data.Property}/owners",Ownership("2027-01-01","2027-01-31",100))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync($"/api/properties/{data.Property}/owners",Ownership("2027-01-15","2027-02-15",1))).StatusCode);
        (await client.PostAsJsonAsync($"/api/properties/{data.Property}/owners",Ownership("2027-02-01","2027-02-28",100))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ConcurrentOwnershipCannotExceedOneHundredPercent()
    {
        using var client=await factory.LoginAsync();var data=await CreateContractAsync(client);
        var owner=await PostIdAsync(client,"/api/parties",new{partyType="Person",displayName="Propietario ficticio",identificationType="CC",identificationNumber=Guid.NewGuid().ToString("N"),primaryEmail="owner@example.invalid"});
        var body=new{partyId=owner,ownershipPercentage=80,startsOn="2027-01-01",endsOn="2027-12-31"};
        var results=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>client.PostAsJsonAsync($"/api/properties/{data.Property}/owners",body)));
        Assert.Single(results.Where(x=>x.IsSuccessStatusCode));Assert.Single(results.Where(x=>x.StatusCode==HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task MaintenanceRejectsNegativeCostsAndUnrelatedContract()
    {
        using var client=await factory.LoginAsync();var first=await CreateContractAsync(client);var second=await CreateContractAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync("/api/maintenance",new{propertyUnitId=first.Unit,title="Prueba",description="Prueba",estimatedCost=-1})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync("/api/maintenance",new{propertyUnitId=first.Unit,leaseContractId=second.Contract,title="Prueba",description="Prueba"})).StatusCode);
    }
}
