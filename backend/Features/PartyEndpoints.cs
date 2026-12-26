using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;
using Npgsql;

namespace Emprendemos.Features;

public static class PartyEndpoints
{
    private static readonly HashSet<string> PartyTypes = new(StringComparer.OrdinalIgnoreCase) { "Person", "Organization" };
    private static readonly HashSet<string> IdentificationTypes = new(StringComparer.OrdinalIgnoreCase) { "CC", "CE", "PPT", "PEP", "NIT", "Other" };
    private static readonly HashSet<string> PrivacyStatuses = new(StringComparer.OrdinalIgnoreCase) { "Pending", "Granted", "Denied", "NotRequired" };

    public static IEndpointRouteBuilder MapPartyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/parties").RequireAuthorization();
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/archive", ArchiveAsync);
        return app;
    }

    private static async Task<IResult> ListAsync(string? search, string? status, Database database, CancellationToken ct)
    {
        const string sql = """
        SELECT p.id,p.party_type,p.display_name,
               COALESCE(pd.identification_type, CASE WHEN od.party_id IS NOT NULL THEN 'NIT' END) identification_type,
               COALESCE(pd.identification_number,od.tax_identification_number) identification_number,
               p.primary_phone,p.primary_email,p.status,p.created_at
        FROM parties.parties p
        LEFT JOIN parties.person_details pd ON pd.party_id=p.id
        LEFT JOIN parties.organization_details od ON od.party_id=p.id
        WHERE (@Status IS NULL OR p.status=@Status)
          AND (@Search IS NULL OR p.display_name ILIKE '%'||@Search||'%'
               OR COALESCE(pd.identification_number,od.tax_identification_number,'') ILIKE '%'||@Search||'%'
               OR COALESCE(p.primary_phone,'') ILIKE '%'||@Search||'%'
               OR COALESCE(p.primary_email,'') ILIKE '%'||@Search||'%')
        ORDER BY p.display_name
        LIMIT 300
        """;
        await using var connection = await database.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<PartyListItem>(new CommandDefinition(sql, new
        {
            Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            Status = string.IsNullOrWhiteSpace(status) ? "Active" : status
        }, cancellationToken: ct));
        return Results.Ok(rows);
    }

    private static async Task<IResult> GetAsync(Guid id, Database database, CancellationToken ct)
    {
        const string sql = """
        SELECT p.id,p.party_type,p.display_name,pd.full_name,pd.identification_type,pd.identification_number,
               od.legal_name,od.tax_identification_number,od.legal_representative_name,
               p.primary_phone,p.primary_email,p.notification_address,p.city,p.department,p.country,
               pd.occupation,p.observations,p.privacy_authorization_status,p.status,p.created_at,p.updated_at
        FROM parties.parties p
        LEFT JOIN parties.person_details pd ON pd.party_id=p.id
        LEFT JOIN parties.organization_details od ON od.party_id=p.id
        WHERE p.id=@Id
        """;
        await using var connection = await database.OpenConnectionAsync(ct);
        var item = await connection.QuerySingleOrDefaultAsync<PartyDetail>(new CommandDefinition(sql, new { Id = id }, cancellationToken: ct));
        return item is null ? Results.NotFound() : Results.Ok(item);
    }

    private static async Task<IResult> CreateAsync(CreatePartyRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var errors = new List<string?>
        {
            ApiValidation.Required(request.PartyType, "Tipo de persona", 30),
            ApiValidation.Required(request.DisplayName, "Nombre", 250),
            ApiValidation.OptionalEmail(request.PrimaryEmail)
        };
        if (!PartyTypes.Contains(request.PartyType)) errors.Add("Tipo de persona inválido.");
        if (!PrivacyStatuses.Contains(request.PrivacyAuthorizationStatus ?? "Pending")) errors.Add("Estado de autorización de datos inválido.");
        if (string.IsNullOrWhiteSpace(request.PrimaryPhone) && string.IsNullOrWhiteSpace(request.PrimaryEmail)) errors.Add("Debe indicar teléfono o correo.");
        if (string.Equals(request.PartyType,"Person", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(request.IdentificationType) || !IdentificationTypes.Contains(request.IdentificationType)) errors.Add("Tipo de identificación inválido.");
            errors.Add(ApiValidation.Required(request.IdentificationNumber, "Número de identificación", 80));
        }
        else errors.Add(ApiValidation.Required(request.IdentificationNumber, "NIT", 80));
        if (errors.Any(e => e is not null)) return ApiValidation.Problem(errors);

        var id = Guid.NewGuid();
        await using var connection = await database.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO parties.parties
                (id,party_type,display_name,primary_phone,primary_email,notification_address,city,department,country,observations,privacy_authorization_status)
                VALUES (@Id,@PartyType,@DisplayName,@PrimaryPhone,@PrimaryEmail,@NotificationAddress,@City,@Department,@Country,@Observations,@PrivacyStatus)
                """, new
            {
                Id = id, PartyType = Normalize(request.PartyType), DisplayName = request.DisplayName.Trim(),
                PrimaryPhone = NullIfEmpty(request.PrimaryPhone), PrimaryEmail = request.PrimaryEmail?.Trim().ToLowerInvariant(), NotificationAddress = NullIfEmpty(request.NotificationAddress),
                City = NullIfEmpty(request.City), Department = NullIfEmpty(request.Department), Country = string.IsNullOrWhiteSpace(request.Country) ? "Colombia" : request.Country.Trim(),
                Observations = NullIfEmpty(request.Observations), PrivacyStatus = NormalizePrivacy(request.PrivacyAuthorizationStatus ?? "Pending")
            }, tx, cancellationToken: ct));

            if (string.Equals(request.PartyType,"Person", StringComparison.OrdinalIgnoreCase))
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO parties.person_details(party_id,full_name,identification_type,identification_number,occupation)
                    VALUES (@Id,@FullName,@IdentificationType,@IdentificationNumber,@Occupation)
                    """, new { Id = id, FullName = request.DisplayName.Trim(), IdentificationType = NormalizeIdentification(request.IdentificationType!), IdentificationNumber = request.IdentificationNumber!.Trim(), Occupation = NullIfEmpty(request.Occupation) }, tx, cancellationToken: ct));
            else
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO parties.organization_details(party_id,legal_name,tax_identification_number,legal_representative_name)
                    VALUES (@Id,@LegalName,@TaxId,@LegalRepresentativeName)
                    """, new { Id = id, LegalName = request.DisplayName.Trim(), TaxId = request.IdentificationNumber!.Trim(), LegalRepresentativeName = NullIfEmpty(request.LegalRepresentativeName) }, tx, cancellationToken: ct));

            await tx.CommitAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await tx.RollbackAsync(ct);
            return Results.Conflict(new { message = "Ya existe una persona u organización con esa identificación." });
        }
        await audit.WriteAsync("Party.Created", "Party", id, details: new { request.PartyType, request.DisplayName }, cancellationToken: ct);
        return Results.Created($"/api/parties/{id}", new { id });
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdatePartyRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var errors = new List<string?> { ApiValidation.Required(request.DisplayName, "Nombre", 250), ApiValidation.OptionalEmail(request.PrimaryEmail) };
        if (string.IsNullOrWhiteSpace(request.PrimaryPhone) && string.IsNullOrWhiteSpace(request.PrimaryEmail)) errors.Add("Debe conservar al menos un teléfono o correo.");
        if (!PrivacyStatuses.Contains(request.PrivacyAuthorizationStatus ?? "Pending")) errors.Add("Estado de autorización de datos inválido.");
        if (errors.Any(e => e is not null)) return ApiValidation.Problem(errors);
        await using var connection = await database.OpenConnectionAsync(ct);
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE parties.parties SET display_name=@DisplayName,primary_phone=@PrimaryPhone,primary_email=@PrimaryEmail,
            notification_address=@NotificationAddress,city=@City,department=@Department,country=@Country,
            observations=@Observations,privacy_authorization_status=@PrivacyStatus,updated_at=now()
            WHERE id=@Id
            """, new
        {
            Id = id, DisplayName = request.DisplayName.Trim(), PrimaryPhone = NullIfEmpty(request.PrimaryPhone),
            PrimaryEmail = request.PrimaryEmail?.Trim().ToLowerInvariant(), NotificationAddress = NullIfEmpty(request.NotificationAddress),
            City = NullIfEmpty(request.City), Department = NullIfEmpty(request.Department), Country = string.IsNullOrWhiteSpace(request.Country) ? "Colombia" : request.Country.Trim(),
            Observations = NullIfEmpty(request.Observations), PrivacyStatus = NormalizePrivacy(request.PrivacyAuthorizationStatus ?? "Pending")
        }, cancellationToken: ct));
        if (affected == 0) return Results.NotFound();
        await connection.ExecuteAsync(new CommandDefinition("UPDATE parties.person_details SET full_name=@Name,occupation=@Occupation WHERE party_id=@Id; UPDATE parties.organization_details SET legal_name=@Name,legal_representative_name=@Representative WHERE party_id=@Id", new { Id = id, Name = request.DisplayName.Trim(), Occupation = NullIfEmpty(request.Occupation), Representative = NullIfEmpty(request.LegalRepresentativeName) }, cancellationToken: ct));
        await audit.WriteAsync("Party.Updated", "Party", id, cancellationToken: ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ArchiveAsync(Guid id, ArchiveRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) return Results.BadRequest(new { message = "Debe indicar el motivo de archivo." });
        await using var connection = await database.OpenConnectionAsync(ct);
        var hasActiveRelations = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS(
              SELECT 1 FROM leases.lease_parties lp JOIN leases.lease_contracts lc ON lc.id=lp.lease_contract_id
              WHERE lp.party_id=@Id AND lc.status IN ('Signed','Active','ExpiringSoon','TerminationInProgress')
              UNION ALL
              SELECT 1 FROM properties.property_ownerships po
              WHERE po.party_id=@Id AND po.starts_on<=current_date AND (po.ends_on IS NULL OR po.ends_on>=current_date)
            )
            """,new{Id=id},cancellationToken:ct));
        if(hasActiveRelations)return Results.Conflict(new{message="La persona tiene relaciones contractuales o de propiedad vigentes. Finalícelas antes de archivar."});
        var affected = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE parties.parties SET status='Archived',archived_at=now(),archive_reason=@Reason,updated_at=now() WHERE id=@Id AND status<>'Archived'",
            new { Id = id, Reason = request.Reason.Trim() }, cancellationToken: ct));
        if (affected == 0) return Results.NotFound();
        await audit.WriteAsync("Party.Archived", "Party", id, reason: request.Reason, cancellationToken: ct);
        return Results.NoContent();
    }

    private static string Normalize(string value) => value.Equals("Organization", StringComparison.OrdinalIgnoreCase) ? "Organization" : "Person";
    private static string NormalizeIdentification(string value) => IdentificationTypes.First(x=>x.Equals(value,StringComparison.OrdinalIgnoreCase));
    private static string NormalizePrivacy(string value) => PrivacyStatuses.First(x=>x.Equals(value,StringComparison.OrdinalIgnoreCase));
    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
