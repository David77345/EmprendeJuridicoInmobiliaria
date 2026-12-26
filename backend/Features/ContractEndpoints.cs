using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;
using Npgsql;

namespace Emprendemos.Features;

public static class ContractEndpoints
{
    private static readonly HashSet<string> ContractTypes = new(StringComparer.OrdinalIgnoreCase) { "Individual", "Joint", "Shared", "BoardingHouse", "Other" };
    private static readonly HashSet<string> PartyRoles = new(StringComparer.OrdinalIgnoreCase) { "Landlord", "Owner", "Lessee", "CoLessee", "JointDebtor", "SolidaryLessee", "LegalRepresentative", "PropertyManager" };
    private static readonly HashSet<string> Statuses = new(StringComparer.OrdinalIgnoreCase) { "Draft", "UnderReview", "PendingSignatures", "Signed", "Active", "ExpiringSoon", "TerminationInProgress", "Terminated", "Settled", "Archived" };
    private static readonly HashSet<string> BlockingStatuses = new(StringComparer.OrdinalIgnoreCase) { "Signed", "Active", "ExpiringSoon", "TerminationInProgress" };
    private static readonly HashSet<string> PaymentTimings = new(StringComparer.OrdinalIgnoreCase) { "Advance", "Arrears" };
    private static readonly HashSet<string> CommissionTypes = new(StringComparer.OrdinalIgnoreCase) { "Percentage", "FixedAmount" };
    private static readonly HashSet<string> PenaltyCalculationTypes = new(StringComparer.OrdinalIgnoreCase) { "FixedAmount", "RentMultiple", "Percentage" };
    private static readonly IReadOnlyDictionary<string, HashSet<string>> AllowedTransitions = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["Draft"] = new(StringComparer.OrdinalIgnoreCase) { "UnderReview", "PendingSignatures", "Signed", "Active", "Archived" },
        ["UnderReview"] = new(StringComparer.OrdinalIgnoreCase) { "Draft", "PendingSignatures", "Signed", "Active", "Archived" },
        ["PendingSignatures"] = new(StringComparer.OrdinalIgnoreCase) { "UnderReview", "Signed", "Active", "Archived" },
        ["Signed"] = new(StringComparer.OrdinalIgnoreCase) { "Active", "TerminationInProgress", "Terminated", "Archived" },
        ["Active"] = new(StringComparer.OrdinalIgnoreCase) { "ExpiringSoon", "TerminationInProgress", "Terminated" },
        ["ExpiringSoon"] = new(StringComparer.OrdinalIgnoreCase) { "Active", "TerminationInProgress", "Terminated" },
        ["TerminationInProgress"] = new(StringComparer.OrdinalIgnoreCase) { "Active", "Terminated" },
        ["Terminated"] = new(StringComparer.OrdinalIgnoreCase) { "Settled", "Archived" },
        ["Settled"] = new(StringComparer.OrdinalIgnoreCase) { "Archived" },
        ["Archived"] = new(StringComparer.OrdinalIgnoreCase)
    };

    public static IEndpointRouteBuilder MapContractEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/contracts").RequireAuthorization();
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/status", ChangeStatusAsync);
        group.MapPost("/{id:guid}/parties", AddPartyAsync);
        group.MapDelete("/{id:guid}/parties/{leasePartyId:guid}", RemovePartyAsync);
        group.MapPut("/{id:guid}/commission", UpsertCommissionAsync);
        group.MapPut("/{id:guid}/late-interest", UpsertLateInterestAsync);
        group.MapPost("/{id:guid}/penalties", AddPenaltyAsync);
        group.MapDelete("/{id:guid}/penalties/{penaltyId:guid}", RemovePenaltyAsync);
        return app;
    }

    private static async Task<IResult> ListAsync(string? search, string? status, Database database, CancellationToken ct)
    {
        const string sql = """
            SELECT c.id,c.contract_number,c.contract_type,c.property_unit_id,
                   p.name||' — '||p.address||' / '||u.unit_number property_label,
                   c.start_date,c.end_date,c.status,c.rent_amount,c.payment_day::int payment_day,
                   GREATEST(0,COALESCE(ch.total_charges,0)-COALESCE(al.total_allocated,0)) outstanding_balance,
                   c.created_at
            FROM leases.lease_contracts c
            JOIN properties.property_units u ON u.id=c.property_unit_id
            JOIN properties.properties p ON p.id=u.property_id
            LEFT JOIN (SELECT lease_contract_id,sum(amount) total_charges FROM finance.charges WHERE status NOT IN ('Reversed','Archived') GROUP BY lease_contract_id) ch ON ch.lease_contract_id=c.id
            LEFT JOIN (SELECT c2.lease_contract_id,sum(a.amount) total_allocated FROM finance.payment_allocations a JOIN finance.charges c2 ON c2.id=a.charge_id WHERE a.reversed_at IS NULL GROUP BY c2.lease_contract_id) al ON al.lease_contract_id=c.id
            WHERE (@Status IS NULL OR c.status=@Status)
              AND (@Search IS NULL OR c.contract_number ILIKE '%'||@Search||'%' OR p.address ILIKE '%'||@Search||'%' OR p.name ILIKE '%'||@Search||'%')
            ORDER BY c.end_date,c.contract_number
            LIMIT 300
            """;
        await using var connection=await database.OpenConnectionAsync(ct);
        var rows=await connection.QueryAsync<ContractListItem>(new CommandDefinition(sql,new{Search=string.IsNullOrWhiteSpace(search)?null:search.Trim(),Status=string.IsNullOrWhiteSpace(status)?null:status},cancellationToken:ct));
        return Results.Ok(rows);
    }

    private static async Task<IResult> GetAsync(Guid id, Database database, CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var row=await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("""
            SELECT c.id,c.contract_number,c.contract_type,c.property_unit_id,p.name||' — '||p.address||' / '||u.unit_number property_label,
                   c.contract_place,c.signed_date,c.start_date,c.end_date,c.status,c.destination_type,c.rent_amount,c.payment_day,
                   c.payment_timing,c.payment_instructions,c.administration_fee,c.security_deposit,c.notice_months,c.next_increase_date,c.notes
            FROM leases.lease_contracts c JOIN properties.property_units u ON u.id=c.property_unit_id JOIN properties.properties p ON p.id=u.property_id
            WHERE c.id=@Id
            """,new{Id=id},cancellationToken:ct));
        if(row is null)return Results.NotFound();
        var parties=(await connection.QueryAsync<LeasePartyItem>(new CommandDefinition("""
            SELECT lp.id,lp.party_id,p.display_name party_name,lp.party_role,lp.is_primary,lp.notes
            FROM leases.lease_parties lp JOIN parties.parties p ON p.id=lp.party_id
            WHERE lp.lease_contract_id=@Id ORDER BY lp.party_role,p.display_name
            """,new{Id=id},cancellationToken:ct))).AsList();
        var commission=await connection.QuerySingleOrDefaultAsync<CommissionRuleItem>(new CommandDefinition("SELECT id,calculation_type,percentage,fixed_amount,calculation_base,effective_from,effective_to,notes FROM leases.commission_rules WHERE lease_contract_id=@Id ORDER BY effective_from DESC LIMIT 1",new{Id=id},cancellationToken:ct));
        var interest=await connection.QuerySingleOrDefaultAsync<LateInterestRuleItem>(new CommandDefinition("SELECT id,formula_type,annual_rate,grace_days,effective_from,effective_to,source_notes,requires_manual_confirmation FROM leases.late_interest_rules WHERE lease_contract_id=@Id ORDER BY effective_from DESC LIMIT 1",new{Id=id},cancellationToken:ct));
        var penalties=(await connection.QueryAsync<PenaltyRuleItem>(new CommandDefinition("SELECT id,penalty_type,calculation_type,value,application_condition,requires_manual_confirmation FROM leases.penalty_rules WHERE lease_contract_id=@Id ORDER BY created_at",new{Id=id},cancellationToken:ct))).AsList();
        var result=new ContractDetail(row.id,row.contract_number,row.contract_type,row.property_unit_id,row.property_label,row.contract_place,row.signed_date,row.start_date,row.end_date,row.status,row.destination_type,row.rent_amount,(int)row.payment_day,row.payment_timing,row.payment_instructions,row.administration_fee,row.security_deposit,row.notice_months,row.next_increase_date,row.notes,parties,commission,interest,penalties);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateAsync(CreateContractRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var requestedStatus = request.Status ?? "Draft";
        var paymentTiming = request.PaymentTiming ?? "Advance";
        var errors=Validate(request.ContractType,request.StartDate,request.EndDate,request.RentAmount,request.PaymentDay,requestedStatus);
        if(!PaymentTimings.Contains(paymentTiming)) errors.Add("Momento de pago inválido.");
        if(!requestedStatus.Equals("Draft",StringComparison.OrdinalIgnoreCase)) errors.Add("Los contratos se crean en borrador. Vincule las partes y cambie el estado con un motivo.");
        ValidateExtras(errors,request.AdministrationFee,request.SecurityDeposit,request.NoticeMonths);
        if(errors.Count>0)return ApiValidation.Problem(errors);
        var normalizedStatus = Normalize(Statuses, requestedStatus);
        var normalizedTiming = Normalize(PaymentTimings, paymentTiming);
        await using var connection=await database.OpenConnectionAsync(ct);
        var number=string.IsNullOrWhiteSpace(request.ContractNumber)?await NextNumberAsync(connection,request.StartDate.Year,ct):request.ContractNumber.Trim();
        if(BlockingStatuses.Contains(normalizedStatus) && await HasOverlapAsync(connection,request.PropertyUnitId,request.StartDate,request.EndDate,null,ct))return Results.Conflict(new{message="La unidad ya tiene un contrato activo o firmado con fechas superpuestas."});
        var id=Guid.NewGuid();
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO leases.lease_contracts
                (id,contract_number,contract_type,property_unit_id,contract_place,signed_date,start_date,end_date,status,destination_type,
                 rent_amount,payment_day,payment_timing,payment_instructions,administration_fee,security_deposit,notice_months,next_increase_date,notes)
                VALUES(@Id,@ContractNumber,@ContractType,@PropertyUnitId,@ContractPlace,@SignedDate,@StartDate,@EndDate,@Status,@DestinationType,
                 @RentAmount,@PaymentDay,@PaymentTiming,@PaymentInstructions,@AdministrationFee,@SecurityDeposit,@NoticeMonths,@NextIncreaseDate,@Notes)
                """,new{Id=id,ContractNumber=number,ContractType=Normalize(ContractTypes,request.ContractType),request.PropertyUnitId,request.ContractPlace,request.SignedDate,request.StartDate,request.EndDate,Status=normalizedStatus,DestinationType=request.DestinationType??"Residential",RentAmount=FinanceCalculator.RoundMoney(request.RentAmount),request.PaymentDay,PaymentTiming=normalizedTiming,request.PaymentInstructions,request.AdministrationFee,request.SecurityDeposit,request.NoticeMonths,request.NextIncreaseDate,request.Notes},cancellationToken:ct));
        }
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.UniqueViolation){return Results.Conflict(new{message="El número de contrato ya existe."});}
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.ForeignKeyViolation){return Results.BadRequest(new{message="La unidad inmobiliaria no existe."});}
        await audit.WriteAsync("LeaseContract.Created","LeaseContract",id,details:new{ContractNumber=number,request.PropertyUnitId},cancellationToken:ct);
        return Results.Created($"/api/contracts/{id}",new{id,contractNumber=number});
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdateContractRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        var errors=Validate(request.ContractType,request.StartDate,request.EndDate,request.RentAmount,request.PaymentDay,request.Status);
        if(!PaymentTimings.Contains(request.PaymentTiming)) errors.Add("Momento de pago inválido.");
        ValidateExtras(errors,request.AdministrationFee,request.SecurityDeposit,request.NoticeMonths);
        if(errors.Count>0)return ApiValidation.Problem(errors);
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var current=await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("SELECT property_unit_id,status FROM leases.lease_contracts WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(current is null)return Results.NotFound();
        var currentStatus=(string)current.status;
        if(!IsEditable(currentStatus))return Results.Conflict(new{message="Un contrato firmado o finalizado requiere una enmienda; no se sobrescribe desde la edición general."});
        var requestedStatus=Normalize(Statuses,request.Status);
        if(!currentStatus.Equals(requestedStatus,StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(new{message="Cambie el estado mediante la operación de estado, que exige motivo y conserva trazabilidad."});
        if(BlockingStatuses.Contains(currentStatus) && await HasOverlapAsync(connection,(Guid)current.property_unit_id,request.StartDate,request.EndDate,id,ct))
            return Results.Conflict(new{message="La unidad ya tiene otro contrato con fechas superpuestas."});
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE leases.lease_contracts SET contract_type=@ContractType,contract_place=@ContractPlace,signed_date=@SignedDate,start_date=@StartDate,
            end_date=@EndDate,destination_type=@DestinationType,rent_amount=@RentAmount,payment_day=@PaymentDay,
            payment_timing=@PaymentTiming,payment_instructions=@PaymentInstructions,administration_fee=@AdministrationFee,
            security_deposit=@SecurityDeposit,notice_months=@NoticeMonths,next_increase_date=@NextIncreaseDate,notes=@Notes,updated_at=now()
            WHERE id=@Id
            """,new{Id=id,ContractType=Normalize(ContractTypes,request.ContractType),request.ContractPlace,request.SignedDate,request.StartDate,request.EndDate,request.DestinationType,RentAmount=FinanceCalculator.RoundMoney(request.RentAmount),request.PaymentDay,PaymentTiming=Normalize(PaymentTimings,request.PaymentTiming),request.PaymentInstructions,request.AdministrationFee,request.SecurityDeposit,request.NoticeMonths,request.NextIncreaseDate,request.Notes},transaction:tx,cancellationToken:ct));
        await audit.WriteAsync("LeaseContract.Updated","LeaseContract",id,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangeStatusAsync(Guid id, ChangeStatusRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if(!Statuses.Contains(request.Status))return Results.BadRequest(new{message="Estado inválido."});
        if(string.IsNullOrWhiteSpace(request.Reason))return Results.BadRequest(new{message="Debe registrar un motivo."});
        var targetStatus=Normalize(Statuses,request.Status);
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var contract=await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("SELECT property_unit_id,start_date,end_date,status,rent_amount FROM leases.lease_contracts WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(contract is null)return Results.NotFound();
        var currentStatus=(string)contract.status;
        if(currentStatus.Equals(targetStatus,StringComparison.OrdinalIgnoreCase))return Results.Conflict(new{message="El contrato ya se encuentra en ese estado."});
        if(!AllowedTransitions.TryGetValue(currentStatus,out var allowed)||!allowed.Contains(targetStatus))
            return Results.Conflict(new{message=$"La transición de {currentStatus} a {targetStatus} no está permitida."});

        if(BlockingStatuses.Contains(targetStatus))
        {
            if((decimal)contract.rent_amount<=0)return Results.BadRequest(new{message="El canon debe ser mayor que cero antes de firmar o activar."});
            var usable=await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM properties.property_units u JOIN properties.properties p ON p.id=u.property_id WHERE u.id=@Id AND p.status='Active' AND u.status NOT IN ('Archived','Inactive','UnderMaintenance'))",new{Id=(Guid)contract.property_unit_id},tx,cancellationToken:ct));
            if(!usable)return Results.Conflict(new{message="La unidad y el inmueble deben estar disponibles para firmar o activar."});
            var roles=(await connection.QueryAsync<string>(new CommandDefinition("SELECT lp.party_role FROM leases.lease_parties lp JOIN parties.parties p ON p.id=lp.party_id WHERE lp.lease_contract_id=@Id AND p.status='Active'",new{Id=id},tx,cancellationToken:ct))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var hasLessor=roles.Overlaps(new[]{"Landlord","Owner","PropertyManager"});
            var hasLessee=roles.Overlaps(new[]{"Lessee","CoLessee","SolidaryLessee"});
            if(!hasLessor||!hasLessee)return Results.BadRequest(new{message="Antes de firmar o activar, vincule al menos una parte arrendadora/propietaria y una parte arrendataria."});
            if(await HasOverlapAsync(connection,(Guid)contract.property_unit_id,(DateOnly)contract.start_date,(DateOnly)contract.end_date,id,ct))return Results.Conflict(new{message="Existe otro contrato superpuesto."});
        }

        await connection.ExecuteAsync(new CommandDefinition("UPDATE leases.lease_contracts SET status=@Status,updated_at=now() WHERE id=@Id",new{Id=id,Status=targetStatus},tx,cancellationToken:ct));
        if(targetStatus=="Active")
            await connection.ExecuteAsync(new CommandDefinition("UPDATE properties.property_units SET status='Leased',updated_at=now() WHERE id=@UnitId",new{UnitId=(Guid)contract.property_unit_id},tx,cancellationToken:ct));
        if(targetStatus is "Terminated" or "Settled" or "Archived")
        {
            var otherActive=await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM leases.lease_contracts WHERE property_unit_id=@UnitId AND id<>@Id AND status IN ('Signed','Active','ExpiringSoon','TerminationInProgress'))",new{UnitId=(Guid)contract.property_unit_id,Id=id},tx,cancellationToken:ct));
            if(!otherActive)await connection.ExecuteAsync(new CommandDefinition("UPDATE properties.property_units SET status='Available',updated_at=now() WHERE id=@UnitId",new{UnitId=(Guid)contract.property_unit_id},tx,cancellationToken:ct));
        }
        await audit.WriteAsync("LeaseContract.StatusChanged","LeaseContract",id,reason:request.Reason,details:new{PreviousStatus=currentStatus,Status=targetStatus},cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AddPartyAsync(Guid id, AddLeasePartyRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if(!PartyRoles.Contains(request.PartyRole))return Results.BadRequest(new{message="Rol contractual inválido."});
        var linkId=Guid.NewGuid();
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var contractStatus=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT status FROM leases.lease_contracts WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(contractStatus is null)return Results.NotFound();
        if(!IsEditable(contractStatus))return Results.Conflict(new{message="Las partes de un contrato firmado o finalizado se conservan; registre una enmienda."});
        var activeParty=await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM parties.parties WHERE id=@Id AND status='Active')",new{Id=request.PartyId},tx,cancellationToken:ct));
        if(!activeParty)return Results.BadRequest(new{message="Seleccione una persona activa."});
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("INSERT INTO leases.lease_parties(id,lease_contract_id,party_id,party_role,is_primary,notes) VALUES(@Id,@ContractId,@PartyId,@Role,@IsPrimary,@Notes)",new{Id=linkId,ContractId=id,request.PartyId,Role=Normalize(PartyRoles,request.PartyRole),request.IsPrimary,request.Notes},transaction:tx,cancellationToken:ct));
        }
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.UniqueViolation){return Results.Conflict(new{message="La persona ya tiene ese rol en el contrato."});}
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.ForeignKeyViolation){return Results.BadRequest(new{message="El contrato o la persona no existe."});}
        await audit.WriteAsync("LeaseParty.Created","LeaseParty",linkId,details:new{ContractId=id,request.PartyId,request.PartyRole},cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.Created($"/api/contracts/{id}",new{id=linkId});
    }

    private static async Task<IResult> RemovePartyAsync(Guid id, Guid leasePartyId, Database database, AuditService audit, CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var contractStatus=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT status FROM leases.lease_contracts WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(contractStatus is null)return Results.NotFound();
        if(!IsEditable(contractStatus))return Results.Conflict(new{message="Las partes de un contrato firmado o finalizado se conservan; registre una enmienda."});
        var affected=await connection.ExecuteAsync(new CommandDefinition("DELETE FROM leases.lease_parties WHERE id=@PartyLinkId AND lease_contract_id=@ContractId",new{PartyLinkId=leasePartyId,ContractId=id},transaction:tx,cancellationToken:ct));
        if(affected==0)return Results.NotFound();
        await audit.WriteAsync("LeaseParty.Removed","LeaseParty",leasePartyId,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> UpsertCommissionAsync(Guid id, UpsertCommissionRuleRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if(!CommissionTypes.Contains(request.CalculationType))return Results.BadRequest(new{message="Tipo de comisión inválido."});
        var calculationType=Normalize(CommissionTypes,request.CalculationType);
        if(calculationType=="Percentage"&&(request.Percentage is null or <0 or >100))return Results.BadRequest(new{message="Debe indicar un porcentaje entre 0 y 100."});
        if(calculationType=="FixedAmount"&&(request.FixedAmount is null or <0))return Results.BadRequest(new{message="Debe indicar un valor fijo válido."});
        if(request.EffectiveTo is not null&&request.EffectiveTo<request.EffectiveFrom)return Results.BadRequest(new{message="La vigencia final no puede ser anterior a la inicial."});
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var contractStatus=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT status FROM leases.lease_contracts WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(contractStatus is null)return Results.NotFound();
        if(contractStatus is "Terminated" or "Settled" or "Archived")return Results.Conflict(new{message="El contrato finalizado no admite nuevas reglas económicas."});
        var lastStart=await connection.ExecuteScalarAsync<DateOnly?>(new CommandDefinition("SELECT max(effective_from) FROM leases.commission_rules WHERE lease_contract_id=@Id",new{Id=id},tx,cancellationToken:ct));
        if(lastStart is not null && request.EffectiveFrom<=lastStart)return Results.Conflict(new{message="La nueva vigencia debe ser posterior a la última registrada; se conserva el historial."});
        await connection.ExecuteAsync(new CommandDefinition("UPDATE leases.commission_rules SET effective_to=@End WHERE lease_contract_id=@Id AND (effective_to IS NULL OR effective_to>=@Start)",new{Id=id,End=request.EffectiveFrom.AddDays(-1),Start=request.EffectiveFrom},tx,cancellationToken:ct));
        var ruleId=Guid.NewGuid();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO leases.commission_rules(id,lease_contract_id,calculation_type,percentage,fixed_amount,calculation_base,effective_from,effective_to,notes)
            VALUES(@RuleId,@Id,@CalculationType,@Percentage,@FixedAmount,@Base,@EffectiveFrom,@EffectiveTo,@Notes)
            """,new{RuleId=ruleId,Id=id,CalculationType=calculationType,request.Percentage,request.FixedAmount,Base=request.CalculationBase??"Rent",request.EffectiveFrom,request.EffectiveTo,request.Notes},tx,cancellationToken:ct));
        await audit.WriteAsync("CommissionRule.Upserted","LeaseContract",id,details:request,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.Ok(new{id=ruleId});
    }

    private static async Task<IResult> UpsertLateInterestAsync(Guid id, UpsertLateInterestRuleRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if(request.GraceDays<0)return Results.BadRequest(new{message="Los días de gracia no pueden ser negativos."});
        if(request.AnnualRate is <0)return Results.BadRequest(new{message="La tasa no puede ser negativa."});
        if(request.EffectiveTo is not null&&request.EffectiveTo<request.EffectiveFrom)return Results.BadRequest(new{message="La vigencia final no puede ser anterior a la inicial."});
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var contractStatus=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT status FROM leases.lease_contracts WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(contractStatus is null)return Results.NotFound();
        if(contractStatus is "Terminated" or "Settled" or "Archived")return Results.Conflict(new{message="El contrato finalizado no admite nuevas reglas económicas."});
        var lastStart=await connection.ExecuteScalarAsync<DateOnly?>(new CommandDefinition("SELECT max(effective_from) FROM leases.late_interest_rules WHERE lease_contract_id=@Id",new{Id=id},tx,cancellationToken:ct));
        if(lastStart is not null && request.EffectiveFrom<=lastStart)return Results.Conflict(new{message="La nueva vigencia debe ser posterior a la última registrada; se conserva el historial."});
        await connection.ExecuteAsync(new CommandDefinition("UPDATE leases.late_interest_rules SET effective_to=@End WHERE lease_contract_id=@Id AND (effective_to IS NULL OR effective_to>=@Start)",new{Id=id,End=request.EffectiveFrom.AddDays(-1),Start=request.EffectiveFrom},tx,cancellationToken:ct));
        var ruleId=Guid.NewGuid();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO leases.late_interest_rules(id,lease_contract_id,formula_type,annual_rate,grace_days,effective_from,effective_to,source_notes,requires_manual_confirmation)
            VALUES(@RuleId,@Id,@FormulaType,@AnnualRate,@GraceDays,@EffectiveFrom,@EffectiveTo,@SourceNotes,@RequiresManualConfirmation)
            """,new{RuleId=ruleId,Id=id,FormulaType=request.FormulaType??"ManualRate",request.AnnualRate,request.GraceDays,request.EffectiveFrom,request.EffectiveTo,request.SourceNotes,request.RequiresManualConfirmation},tx,cancellationToken:ct));
        await audit.WriteAsync("LateInterestRule.Upserted","LeaseContract",id,details:request,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.Ok(new{id=ruleId});
    }

    private static async Task<IResult> AddPenaltyAsync(Guid id, AddPenaltyRuleRequest request, Database database, AuditService audit, CancellationToken ct)
    {
        if(request.Value<0)return Results.BadRequest(new{message="El valor no puede ser negativo."});
        if(!PenaltyCalculationTypes.Contains(request.CalculationType))return Results.BadRequest(new{message="Tipo de cálculo de penalización inválido."});
        if(string.IsNullOrWhiteSpace(request.PenaltyType))return Results.BadRequest(new{message="Debe indicar el tipo de penalización."});
        var ruleId=Guid.NewGuid();
        await using var connection=await database.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("INSERT INTO leases.penalty_rules(id,lease_contract_id,penalty_type,calculation_type,value,application_condition,requires_manual_confirmation) VALUES(@RuleId,@Id,@PenaltyType,@CalculationType,@Value,@ApplicationCondition,@RequiresManualConfirmation)",new{RuleId=ruleId,Id=id,PenaltyType=request.PenaltyType.Trim(),CalculationType=Normalize(PenaltyCalculationTypes,request.CalculationType),request.Value,request.ApplicationCondition,request.RequiresManualConfirmation},cancellationToken:ct));
        await audit.WriteAsync("PenaltyRule.Created","PenaltyRule",ruleId,details:new{ContractId=id},cancellationToken:ct);
        return Results.Ok(new{id=ruleId});
    }

    private static async Task<IResult> RemovePenaltyAsync(Guid id, Guid penaltyId, Database database, AuditService audit, CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var affected=await connection.ExecuteAsync(new CommandDefinition("DELETE FROM leases.penalty_rules WHERE id=@PenaltyId AND lease_contract_id=@ContractId",new{PenaltyId=penaltyId,ContractId=id},cancellationToken:ct));
        if(affected==0)return Results.NotFound();
        await audit.WriteAsync("PenaltyRule.Removed","PenaltyRule",penaltyId,cancellationToken:ct);
        return Results.NoContent();
    }

    private static bool IsEditable(string status) => status is "Draft" or "UnderReview" or "PendingSignatures";

    private static void ValidateExtras(List<string?> errors,decimal? administrationFee,decimal? securityDeposit,int? noticeMonths)
    {
        if(administrationFee is <0 || securityDeposit is <0 || noticeMonths is <0)errors.Add("Administración, depósito y preaviso no pueden ser negativos.");
        if(administrationFee>FinanceCalculator.MaximumAmount || securityDeposit>FinanceCalculator.MaximumAmount)errors.Add("El valor supera el límite monetario permitido.");
    }

    private static List<string?> Validate(string contractType,DateOnly start,DateOnly end,decimal rent,int paymentDay,string status)
    {
        var errors=new List<string?>();
        if(!ContractTypes.Contains(contractType))errors.Add("Tipo de contrato inválido.");
        if(end<=start)errors.Add("La fecha final debe ser posterior a la inicial.");
        if(rent<0 || rent>FinanceCalculator.MaximumAmount)errors.Add("El canon no puede ser negativo.");
        if(paymentDay is <1 or >31)errors.Add("El día de pago debe estar entre 1 y 31.");
        if(!Statuses.Contains(status))errors.Add("Estado inválido.");
        return errors;
    }

    private static async Task<string> NextNumberAsync(NpgsqlConnection connection,int year,CancellationToken ct)
    {
        var sequence=await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO leases.contract_number_sequences(year,last_value) VALUES(@Year,1)
            ON CONFLICT(year) DO UPDATE SET last_value=leases.contract_number_sequences.last_value+1
            RETURNING last_value
            """,new{Year=year},cancellationToken:ct));
        return ContractNumberGenerator.Format(year,sequence);
    }

    private static Task<bool> HasOverlapAsync(NpgsqlConnection connection,Guid unitId,DateOnly start,DateOnly end,Guid? excluded,CancellationToken ct)
        => connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS(
              SELECT 1 FROM leases.lease_contracts
              WHERE property_unit_id=@UnitId AND id<>COALESCE(@Excluded,'00000000-0000-0000-0000-000000000000'::uuid)
                AND status IN ('Signed','Active','ExpiringSoon','TerminationInProgress')
                AND daterange(start_date,end_date,'[]') && daterange(@StartDate,@EndDate,'[]'))
            """,new{UnitId=unitId,StartDate=start,EndDate=end,Excluded=excluded},cancellationToken:ct));

    private static string Normalize(HashSet<string> values,string value)=>values.First(x=>x.Equals(value,StringComparison.OrdinalIgnoreCase));
}
