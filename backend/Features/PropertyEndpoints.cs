using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;
using Npgsql;

namespace Emprendemos.Features;

public static class PropertyEndpoints
{
    private static readonly HashSet<string> PropertyTypes = new(StringComparer.OrdinalIgnoreCase)
        { "Building", "House", "Commercial", "Other" };
    private static readonly HashSet<string> PropertyStatuses = new(StringComparer.OrdinalIgnoreCase)
        { "Active", "Inactive", "Archived" };
    private static readonly HashSet<string> UnitTypes = new(StringComparer.OrdinalIgnoreCase)
        { "Apartment", "House", "CommercialUnit", "Parking", "Storage", "Room", "Other" };
    private static readonly HashSet<string> UnitStatuses = new(StringComparer.OrdinalIgnoreCase)
        { "Draft", "Available", "Reserved", "Leased", "UnderMaintenance", "Inactive", "Archived" };

    public static IEndpointRouteBuilder MapPropertyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/properties").RequireAuthorization();
        group.MapGet("/", ListAsync);
        group.MapGet("/units", ListUnitsAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/archive", ArchiveAsync);
        group.MapPost("/{id:guid}/units", AddUnitAsync);
        group.MapPut("/units/{unitId:guid}", UpdateUnitAsync);
        group.MapPost("/{id:guid}/owners", AddOwnerAsync);
        group.MapDelete("/{id:guid}/owners/{ownershipId:guid}", RemoveOwnerAsync);
        return app;
    }

    private static async Task<IResult> ListAsync(string? search, string? status, Database database, CancellationToken ct)
    {
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? "Active" : NormalizeOrNull(PropertyStatuses, status);
        if (normalizedStatus is null) return Results.BadRequest(new { message = "Estado de inmueble inválido." });

        const string sql = """
            SELECT p.id,p.property_type,p.name,p.address,p.city,p.department,p.status,
                   count(u.id)::int unit_count,p.created_at
            FROM properties.properties p
            LEFT JOIN properties.property_units u ON u.property_id=p.id
            WHERE p.status=@Status
              AND (@Search IS NULL OR p.name ILIKE '%'||@Search||'%' OR p.address ILIKE '%'||@Search||'%'
                   OR COALESCE(p.real_estate_registration,'') ILIKE '%'||@Search||'%')
            GROUP BY p.id
            ORDER BY p.name
            LIMIT 300
            """;
        await using var connection = await database.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<PropertyListItem>(new CommandDefinition(sql, new
        {
            Search = NullIfEmpty(search),
            Status = normalizedStatus
        }, cancellationToken: ct));
        return Results.Ok(rows);
    }

    private static async Task<IResult> ListUnitsAsync(Database database, CancellationToken ct)
    {
        const string sql = """
            SELECT u.id,u.property_id,u.unit_type,u.unit_number,u.floor,u.bedrooms,u.bathrooms,u.area_sqm,u.status,
                   p.name||' — '||p.address||' / '||u.unit_number AS notes
            FROM properties.property_units u
            JOIN properties.properties p ON p.id=u.property_id
            WHERE u.status<>'Archived' AND p.status<>'Archived'
            ORDER BY p.name,u.unit_number
            """;
        await using var connection = await database.OpenConnectionAsync(ct);
        return Results.Ok(await connection.QueryAsync<PropertyUnitListItem>(new CommandDefinition(sql, cancellationToken: ct)));
    }

    private static async Task<IResult> GetAsync(Guid id, Database database, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        var property = await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("""
            SELECT id,property_type,name,address,city,department,country,real_estate_registration,cadastral_reference,
                   legal_notes,status,created_at,updated_at
            FROM properties.properties WHERE id=@Id
            """, new { Id = id }, cancellationToken: ct));
        if (property is null) return Results.NotFound();

        var units = (await connection.QueryAsync<PropertyUnitListItem>(new CommandDefinition("""
            SELECT id,property_id,unit_type,unit_number,floor,bedrooms,bathrooms,area_sqm,status,notes
            FROM properties.property_units WHERE property_id=@Id ORDER BY unit_number
            """, new { Id = id }, cancellationToken: ct))).AsList();
        var owners = (await connection.QueryAsync<OwnershipItem>(new CommandDefinition("""
            SELECT o.id,o.property_id,o.party_id,p.display_name owner_name,o.ownership_percentage,o.starts_on,o.ends_on,
                   o.is_payment_recipient,o.notes
            FROM properties.property_ownerships o JOIN parties.parties p ON p.id=o.party_id
            WHERE o.property_id=@Id ORDER BY o.starts_on DESC,p.display_name
            """, new { Id = id }, cancellationToken: ct))).AsList();

