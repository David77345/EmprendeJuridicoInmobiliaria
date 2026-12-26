using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;
using Npgsql;

namespace Emprendemos.Features;

public static class InventoryEndpoints
{
    private static readonly HashSet<string> InspectionTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Delivery", "Return", "Periodic"
    };

    private static readonly HashSet<string> ConditionStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "New", "Good", "Acceptable", "Damaged", "Missing", "NotApplicable"
    };

    private static readonly IReadOnlyDictionary<string, HashSet<string>> AllowedTransitions =
        new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Draft"] = new(StringComparer.OrdinalIgnoreCase) { "Completed", "Archived" },
            ["Completed"] = new(StringComparer.OrdinalIgnoreCase) { "Draft", "Signed", "Archived" },
            ["Signed"] = new(StringComparer.OrdinalIgnoreCase) { "Archived" },
            ["Archived"] = new(StringComparer.OrdinalIgnoreCase)
        };

    public static IEndpointRouteBuilder MapInventoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventories").RequireAuthorization();
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/status", ChangeStatusAsync);
        group.MapPost("/{id:guid}/items", AddItemAsync);
        group.MapPut("/{id:guid}/items/{itemId:guid}", UpdateItemAsync);
        group.MapDelete("/{id:guid}/items/{itemId:guid}", DeleteItemAsync);
        return app;
    }

    private const string ListSql = """
        SELECT i.id,i.lease_contract_id,c.contract_number,
               p.name || ' — ' || u.unit_number AS property_label,
               i.inspection_type,i.inspection_date,i.status,
               count(ii.id)::int AS item_count,
               i.meter_notes,i.general_notes,i.created_at,i.updated_at
        FROM leases.handover_inspections i
        JOIN leases.lease_contracts c ON c.id=i.lease_contract_id
        JOIN properties.property_units u ON u.id=c.property_unit_id
        JOIN properties.properties p ON p.id=u.property_id
        LEFT JOIN leases.inventory_items ii ON ii.handover_inspection_id=i.id
        WHERE (@ContractId IS NULL OR i.lease_contract_id=@ContractId)
        GROUP BY i.id,c.contract_number,p.name,u.unit_number
        ORDER BY i.inspection_date DESC,i.created_at DESC
        LIMIT 300
        """;

    private static async Task<IResult> ListAsync(Guid? contractId, Database database, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<HandoverInspectionListItem>(new CommandDefinition(
            ListSql, new { ContractId = contractId }, cancellationToken: cancellationToken));
        return Results.Ok(rows);
    }

    private static async Task<IResult> GetAsync(Guid id, Database database, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var inspection = await connection.QuerySingleOrDefaultAsync<HandoverInspectionListItem>(new CommandDefinition(
            ListSql.Replace("WHERE (@ContractId IS NULL OR i.lease_contract_id=@ContractId)", "WHERE i.id=@Id"),
            new { Id = id }, cancellationToken: cancellationToken));
        if (inspection is null) return Results.NotFound();

        var items = await connection.QueryAsync<InventoryItemRecord>(new CommandDefinition("""
            SELECT id,handover_inspection_id,area_name,item_name,quantity,condition_status,
                   description,observations,sort_order,created_at,updated_at
            FROM leases.inventory_items
            WHERE handover_inspection_id=@Id
            ORDER BY sort_order,area_name,item_name
            """, new { Id = id }, cancellationToken: cancellationToken));
        return Results.Ok(new { inspection, items });
    }

    private static async Task<IResult> CreateAsync(
        CreateHandoverInspectionRequest request,
        Database database,
        CurrentUser currentUser,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        if (!InspectionTypes.Contains(request.InspectionType))
            return Results.BadRequest(new { message = "Tipo de inventario inválido." });
        if (request.InspectionDate < new DateOnly(2000, 1, 1) || request.InspectionDate > DateOnly.FromDateTime(DateTime.UtcNow.AddYears(2)))
            return Results.BadRequest(new { message = "La fecha del inventario no es válida." });

        var id = Guid.NewGuid();
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO leases.handover_inspections
                (id,lease_contract_id,inspection_type,inspection_date,meter_notes,general_notes,created_by_user_account_id)
                VALUES(@Id,@LeaseContractId,@InspectionType,@InspectionDate,@MeterNotes,@GeneralNotes,@CreatedBy)
                """, new
            {
                Id = id,
                request.LeaseContractId,
                InspectionType = Normalize(InspectionTypes, request.InspectionType),
                request.InspectionDate,
                MeterNotes = NullIfEmpty(request.MeterNotes),
                GeneralNotes = NullIfEmpty(request.GeneralNotes),
                CreatedBy = currentUser.UserId
            }, cancellationToken: cancellationToken));
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return Results.BadRequest(new { message = "El contrato seleccionado no existe." });
        }

        await audit.WriteAsync("HandoverInspection.Created", "HandoverInspection", id,
            details: new { request.LeaseContractId, request.InspectionType, request.InspectionDate },
            cancellationToken: cancellationToken);
        return Results.Created($"/api/inventories/{id}", new { id });
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateHandoverInspectionRequest request,
        Database database,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        if (!InspectionTypes.Contains(request.InspectionType))
            return Results.BadRequest(new { message = "Tipo de inventario inválido." });

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var status = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT status FROM leases.handover_inspections WHERE id=@Id FOR UPDATE", new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));
        if (status is null) return Results.NotFound();
        if (!string.Equals(status, "Draft", StringComparison.OrdinalIgnoreCase))
            return Results.Conflict(new { message = "Solo un inventario en borrador puede editarse." });

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE leases.handover_inspections
            SET inspection_type=@InspectionType,inspection_date=@InspectionDate,
                meter_notes=@MeterNotes,general_notes=@GeneralNotes,updated_at=now()
            WHERE id=@Id
            """, new
        {
            Id = id,
            InspectionType = Normalize(InspectionTypes, request.InspectionType),
            request.InspectionDate,
            MeterNotes = NullIfEmpty(request.MeterNotes),
            GeneralNotes = NullIfEmpty(request.GeneralNotes)
        }, transaction: transaction, cancellationToken: cancellationToken));
        await audit.WriteAsync("HandoverInspection.Updated", "HandoverInspection", id, transaction: transaction, cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id,
        ChangeStatusRequest request,
        Database database,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Results.BadRequest(new { message = "Debe indicar el motivo." });
        var target = AllowedTransitions.Keys.FirstOrDefault(x => x.Equals(request.Status, StringComparison.OrdinalIgnoreCase));
        if (target is null) return Results.BadRequest(new { message = "Estado inválido." });

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var current = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT status FROM leases.handover_inspections WHERE id=@Id FOR UPDATE", new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));
        if (current is null) return Results.NotFound();
        if (!AllowedTransitions.TryGetValue(current, out var allowed) || !allowed.Contains(target))
            return Results.Conflict(new { message = $"La transición de {current} a {target} no está permitida." });

        if (target is "Completed" or "Signed")
        {
            var itemCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT count(*) FROM leases.inventory_items WHERE handover_inspection_id=@Id", new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));
            if (itemCount == 0) return Results.BadRequest(new { message = "Agregue al menos un elemento antes de completar el inventario." });
        }

        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE leases.handover_inspections SET status=@Status,updated_at=now() WHERE id=@Id",
            new { Id = id, Status = target }, transaction: transaction, cancellationToken: cancellationToken));
        await audit.WriteAsync("HandoverInspection.StatusChanged", "HandoverInspection", id,
            reason: request.Reason.Trim(), details: new { PreviousStatus = current, Status = target },
            transaction: transaction, cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> AddItemAsync(
        Guid id,
        CreateInventoryItemRequest request,
        Database database,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        var validation = ValidateItem(request.AreaName, request.ItemName, request.Quantity, request.ConditionStatus);
        if (validation is not null) return Results.BadRequest(new { message = validation });

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var status = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT status FROM leases.handover_inspections WHERE id=@Id FOR UPDATE", new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));
        if (status is null) return Results.NotFound();
        if (status != "Draft") return Results.Conflict(new { message = "Solo se agregan elementos a un inventario en borrador." });

        var itemId = Guid.NewGuid();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO leases.inventory_items
            (id,handover_inspection_id,area_name,item_name,quantity,condition_status,description,observations,sort_order)
            VALUES(@ItemId,@InspectionId,@AreaName,@ItemName,@Quantity,@ConditionStatus,@Description,@Observations,@SortOrder)
            """, new
        {
            ItemId = itemId,
            InspectionId = id,
            AreaName = request.AreaName.Trim(),
            ItemName = request.ItemName.Trim(),
            request.Quantity,
            ConditionStatus = Normalize(ConditionStatuses, request.ConditionStatus),
            Description = NullIfEmpty(request.Description),
            Observations = NullIfEmpty(request.Observations),
            request.SortOrder
        }, transaction: transaction, cancellationToken: cancellationToken));
        await audit.WriteAsync("InventoryItem.Created", "InventoryItem", itemId,
            details: new { HandoverInspectionId = id, request.AreaName, request.ItemName }, transaction: transaction, cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.Created($"/api/inventories/{id}", new { id = itemId });
    }

    private static async Task<IResult> UpdateItemAsync(
        Guid id,
        Guid itemId,
        UpdateInventoryItemRequest request,
        Database database,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        var validation = ValidateItem(request.AreaName, request.ItemName, request.Quantity, request.ConditionStatus);
        if (validation is not null) return Results.BadRequest(new { message = validation });

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var status = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT status FROM leases.handover_inspections WHERE id=@Id FOR UPDATE", new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));
        if (status is null) return Results.NotFound();
        if (status != "Draft") return Results.Conflict(new { message = "Solo se edita un inventario en borrador." });

        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE leases.inventory_items
            SET area_name=@AreaName,item_name=@ItemName,quantity=@Quantity,
                condition_status=@ConditionStatus,description=@Description,
                observations=@Observations,sort_order=@SortOrder,updated_at=now()
            WHERE id=@ItemId AND handover_inspection_id=@InspectionId
            """, new
        {
            ItemId = itemId,
            InspectionId = id,
            AreaName = request.AreaName.Trim(),
            ItemName = request.ItemName.Trim(),
            request.Quantity,
            ConditionStatus = Normalize(ConditionStatuses, request.ConditionStatus),
            Description = NullIfEmpty(request.Description),
            Observations = NullIfEmpty(request.Observations),
            request.SortOrder
        }, transaction: transaction, cancellationToken: cancellationToken));
        if (affected == 0) return Results.NotFound();
        await audit.WriteAsync("InventoryItem.Updated", "InventoryItem", itemId, transaction: transaction, cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteItemAsync(
        Guid id,
        Guid itemId,
        Database database,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var status = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT status FROM leases.handover_inspections WHERE id=@Id FOR UPDATE", new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));
        if (status is null) return Results.NotFound();
        if (status != "Draft") return Results.Conflict(new { message = "Solo se eliminan elementos de un inventario en borrador." });

        var affected = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM leases.inventory_items WHERE id=@ItemId AND handover_inspection_id=@InspectionId",
            new { ItemId = itemId, InspectionId = id }, transaction: transaction, cancellationToken: cancellationToken));
        if (affected == 0) return Results.NotFound();
        await audit.WriteAsync("InventoryItem.Deleted", "InventoryItem", itemId,
            reason: "Eliminado mientras el inventario estaba en borrador.", transaction: transaction, cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static string? ValidateItem(string areaName, string itemName, decimal quantity, string conditionStatus)
    {
        if (string.IsNullOrWhiteSpace(areaName) || areaName.Trim().Length > 150)
            return "El área es obligatoria y admite hasta 150 caracteres.";
        if (string.IsNullOrWhiteSpace(itemName) || itemName.Trim().Length > 250)
            return "El elemento es obligatorio y admite hasta 250 caracteres.";
        if (quantity < 0 || quantity > 100_000)
            return "La cantidad no es válida.";
        if (!ConditionStatuses.Contains(conditionStatus))
            return "El estado del elemento no es válido.";
        return null;
    }

    private static string Normalize(HashSet<string> values, string value) =>
        values.First(x => x.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
