using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;

namespace Emprendemos.Features;

public static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/health",async(Database db,CancellationToken ct)=>await db.IsReadyAsync(ct)?Results.Ok(new{status="healthy",utc=DateTimeOffset.UtcNow}):Results.StatusCode(503)).AllowAnonymous();
        var group=app.MapGroup("/api/system").RequireAuthorization();
        group.MapGet("/dashboard",DashboardAsync);
        group.MapGet("/audit",AuditAsync);
        group.MapGet("/settings",SettingsAsync);
        group.MapGet("/search",SearchAsync);
        return app;
    }

    private static async Task<IResult> DashboardAsync(Database database,CancellationToken ct)
    {
        const string sql="""
            SELECT
             (SELECT count(*) FROM parties.parties WHERE status='Active')::int active_parties,
             (SELECT count(*) FROM properties.properties WHERE status='Active')::int active_properties,
             (SELECT count(*) FROM properties.property_units WHERE status='Available')::int available_units,
             (SELECT count(*) FROM leases.lease_contracts WHERE status IN ('Active','ExpiringSoon','TerminationInProgress'))::int active_contracts,
             (SELECT count(*) FROM leases.lease_contracts WHERE status IN ('Active','ExpiringSoon') AND end_date BETWEEN current_date AND current_date+interval '60 days')::int expiring_contracts,
             (SELECT count(*) FROM finance.charges c LEFT JOIN (SELECT charge_id,sum(amount) amount FROM finance.payment_allocations WHERE reversed_at IS NULL GROUP BY charge_id) a ON a.charge_id=c.id WHERE c.status NOT IN ('Reversed','Archived') AND c.due_date<current_date AND c.amount-COALESCE(a.amount,0)>0)::int overdue_charges,
             (SELECT COALESCE(sum(GREATEST(0,c.amount-COALESCE(a.amount,0))),0) FROM finance.charges c LEFT JOIN (SELECT charge_id,sum(amount) amount FROM finance.payment_allocations WHERE reversed_at IS NULL GROUP BY charge_id) a ON a.charge_id=c.id WHERE c.status NOT IN ('Reversed','Archived'))::numeric outstanding_balance,
             (SELECT count(*) FROM maintenance.maintenance_records WHERE status NOT IN ('Closed','Rejected','Cancelled'))::int open_maintenance,
             (SELECT count(*) FROM documents.documents WHERE status='Active')::int documents
            """;
        await using var connection=await database.OpenConnectionAsync(ct);
        return Results.Ok(await connection.QuerySingleAsync<DashboardSummary>(new CommandDefinition(sql,cancellationToken:ct)));
    }

    private static async Task<IResult> AuditAsync(int? limit,string? action,Database database,CancellationToken ct)
    {
        var take=Math.Clamp(limit??100,1,500);
        await using var connection=await database.OpenConnectionAsync(ct);
        var rows=await connection.QueryAsync<AuditItem>(new CommandDefinition("""
            SELECT id,username,action,entity_type,entity_id,outcome,reason,details::text details,ip_address,created_at
            FROM audit.audit_events WHERE (@Action IS NULL OR action ILIKE '%'||@Action||'%') ORDER BY created_at DESC LIMIT @Take
            """,new{Action=string.IsNullOrWhiteSpace(action)?null:action.Trim(),Take=take},cancellationToken:ct));
        return Results.Ok(rows);
    }

    private static async Task<IResult> SettingsAsync(Database database,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var rows=await connection.QueryAsync<dynamic>(new CommandDefinition("SELECT setting_key,setting_value,description,updated_at FROM system.application_settings ORDER BY setting_key",cancellationToken:ct));
        return Results.Ok(rows);
    }

    private static async Task<IResult> SearchAsync(string q,Database database,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(q)||q.Trim().Length<2)return Results.Ok(Array.Empty<object>());
        var query=q.Trim();
        await using var connection=await database.OpenConnectionAsync(ct);
        var results=await connection.QueryAsync<dynamic>(new CommandDefinition("""
            SELECT 'Party' result_type,p.id,p.display_name title,COALESCE(pd.identification_number,od.tax_identification_number,p.primary_phone,p.primary_email,'') subtitle
            FROM parties.parties p LEFT JOIN parties.person_details pd ON pd.party_id=p.id LEFT JOIN parties.organization_details od ON od.party_id=p.id
            WHERE p.display_name ILIKE '%'||@Q||'%' OR COALESCE(pd.identification_number,od.tax_identification_number,'') ILIKE '%'||@Q||'%' OR COALESCE(p.primary_phone,'') ILIKE '%'||@Q||'%' OR COALESCE(p.primary_email,'') ILIKE '%'||@Q||'%'
            UNION ALL
            SELECT 'Property',p.id,p.name,p.address FROM properties.properties p WHERE p.name ILIKE '%'||@Q||'%' OR p.address ILIKE '%'||@Q||'%' OR COALESCE(p.real_estate_registration,'') ILIKE '%'||@Q||'%'
            UNION ALL
            SELECT 'Contract',c.id,c.contract_number,p.address||' / '||u.unit_number FROM leases.lease_contracts c JOIN properties.property_units u ON u.id=c.property_unit_id JOIN properties.properties p ON p.id=u.property_id WHERE c.contract_number ILIKE '%'||@Q||'%'
            LIMIT 100
            """,new{Q=query},cancellationToken:ct));
        return Results.Ok(results);
    }
}
