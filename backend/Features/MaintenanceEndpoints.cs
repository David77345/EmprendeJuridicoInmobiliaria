using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;

namespace Emprendemos.Features;

public static class MaintenanceEndpoints
{
    private static readonly HashSet<string> Priorities=new(StringComparer.OrdinalIgnoreCase){"Low","Normal","High","Urgent"};
    private static readonly HashSet<string> Statuses=new(StringComparer.OrdinalIgnoreCase){"Reported","Classified","AwaitingQuote","AwaitingApproval","Approved","Assigned","InProgress","Completed","Verified","Closed","Rejected","Cancelled"};
    private static readonly HashSet<string> Responsibilities=new(StringComparer.OrdinalIgnoreCase){"Owner","Lessee","Company","Insurer","Shared","Undetermined"};

    public static IEndpointRouteBuilder MapMaintenanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group=app.MapGroup("/api/maintenance").RequireAuthorization();
        group.MapGet("/",ListAsync);
        group.MapGet("/{id:guid}",GetAsync);
        group.MapPost("/",CreateAsync);
        group.MapPut("/{id:guid}",UpdateAsync);
        return app;
    }

    private const string SelectSql="""
        SELECT m.id,m.property_unit_id,m.lease_contract_id,p.name||' — '||p.address||' / '||u.unit_number property_label,
               m.title,m.description,m.priority,m.status,m.economic_responsibility,m.estimated_cost,m.actual_cost,
               m.reported_date,m.completed_date,m.notes,m.created_at
        FROM maintenance.maintenance_records m
        JOIN properties.property_units u ON u.id=m.property_unit_id
        JOIN properties.properties p ON p.id=u.property_id
        """;

    private static async Task<IResult> ListAsync(string? status,Database database,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var rows=await connection.QueryAsync<MaintenanceItem>(new CommandDefinition(SelectSql+" WHERE (@Status IS NULL OR m.status=@Status) ORDER BY CASE m.priority WHEN 'Urgent' THEN 1 WHEN 'High' THEN 2 WHEN 'Normal' THEN 3 ELSE 4 END,m.reported_date DESC",new{Status=string.IsNullOrWhiteSpace(status)?null:status},cancellationToken:ct));
        return Results.Ok(rows);
    }

    private static async Task<IResult> GetAsync(Guid id,Database database,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var row=await connection.QuerySingleOrDefaultAsync<MaintenanceItem>(new CommandDefinition(SelectSql+" WHERE m.id=@Id",new{Id=id},cancellationToken:ct));
        return row is null?Results.NotFound():Results.Ok(row);
    }

    private static async Task<IResult> CreateAsync(CreateMaintenanceRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.Title)||string.IsNullOrWhiteSpace(request.Description))return Results.BadRequest(new{message="Título y descripción son obligatorios."});
        if(request.Title.Trim().Length>250)return Results.BadRequest(new{message="El título admite hasta 250 caracteres."});
        if(request.EstimatedCost is <0)return Results.BadRequest(new{message="El costo estimado no puede ser negativo."});
        var priority=Normalize(Priorities,request.Priority??"Normal");
        var responsibility=Normalize(Responsibilities,request.EconomicResponsibility??"Undetermined");
        if(priority is null||responsibility is null)return Results.BadRequest(new{message="Prioridad o responsable económico inválido."});
        var id=Guid.NewGuid();
        await using var connection=await database.OpenConnectionAsync(ct);
        if(request.LeaseContractId is not null && !await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM leases.lease_contracts WHERE id=@Id AND property_unit_id=@UnitId)",new{Id=request.LeaseContractId,UnitId=request.PropertyUnitId},cancellationToken:ct)))
            return Results.BadRequest(new{message="El contrato no pertenece a la unidad seleccionada."});
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO maintenance.maintenance_records
                (id,property_unit_id,lease_contract_id,title,description,priority,economic_responsibility,estimated_cost,notes)
                VALUES(@Id,@PropertyUnitId,@LeaseContractId,@Title,@Description,@Priority,@Responsibility,@EstimatedCost,@Notes)
                """,new{Id=id,request.PropertyUnitId,request.LeaseContractId,Title=request.Title.Trim(),Description=request.Description.Trim(),Priority=priority,Responsibility=responsibility,request.EstimatedCost,request.Notes},cancellationToken:ct));
        }
        catch(Npgsql.PostgresException ex) when(ex.SqlState==Npgsql.PostgresErrorCodes.ForeignKeyViolation){return Results.BadRequest(new{message="La unidad o contrato no existe."});}
        await audit.WriteAsync("Maintenance.Created","MaintenanceRecord",id,details:new{request.PropertyUnitId,request.Title},cancellationToken:ct);
        return Results.Created($"/api/maintenance/{id}",new{id});
    }

    private static async Task<IResult> UpdateAsync(Guid id,UpdateMaintenanceRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.Title)||request.Title.Trim().Length>250||string.IsNullOrWhiteSpace(request.Description))return Results.BadRequest(new{message="Título y descripción son obligatorios; el título admite hasta 250 caracteres."});
        if(request.EstimatedCost is <0 || request.ActualCost is <0)return Results.BadRequest(new{message="Los costos no pueden ser negativos."});
        var priority=Normalize(Priorities,request.Priority);var status=Normalize(Statuses,request.Status);var responsibility=Normalize(Responsibilities,request.EconomicResponsibility);
        if(priority is null||status is null||responsibility is null)return Results.BadRequest(new{message="Prioridad, estado o responsable económico inválido."});
        if((status is "Completed" or "Verified" or "Closed") && request.ActualCost is null)return Results.BadRequest(new{message="Registre el costo real o indique cero antes de cerrar."});
        await using var connection=await database.OpenConnectionAsync(ct);
        var affected=await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE maintenance.maintenance_records SET title=@Title,description=@Description,priority=@Priority,status=@Status,
            economic_responsibility=@Responsibility,estimated_cost=@EstimatedCost,actual_cost=@ActualCost,completed_date=@CompletedDate,
            notes=@Notes,updated_at=now() WHERE id=@Id
            """,new{Id=id,request.Title,request.Description,Priority=priority,Status=status,Responsibility=responsibility,request.EstimatedCost,request.ActualCost,request.CompletedDate,request.Notes},cancellationToken:ct));
        if(affected==0)return Results.NotFound();
        await audit.WriteAsync("Maintenance.Updated","MaintenanceRecord",id,details:new{Status=status},cancellationToken:ct);
        return Results.NoContent();
    }

    private static string? Normalize(HashSet<string> values,string value)=>values.FirstOrDefault(x=>x.Equals(value,StringComparison.OrdinalIgnoreCase));
}