        var result = new PropertyDetail(property.id, property.property_type, property.name, property.address, property.city,
            property.department, property.country, property.real_estate_registration, property.cadastral_reference,
            property.legal_notes, property.status, property.created_at, property.updated_at, units, owners);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateAsync(CreatePropertyRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var errors = ValidateProperty(request.PropertyType, request.Name, request.Address, request.City);
        if (errors.Any(e => e is not null)) return ApiValidation.Problem(errors);

        var id = Guid.NewGuid();
        await using var connection = await database.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO properties.properties
            (id,property_type,name,address,city,department,real_estate_registration,cadastral_reference,legal_notes)
            VALUES (@Id,@PropertyType,@Name,@Address,@City,@Department,@RealEstateRegistration,@CadastralReference,@LegalNotes)
            """, new
        {
            Id = id,
            PropertyType = Normalize(PropertyTypes, request.PropertyType),
            Name = request.Name.Trim(),
            Address = request.Address.Trim(),
            City = request.City.Trim(),
            Department = string.IsNullOrWhiteSpace(request.Department) ? "Antioquia" : request.Department.Trim(),
            RealEstateRegistration = NullIfEmpty(request.RealEstateRegistration),
            CadastralReference = NullIfEmpty(request.CadastralReference),
            LegalNotes = NullIfEmpty(request.LegalNotes)
        }, cancellationToken: ct));
        await audit.WriteAsync("Property.Created", "Property", id,
            details: new { request.Name, request.Address }, cancellationToken: ct);
        return Results.Created($"/api/properties/{id}", new { id });
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdatePropertyRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var errors = ValidateProperty(request.PropertyType, request.Name, request.Address, request.City);
        var status = NormalizeOrNull(PropertyStatuses, request.Status);
        if (status is null) errors.Add("Estado de inmueble inválido.");
        if (status == "Archived") errors.Add("Use la operación de archivo e indique el motivo.");
        if (errors.Any(e => e is not null)) return ApiValidation.Problem(errors);

        await using var connection = await database.OpenConnectionAsync(ct);
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE properties.properties SET property_type=@PropertyType,name=@Name,address=@Address,city=@City,
            department=@Department,real_estate_registration=@RealEstateRegistration,cadastral_reference=@CadastralReference,
            legal_notes=@LegalNotes,status=@Status,updated_at=now() WHERE id=@Id
            """, new
        {
            Id = id,
            PropertyType = Normalize(PropertyTypes, request.PropertyType),
            Name = request.Name.Trim(),
            Address = request.Address.Trim(),
            City = request.City.Trim(),
            Department = string.IsNullOrWhiteSpace(request.Department) ? "Antioquia" : request.Department.Trim(),
            RealEstateRegistration = NullIfEmpty(request.RealEstateRegistration),
            CadastralReference = NullIfEmpty(request.CadastralReference),
            LegalNotes = NullIfEmpty(request.LegalNotes),
            Status = status
        }, cancellationToken: ct));
        if (affected == 0) return Results.NotFound();
        await audit.WriteAsync("Property.Updated", "Property", id, cancellationToken: ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ArchiveAsync(Guid id, ArchiveRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) return Results.BadRequest(new { message = "Debe indicar el motivo." });
        await using var connection = await database.OpenConnectionAsync(ct);

        var hasActiveContract = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS(
              SELECT 1 FROM leases.lease_contracts c
              JOIN properties.property_units u ON u.id=c.property_unit_id
              WHERE u.property_id=@Id
                AND c.status IN ('Signed','Active','ExpiringSoon','TerminationInProgress')
            )
            """, new { Id = id }, cancellationToken: ct));
        if (hasActiveContract)
            return Results.Conflict(new { message = "No se puede archivar un inmueble con contratos vigentes o en terminación." });

        await using var transaction = await connection.BeginTransactionAsync(ct);
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE properties.properties
            SET status='Archived',archived_at=now(),archive_reason=@Reason,updated_at=now()
            WHERE id=@Id AND status<>'Archived'
            """, new { Id = id, Reason = request.Reason.Trim() }, transaction, cancellationToken: ct));
        if (affected == 0)
        {
            await transaction.RollbackAsync(ct);
            return Results.NotFound();
        }
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE properties.property_units SET status='Archived',updated_at=now()
            WHERE property_id=@Id AND status<>'Archived'
            """, new { Id = id }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);

        await audit.WriteAsync("Property.Archived", "Property", id, reason: request.Reason, cancellationToken: ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AddUnitAsync(Guid id, CreatePropertyUnitRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var errors = new List<string?>
        {
            ApiValidation.Required(request.UnitType, "Tipo de unidad", 40),
            ApiValidation.Required(request.UnitNumber, "Número o nombre de unidad", 100)
        };
        if (!UnitTypes.Contains(request.UnitType)) errors.Add("Tipo de unidad inválido.");
        if (request.Bedrooms is < 0) errors.Add("El número de habitaciones no puede ser negativo.");
        if (request.Bathrooms is < 0) errors.Add("El número de baños no puede ser negativo.");
        if (request.AreaSqm is <= 0) errors.Add("El área debe ser mayor que cero.");
        if (errors.Any(e => e is not null)) return ApiValidation.Problem(errors);

        var unitId = Guid.NewGuid();
        await using var connection = await database.OpenConnectionAsync(ct);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO properties.property_units(id,property_id,unit_type,unit_number,floor,bedrooms,bathrooms,area_sqm,notes)
                VALUES(@Id,@PropertyId,@UnitType,@UnitNumber,@Floor,@Bedrooms,@Bathrooms,@AreaSqm,@Notes)
                """, new
            {
                Id = unitId,
                PropertyId = id,
                UnitType = Normalize(UnitTypes, request.UnitType),
                UnitNumber = request.UnitNumber.Trim(),
                Floor = NullIfEmpty(request.Floor),
                request.Bedrooms,
                request.Bathrooms,
                request.AreaSqm,
                Notes = NullIfEmpty(request.Notes)
            }, cancellationToken: ct));
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return Results.NotFound();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Results.Conflict(new { message = "Ya existe una unidad con ese número." });
        }
        await audit.WriteAsync("PropertyUnit.Created", "PropertyUnit", unitId,
            details: new { PropertyId = id, request.UnitNumber }, cancellationToken: ct);
        return Results.Created($"/api/properties/{id}", new { id = unitId });
    }

    private static async Task<IResult> UpdateUnitAsync(Guid unitId, UpdatePropertyUnitRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var errors = new List<string?>
        {
            ApiValidation.Required(request.UnitType, "Tipo de unidad", 40),
            ApiValidation.Required(request.UnitNumber, "Número o nombre de unidad", 100)
        };
        var status = NormalizeOrNull(UnitStatuses, request.Status);
        if (!UnitTypes.Contains(request.UnitType)) errors.Add("Tipo de unidad inválido.");
        if (status is null) errors.Add("Estado de unidad inválido.");
        if (status == "Archived") errors.Add("La unidad se archiva junto con el inmueble o mediante un flujo documentado.");
        if (request.Bedrooms is < 0 || request.Bathrooms is < 0 || request.AreaSqm is <= 0)
            errors.Add("Los valores físicos de la unidad son inválidos.");
        if (errors.Any(e => e is not null)) return ApiValidation.Problem(errors);

        await using var connection = await database.OpenConnectionAsync(ct);
        try
        {
            var affected = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE properties.property_units SET unit_type=@UnitType,unit_number=@UnitNumber,floor=@Floor,bedrooms=@Bedrooms,
                bathrooms=@Bathrooms,area_sqm=@AreaSqm,status=@Status,notes=@Notes,updated_at=now() WHERE id=@Id
                """, new
            {
                Id = unitId,
                UnitType = Normalize(UnitTypes, request.UnitType),
                UnitNumber = request.UnitNumber.Trim(),
                Floor = NullIfEmpty(request.Floor),
                request.Bedrooms,
                request.Bathrooms,
                request.AreaSqm,
                Status = status,
                Notes = NullIfEmpty(request.Notes)
            }, cancellationToken: ct));
            if (affected == 0) return Results.NotFound();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Results.Conflict(new { message = "Ya existe una unidad con ese número dentro del inmueble." });
        }
        await audit.WriteAsync("PropertyUnit.Updated", "PropertyUnit", unitId, cancellationToken: ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AddOwnerAsync(Guid id, AddOwnershipRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if (FinanceCalculator.RoundMoney(request.OwnershipPercentage) <= 0 || request.OwnershipPercentage > 100)
            return Results.BadRequest(new { message = "El porcentaje debe estar entre 0 y 100." });
        if (request.EndsOn is { } end && end < request.StartsOn)
            return Results.BadRequest(new { message = "La fecha final no puede ser anterior a la fecha inicial." });

        await using var connection = await database.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var propertyStatus=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT status FROM properties.properties WHERE id=@Id FOR UPDATE",new{Id=id},transaction,cancellationToken:ct));
        if(propertyStatus is null)return Results.NotFound();
        if(propertyStatus!="Active")return Results.Conflict(new{message="El inmueble debe estar activo para asociar propietarios."});
        var percentage=FinanceCalculator.RoundMoney(request.OwnershipPercentage);
        // The total can increase only on a start date. Check every such boundary
        // inside the proposed inclusive period, including future ownerships.
        var maximum=await connection.ExecuteScalarAsync<decimal>(new CommandDefinition("""
            SELECT COALESCE(max(total),0) FROM (
                SELECT d.day,sum(o.ownership_percentage) total
                FROM (
                    SELECT @StartsOn::date AS day
                    UNION SELECT starts_on FROM properties.property_ownerships
                    WHERE property_id=@Id AND starts_on>=@StartsOn AND (@EndsOn::date IS NULL OR starts_on<=@EndsOn)
                ) d
                JOIN properties.property_ownerships o ON o.property_id=@Id
                    AND o.starts_on<=d.day AND (o.ends_on IS NULL OR o.ends_on>=d.day)
                GROUP BY d.day
            ) totals
            """,new{Id=id,request.StartsOn,request.EndsOn},transaction,cancellationToken:ct));
        if(maximum+percentage>100m)return Results.BadRequest(new{message="La suma de porcentajes superaría 100 % durante la vigencia indicada."});

        var ownershipId = Guid.NewGuid();
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO properties.property_ownerships(id,property_id,party_id,ownership_percentage,starts_on,ends_on,is_payment_recipient,notes)
                VALUES(@Id,@PropertyId,@PartyId,@Percentage,@StartsOn,@EndsOn,@IsPaymentRecipient,@Notes)
                """, new
            {
                Id = ownershipId,
                PropertyId = id,
                request.PartyId,
                Percentage = percentage,
                request.StartsOn,
                request.EndsOn,
                request.IsPaymentRecipient,
                Notes = NullIfEmpty(request.Notes)
            }, transaction, cancellationToken: ct));
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return Results.BadRequest(new { message = "El inmueble o propietario no existe." });
        }
        await audit.WriteAsync("PropertyOwnership.Created", "PropertyOwnership", ownershipId,
            details: new { PropertyId = id, request.PartyId, OwnershipPercentage=percentage }, cancellationToken: ct, transaction: transaction);
        await transaction.CommitAsync(ct);
        return Results.Created($"/api/properties/{id}", new { id = ownershipId });
    }

    private static async Task<IResult> RemoveOwnerAsync(Guid id, Guid ownershipId, Database database, AuditService audit, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE properties.property_ownerships
            SET ends_on=CASE WHEN ends_on IS NULL OR ends_on>current_date THEN current_date ELSE ends_on END
            WHERE id=@OwnershipId AND property_id=@PropertyId
            """, new { OwnershipId = ownershipId, PropertyId = id }, cancellationToken: ct));
        if (affected == 0) return Results.NotFound();
        await audit.WriteAsync("PropertyOwnership.Ended", "PropertyOwnership", ownershipId, cancellationToken: ct);
        return Results.NoContent();
    }

    private static List<string?> ValidateProperty(string propertyType, string name, string address, string city)
    {
        var errors = new List<string?>
        {
            ApiValidation.Required(propertyType, "Tipo de inmueble", 40),
            ApiValidation.Required(name, "Nombre", 250),
            ApiValidation.Required(address, "Dirección", 500),
            ApiValidation.Required(city, "Ciudad", 150)
        };
        if (!PropertyTypes.Contains(propertyType)) errors.Add("Tipo de inmueble inválido.");
        return errors;
    }

    private static string Normalize(HashSet<string> allowed, string value) =>
        allowed.First(x => x.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static string? NormalizeOrNull(HashSet<string> allowed, string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : allowed.FirstOrDefault(x => x.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
