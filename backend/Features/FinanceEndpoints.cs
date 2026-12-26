using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;

namespace Emprendemos.Features;

public static class FinanceEndpoints
{
    private static readonly HashSet<string> ChargeConcepts = new(StringComparer.OrdinalIgnoreCase)
    { "Rent","AdministrationFee","UtilityService","Commission","Stationery","Tax","LateInterest","Penalty","Repair","Other" };

    public static IEndpointRouteBuilder MapFinanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group=app.MapGroup("/api/finance").RequireAuthorization();
        group.MapGet("/charges",ListChargesAsync);
        group.MapPost("/charges",CreateChargeAsync);
        group.MapPost("/charges/{id:guid}/reverse",ReverseChargeAsync);
        group.MapGet("/payments",ListPaymentsAsync);
        group.MapPost("/payments",CreatePaymentAsync);
        group.MapPost("/payments/{id:guid}/allocate",AllocateAsync);
        group.MapPost("/payments/{id:guid}/reverse",ReversePaymentAsync);
        group.MapGet("/statements/{contractId:guid}",StatementAsync);
        return app;
    }

    private const string ChargeSelect="""
        SELECT c.id,c.lease_contract_id,lc.contract_number,c.concept,c.description,c.amount,
               COALESCE(a.allocated_amount,0) allocated_amount,
               CASE WHEN c.status IN ('Reversed','Archived') THEN 0 ELSE GREATEST(0,c.amount-COALESCE(a.allocated_amount,0)) END outstanding_balance,
               c.due_date,c.period_start,c.period_end,
               CASE WHEN c.status IN ('Reversed','Archived') THEN c.status
                    WHEN c.amount-COALESCE(a.allocated_amount,0)<=0 THEN 'Paid'
                    WHEN COALESCE(a.allocated_amount,0)>0 THEN 'PartiallyPaid'
                    WHEN c.due_date<current_date THEN 'Overdue' ELSE 'Posted' END status,
               c.created_at
        FROM finance.charges c
        JOIN leases.lease_contracts lc ON lc.id=c.lease_contract_id
        LEFT JOIN (SELECT charge_id,sum(amount) allocated_amount FROM finance.payment_allocations WHERE reversed_at IS NULL GROUP BY charge_id) a ON a.charge_id=c.id
        """;

    private const string PaymentSelect="""
        SELECT p.id,p.lease_contract_id,lc.contract_number,p.amount,
               COALESCE(a.allocated_amount,0) allocated_amount,
               CASE WHEN p.status IN ('Reversed','Refunded') THEN 0 ELSE GREATEST(0,p.amount-COALESCE(a.allocated_amount,0)) END available_amount,
               p.payment_date,p.reference,p.payment_method,
               CASE WHEN p.status IN ('Reversed','Refunded') THEN p.status
                    WHEN p.amount-COALESCE(a.allocated_amount,0)<=0 THEN 'FullyAllocated'
                    WHEN COALESCE(a.allocated_amount,0)>0 THEN 'PartiallyAllocated'
                    WHEN p.lease_contract_id IS NULL THEN 'PendingIdentification' ELSE 'Confirmed' END status,
               p.observations,p.created_at
        FROM finance.payments p
        LEFT JOIN leases.lease_contracts lc ON lc.id=p.lease_contract_id
        LEFT JOIN (SELECT payment_id,sum(amount) allocated_amount FROM finance.payment_allocations WHERE reversed_at IS NULL GROUP BY payment_id) a ON a.payment_id=p.id
        """;

    private static async Task<IResult> ListChargesAsync(Guid? contractId,string? status,Database database,CancellationToken ct)
    {
        var sql="SELECT * FROM ("+ChargeSelect+") balances WHERE (@ContractId::uuid IS NULL OR lease_contract_id=@ContractId) AND (@Status::text IS NULL OR status=@Status) ORDER BY due_date,created_at";
        await using var connection=await database.OpenConnectionAsync(ct);
        return Results.Ok(await connection.QueryAsync<ChargeItem>(new CommandDefinition(sql,new{ContractId=contractId,Status=string.IsNullOrWhiteSpace(status)?null:status},cancellationToken:ct)));
    }

    private static async Task<IResult> CreateChargeAsync(CreateChargeRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(!ChargeConcepts.Contains(request.Concept))return Results.BadRequest(new{message="Concepto inválido."});
        if(!FinanceCalculator.IsValidAmount(request.Amount))return Results.BadRequest(new{message="El valor debe ser al menos 0,01 y estar dentro del límite permitido."});
        var descriptionError=ApiValidation.Required(request.Description,"Descripción",500);
        if(descriptionError is not null)return Results.BadRequest(new{message=descriptionError});
        if(request.PeriodEnd is not null&&request.PeriodStart is not null&&request.PeriodEnd<request.PeriodStart)return Results.BadRequest(new{message="El periodo final no puede ser anterior al inicial."});
        var id=Guid.NewGuid();
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO finance.charges(id,lease_contract_id,concept,description,amount,due_date,period_start,period_end,status)
                VALUES(@Id,@LeaseContractId,@Concept,@Description,@Amount,@DueDate,@PeriodStart,@PeriodEnd,'Posted')
                """,new{Id=id,request.LeaseContractId,Concept=ChargeConcepts.First(x=>x.Equals(request.Concept,StringComparison.OrdinalIgnoreCase)),Description=request.Description.Trim(),Amount=FinanceCalculator.RoundMoney(request.Amount),request.DueDate,request.PeriodStart,request.PeriodEnd},tx,cancellationToken:ct));
        }
        catch(Npgsql.PostgresException ex) when(ex.SqlState==Npgsql.PostgresErrorCodes.ForeignKeyViolation){return Results.BadRequest(new{message="El contrato no existe."});}
        await audit.WriteAsync("Charge.Created","Charge",id,details:new{request.LeaseContractId,request.Concept,request.Amount},cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.Created($"/api/finance/charges/{id}",new{id});
    }

    private static async Task<IResult> ReverseChargeAsync(Guid id,ReverseRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.Reason))return Results.BadRequest(new{message="Debe indicar un motivo."});
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var status=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT status FROM finance.charges WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(status is null)return Results.NotFound();
        if(!FinanceCalculator.IsOpenCharge(status))return Results.Conflict(new{message="El cargo ya está reversado o archivado."});
        var allocated=await connection.ExecuteScalarAsync<decimal?>(new CommandDefinition("SELECT sum(amount) FROM finance.payment_allocations WHERE charge_id=@Id AND reversed_at IS NULL",new{Id=id},tx,cancellationToken:ct))??0m;
        if(allocated>0)return Results.Conflict(new{message="No se puede reversar un cargo con pagos aplicados. Primero revierta las aplicaciones o el pago."});
        var affected=await connection.ExecuteAsync(new CommandDefinition("UPDATE finance.charges SET status='Reversed',reversed_at=now(),reversal_reason=@Reason WHERE id=@Id AND status NOT IN ('Reversed','Archived')",new{Id=id,Reason=request.Reason.Trim()},tx,cancellationToken:ct));
        if(affected==0)return Results.NotFound();
        await audit.WriteAsync("Charge.Reversed","Charge",id,reason:request.Reason,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListPaymentsAsync(Guid? contractId,Database database,CancellationToken ct)
    {
        var sql=PaymentSelect+" WHERE (@ContractId::uuid IS NULL OR p.lease_contract_id=@ContractId) ORDER BY p.payment_date DESC,p.created_at DESC";
        await using var connection=await database.OpenConnectionAsync(ct);
        return Results.Ok(await connection.QueryAsync<PaymentItem>(new CommandDefinition(sql,new{ContractId=contractId},cancellationToken:ct)));
    }

    private static async Task<IResult> CreatePaymentAsync(CreatePaymentRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(!FinanceCalculator.IsValidAmount(request.Amount))return Results.BadRequest(new{message="El valor debe ser al menos 0,01 y estar dentro del límite permitido."});
        if(request.Reference?.Length>200)return Results.BadRequest(new{message="La referencia admite hasta 200 caracteres."});
        if(request.PaymentMethod is not (null or "BankTransfer" or "Cash" or "Other"))return Results.BadRequest(new{message="Método de pago inválido."});
        var id=Guid.NewGuid();
        var status=request.LeaseContractId is null?"PendingIdentification":"Confirmed";
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO finance.payments(id,lease_contract_id,amount,payment_date,reference,payment_method,status,observations)
                VALUES(@Id,@LeaseContractId,@Amount,@PaymentDate,@Reference,@PaymentMethod,@Status,@Observations)
                """,new{Id=id,request.LeaseContractId,Amount=FinanceCalculator.RoundMoney(request.Amount),request.PaymentDate,request.Reference,PaymentMethod=request.PaymentMethod??"BankTransfer",Status=status,request.Observations},tx,cancellationToken:ct));
        }
        catch(Npgsql.PostgresException ex) when(ex.SqlState==Npgsql.PostgresErrorCodes.ForeignKeyViolation){return Results.BadRequest(new{message="El contrato no existe."});}
        await audit.WriteAsync("Payment.Created","Payment",id,details:new{request.LeaseContractId,request.Amount,request.Reference},cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.Created($"/api/finance/payments/{id}",new{id});
    }

    private static async Task<IResult> AllocateAsync(Guid id,AllocatePaymentRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(!FinanceCalculator.IsValidAmount(request.Amount))return Results.BadRequest(new{message="El valor debe ser al menos 0,01 y estar dentro del límite permitido."});
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var payment=await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("SELECT id,lease_contract_id,amount,status FROM finance.payments WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(payment is null)return Results.NotFound();
        if((string)payment.status is "Reversed" or "Refunded")return Results.Conflict(new{message="El pago no admite aplicaciones."});
        var charge=await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("SELECT id,lease_contract_id,amount,due_date,status FROM finance.charges WHERE id=@Id FOR UPDATE",new{Id=request.ChargeId},tx,cancellationToken:ct));
        if(charge is null)return Results.BadRequest(new{message="El cargo no existe."});
        if((string)charge.status is "Reversed" or "Archived")return Results.Conflict(new{message="El cargo no admite aplicaciones."});
        if(payment.lease_contract_id is not null&&(Guid)payment.lease_contract_id!=(Guid)charge.lease_contract_id)return Results.BadRequest(new{message="El pago y el cargo pertenecen a contratos distintos."});
        var paymentAllocated=await connection.ExecuteScalarAsync<decimal>(new CommandDefinition("SELECT COALESCE(sum(amount),0) FROM finance.payment_allocations WHERE payment_id=@Id AND reversed_at IS NULL",new{Id=id},tx,cancellationToken:ct));
        var chargeAllocated=await connection.ExecuteScalarAsync<decimal>(new CommandDefinition("SELECT COALESCE(sum(amount),0) FROM finance.payment_allocations WHERE charge_id=@Id AND reversed_at IS NULL",new{Id=request.ChargeId},tx,cancellationToken:ct));
        var available=FinanceCalculator.Available((decimal)payment.amount,paymentAllocated);
        var outstanding=FinanceCalculator.Outstanding((decimal)charge.amount,chargeAllocated);
        var amount=FinanceCalculator.RoundMoney(request.Amount);
        if(amount>available)return Results.Conflict(new{message=$"El pago solo tiene {available:N2} disponible."});
        if(amount>outstanding)return Results.Conflict(new{message=$"El cargo solo tiene {outstanding:N2} pendiente."});
        var allocationId=Guid.NewGuid();
        await connection.ExecuteAsync(new CommandDefinition("INSERT INTO finance.payment_allocations(id,payment_id,charge_id,amount) VALUES(@Id,@PaymentId,@ChargeId,@Amount)",new{Id=allocationId,PaymentId=id,request.ChargeId,Amount=amount},tx,cancellationToken:ct));
        var newPaymentAllocated=paymentAllocated+amount;
        var newChargeAllocated=chargeAllocated+amount;
        await connection.ExecuteAsync(new CommandDefinition("UPDATE finance.payments SET lease_contract_id=COALESCE(lease_contract_id,@ContractId),status=@Status WHERE id=@Id",new{Id=id,ContractId=(Guid)charge.lease_contract_id,Status=FinanceCalculator.PaymentStatus((decimal)payment.amount,newPaymentAllocated)},tx,cancellationToken:ct));
        await connection.ExecuteAsync(new CommandDefinition("UPDATE finance.charges SET status=@Status WHERE id=@Id",new{Id=request.ChargeId,Status=FinanceCalculator.ChargeStatus((decimal)charge.amount,newChargeAllocated,(DateOnly)charge.due_date,DateOnly.FromDateTime(DateTime.Today))},tx,cancellationToken:ct));
        await audit.WriteAsync("Payment.Allocated","PaymentAllocation",allocationId,details:new{PaymentId=id,request.ChargeId,Amount=amount},cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.Ok(new{id=allocationId});
    }

    private static async Task<IResult> ReversePaymentAsync(Guid id,ReverseRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.Reason))return Results.BadRequest(new{message="Debe indicar un motivo."});
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var payment=await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("SELECT id,status FROM finance.payments WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
        if(payment is null)return Results.NotFound();
        if(!FinanceCalculator.IsAvailablePayment((string)payment.status))return Results.Conflict(new{message="El pago ya está reversado."});
        var chargeIds=(await connection.QueryAsync<Guid>(new CommandDefinition("SELECT DISTINCT charge_id FROM finance.payment_allocations WHERE payment_id=@Id AND reversed_at IS NULL",new{Id=id},tx,cancellationToken:ct))).ToArray();
        // All operations take the payment lock first, then charge locks in a stable order.
        await connection.QueryAsync<Guid>(new CommandDefinition("SELECT id FROM finance.charges WHERE id=ANY(@Ids) ORDER BY id FOR UPDATE",new{Ids=chargeIds},tx,cancellationToken:ct));
        await connection.ExecuteAsync(new CommandDefinition("UPDATE finance.payment_allocations SET reversed_at=now(),reversal_reason=@Reason WHERE payment_id=@Id AND reversed_at IS NULL; UPDATE finance.payments SET status='Reversed',reversed_at=now(),reversal_reason=@Reason WHERE id=@Id",new{Id=id,Reason=request.Reason.Trim()},tx,cancellationToken:ct));
        foreach(var chargeId in chargeIds)
        {
            var data=await connection.QuerySingleAsync<dynamic>(new CommandDefinition("SELECT c.amount,c.due_date,COALESCE(sum(a.amount) FILTER (WHERE a.reversed_at IS NULL),0) allocated FROM finance.charges c LEFT JOIN finance.payment_allocations a ON a.charge_id=c.id WHERE c.id=@Id GROUP BY c.id",new{Id=chargeId},tx,cancellationToken:ct));
            var status=FinanceCalculator.ChargeStatus((decimal)data.amount,(decimal)data.allocated,(DateOnly)data.due_date,DateOnly.FromDateTime(DateTime.Today));
            await connection.ExecuteAsync(new CommandDefinition("UPDATE finance.charges SET status=@Status WHERE id=@Id AND status<>'Reversed'",new{Id=chargeId,Status=status},tx,cancellationToken:ct));
        }
        await audit.WriteAsync("Payment.Reversed","Payment",id,reason:request.Reason,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> StatementAsync(Guid contractId,Database database,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead,ct);
        var contractNumber=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT contract_number FROM leases.lease_contracts WHERE id=@Id",new{Id=contractId},tx,cancellationToken:ct));
        if(contractNumber is null)return Results.NotFound();
        var charges=(await connection.QueryAsync<ChargeItem>(new CommandDefinition(ChargeSelect+" WHERE c.lease_contract_id=@Id ORDER BY c.due_date",new{Id=contractId},tx,cancellationToken:ct))).AsList();
        var payments=(await connection.QueryAsync<PaymentItem>(new CommandDefinition(PaymentSelect+" WHERE p.lease_contract_id=@Id ORDER BY p.payment_date DESC",new{Id=contractId},tx,cancellationToken:ct))).AsList();
        var totalCharges=charges.Where(x=>FinanceCalculator.IsOpenCharge(x.Status)).Sum(x=>x.Amount);
        var totalPayments=payments.Where(x=>FinanceCalculator.IsAvailablePayment(x.Status)).Sum(x=>x.Amount);
        var totalAllocated=payments.Where(x=>FinanceCalculator.IsAvailablePayment(x.Status)).Sum(x=>x.AllocatedAmount);
        var outstanding=charges.Sum(x=>x.OutstandingBalance);
        var credit=Math.Max(0,totalPayments-totalAllocated);
        return Results.Ok(new StatementSummary(contractId,contractNumber,totalCharges,totalPayments,totalAllocated,outstanding,credit,charges,payments));
    }
}
