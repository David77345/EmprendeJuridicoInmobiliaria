using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;
using Emprendemos.Services;
using Npgsql;

namespace Emprendemos.Features;

public static class DocumentEndpoints
{
    private static readonly HashSet<string> Confidentialities = new(StringComparer.OrdinalIgnoreCase) { "Internal","Confidential","Restricted" };
    private static readonly HashSet<string> VersionStatuses = new(StringComparer.OrdinalIgnoreCase) { "Draft","Reviewed","Signed","Superseded","Archived" };

    public static IEndpointRouteBuilder MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var group=app.MapGroup("/api/documents").RequireAuthorization();
        group.MapGet("/",ListAsync);
        group.MapGet("/{id:guid}",GetAsync);
        group.MapPost("/upload",UploadAsync).DisableAntiforgery();
        group.MapGet("/versions/{versionId:guid}/download",DownloadAsync);
        group.MapPost("/{id:guid}/archive",ArchiveAsync);
        return app;
    }

    private static async Task<IResult> ListAsync(string? entityType,Guid? entityId,string? search,Database database,CancellationToken ct)
    {
        const string sql="""
            SELECT d.id,d.title,d.document_type,d.confidentiality,d.status,count(v.id)::int version_count,d.created_at
            FROM documents.documents d
            LEFT JOIN documents.document_versions v ON v.document_id=d.id
            WHERE (@EntityId IS NULL OR EXISTS(SELECT 1 FROM documents.document_links l WHERE l.document_id=d.id AND l.entity_type=@EntityType AND l.entity_id=@EntityId))
              AND (@Search IS NULL OR d.title ILIKE '%'||@Search||'%' OR d.document_type ILIKE '%'||@Search||'%')
            GROUP BY d.id ORDER BY d.created_at DESC LIMIT 300
            """;
        await using var connection=await database.OpenConnectionAsync(ct);
        return Results.Ok(await connection.QueryAsync<DocumentListItem>(new CommandDefinition(sql,new{EntityType=entityType,EntityId=entityId,Search=string.IsNullOrWhiteSpace(search)?null:search.Trim()},cancellationToken:ct)));
    }

    private static async Task<IResult> GetAsync(Guid id,Database database,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var doc=await connection.QuerySingleOrDefaultAsync<DocumentListItem>(new CommandDefinition("""
            SELECT d.id,d.title,d.document_type,d.confidentiality,d.status,count(v.id)::int version_count,d.created_at
            FROM documents.documents d LEFT JOIN documents.document_versions v ON v.document_id=d.id WHERE d.id=@Id GROUP BY d.id
            """,new{Id=id},cancellationToken:ct));
        if(doc is null)return Results.NotFound();
        var versions=await connection.QueryAsync<DocumentVersionItem>(new CommandDefinition("""
            SELECT id,document_id,version_number,original_file_name,stored_file_name,storage_path,extension,mime_type,size_bytes,
                   sha256_hash,version_status,observations,created_at
            FROM documents.document_versions WHERE document_id=@Id ORDER BY version_number DESC
            """,new{Id=id},cancellationToken:ct));
        var links=await connection.QueryAsync<dynamic>(new CommandDefinition("SELECT id,entity_type,entity_id,created_at FROM documents.document_links WHERE document_id=@Id",new{Id=id},cancellationToken:ct));
        return Results.Ok(new{document=doc,versions,links});
    }

    private static async Task<IResult> UploadAsync(HttpRequest request,FileStorageService storage,Database database,CurrentUser currentUser,AuditService audit,CancellationToken ct)
    {
        if(!request.HasFormContentType)return Results.BadRequest(new{message="Se esperaba multipart/form-data."});
        var form=await request.ReadFormAsync(ct);
        var file=form.Files.GetFile("file");
        if(file is null)return Results.BadRequest(new{message="Debe seleccionar un archivo."});
        var title=form["title"].ToString().Trim();
        var documentType=form["documentType"].ToString().Trim();
        var confidentiality=form["confidentiality"].ToString();
        var versionStatus=form["versionStatus"].ToString();
        var observations=NullIfEmpty(form["observations"].ToString());
        var entityType=NullIfEmpty(form["entityType"].ToString());
        var rawEntityId=NullIfEmpty(form["entityId"].ToString());
        var rawDocumentId=NullIfEmpty(form["documentId"].ToString());
        var titleError=ApiValidation.Required(title,"Título",300)??ApiValidation.Required(documentType,"Tipo documental",80);
        if(titleError is not null)return Results.BadRequest(new{message=titleError});
        if(Path.GetFileName(file.FileName).Length>500)return Results.BadRequest(new{message="El nombre del archivo es demasiado largo."});
        Guid? entityId=null;
        Guid? existingDocumentId=null;
        if(rawDocumentId is not null)
        {
            if(!Guid.TryParse(rawDocumentId,out var parsed)||parsed==Guid.Empty)return Results.BadRequest(new{message="El ID del documento no es válido."});
            existingDocumentId=parsed;
        }
        var targets=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Party"]="parties.parties",["Property"]="properties.properties",["PropertyUnit"]="properties.property_units",
            ["LeaseContract"]="leases.lease_contracts",["HandoverInspection"]="leases.handover_inspections",
            ["Charge"]="finance.charges",["Payment"]="finance.payments",["MaintenanceRecord"]="maintenance.maintenance_records"
        };
        if(entityType is not null || rawEntityId is not null)
        {
            if(entityType is null || !targets.ContainsKey(entityType) || !Guid.TryParse(rawEntityId,out var parsed)||parsed==Guid.Empty)
                return Results.BadRequest(new{message="Seleccione un tipo de vínculo válido e indique el UUID del expediente."});
            entityType=targets.Keys.First(x=>x.Equals(entityType,StringComparison.OrdinalIgnoreCase));
            entityId=parsed;
        }
        confidentiality=string.IsNullOrWhiteSpace(confidentiality)?"Confidential":confidentiality;
        versionStatus=string.IsNullOrWhiteSpace(versionStatus)?"Draft":versionStatus;
        if(!Confidentialities.Contains(confidentiality)||!VersionStatuses.Contains(versionStatus))return Results.BadRequest(new{message="Confidencialidad o estado de versión inválido."});
        confidentiality=Confidentialities.First(x=>x.Equals(confidentiality,StringComparison.OrdinalIgnoreCase));
        versionStatus=VersionStatuses.First(x=>x.Equals(versionStatus,StringComparison.OrdinalIgnoreCase));
        var documentId=existingDocumentId??Guid.NewGuid();
        var versionId=Guid.NewGuid();
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        StoredFile? storedFile=null;
        try
        {
            if(entityId is not null)
            {
                // The table is selected only from the fixed domain allowlist above.
                var exists=await connection.ExecuteScalarAsync<bool>(new CommandDefinition($"SELECT EXISTS(SELECT 1 FROM {targets[entityType!]} WHERE id=@Id)",new{Id=entityId},tx,cancellationToken:ct));
                if(!exists)return Results.BadRequest(new{message="El expediente que desea vincular no existe."});
            }
            if(existingDocumentId is not null)
            {
                var status=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT status FROM documents.documents WHERE id=@Id FOR UPDATE",new{Id=documentId},tx,cancellationToken:ct));
                if(status is null)return Results.NotFound();
                if(status=="Archived")return Results.Conflict(new{message="Un documento archivado no admite nuevas versiones."});
            }
            var stored=await storage.StoreAsync(file,ct);
            if(stored.File is null)return Results.BadRequest(new{message=stored.Error});
            storedFile=stored.File;
            if(existingDocumentId is null)
                await connection.ExecuteAsync(new CommandDefinition("INSERT INTO documents.documents(id,title,document_type,confidentiality) VALUES(@Id,@Title,@DocumentType,@Confidentiality)",new{Id=documentId,Title=title,DocumentType=documentType,Confidentiality=confidentiality},tx,cancellationToken:ct));
            else
                await connection.ExecuteAsync(new CommandDefinition("UPDATE documents.documents SET title=@Title,document_type=@DocumentType,confidentiality=@Confidentiality,updated_at=now() WHERE id=@Id",new{Id=documentId,Title=title,DocumentType=documentType,Confidentiality=confidentiality},tx,cancellationToken:ct));
            var nextVersion=await connection.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COALESCE(max(version_number),0)+1 FROM documents.document_versions WHERE document_id=@Id",new{Id=documentId},tx,cancellationToken:ct));
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO documents.document_versions
                (id,document_id,version_number,original_file_name,stored_file_name,storage_path,extension,mime_type,size_bytes,sha256_hash,version_status,observations,created_by_user_account_id)
                VALUES(@Id,@DocumentId,@VersionNumber,@OriginalFileName,@StoredFileName,@StoragePath,@Extension,@MimeType,@SizeBytes,@Sha256Hash,@VersionStatus,@Observations,@CreatedBy)
                """,new{Id=versionId,DocumentId=documentId,VersionNumber=nextVersion,OriginalFileName=Path.GetFileName(file.FileName),storedFile.StoredFileName,storedFile.StoragePath,storedFile.Extension,storedFile.MimeType,storedFile.SizeBytes,storedFile.Sha256Hash,VersionStatus=versionStatus,Observations=observations,CreatedBy=currentUser.UserId},tx,cancellationToken:ct));
            if(entityType is not null&&entityId is not null)
                await connection.ExecuteAsync(new CommandDefinition("INSERT INTO documents.document_links(id,document_id,entity_type,entity_id) VALUES(@Id,@DocumentId,@EntityType,@EntityId) ON CONFLICT(document_id,entity_type,entity_id) DO NOTHING",new{Id=Guid.NewGuid(),DocumentId=documentId,EntityType=entityType,EntityId=entityId},tx,cancellationToken:ct));
            await connection.ExecuteAsync(new CommandDefinition("INSERT INTO documents.document_access_logs(id,document_version_id,user_account_id,action,ip_address) VALUES(@Id,@VersionId,@UserId,'Upload',@Ip)",new{Id=Guid.NewGuid(),VersionId=versionId,UserId=currentUser.UserId,Ip=currentUser.IpAddress},tx,cancellationToken:ct));
            await audit.WriteAsync("DocumentVersion.Uploaded","DocumentVersion",versionId,details:new{DocumentId=documentId,File=file.FileName,storedFile.Sha256Hash},cancellationToken:ct,transaction:tx);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/documents/{documentId}",new{documentId,versionId,versionNumber=nextVersion});
        }
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.UniqueViolation)
        {
            if(storedFile is not null)System.IO.File.Delete(storage.ResolvePath(storedFile.StoragePath));
            return Results.Conflict(new{message="Este mismo archivo ya existe como versión del documento."});
        }
        catch
        {
            if(storedFile is not null)System.IO.File.Delete(storage.ResolvePath(storedFile.StoragePath));
            throw;
        }
    }

    private static async Task<IResult> DownloadAsync(Guid versionId,Database database,FileStorageService storage,CurrentUser currentUser,AuditService audit,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var version=await connection.QuerySingleOrDefaultAsync<DocumentVersionItem>(new CommandDefinition("""
            SELECT id,document_id,version_number,original_file_name,stored_file_name,storage_path,extension,mime_type,size_bytes,
                   sha256_hash,version_status,observations,created_at FROM documents.document_versions WHERE id=@Id
            """,new{Id=versionId},cancellationToken:ct));
        if(version is null)return Results.NotFound();
        var path=storage.ResolvePath(version.StoragePath);
        if(!System.IO.File.Exists(path))return Results.Problem("El archivo físico no está disponible. Restaure el respaldo documental.",statusCode:500);
        await connection.ExecuteAsync(new CommandDefinition("INSERT INTO documents.document_access_logs(id,document_version_id,user_account_id,action,ip_address) VALUES(@Id,@VersionId,@UserId,'Download',@Ip)",new{Id=Guid.NewGuid(),VersionId=versionId,UserId=currentUser.UserId,Ip=currentUser.IpAddress},cancellationToken:ct));
        await audit.WriteAsync("DocumentVersion.Downloaded","DocumentVersion",versionId,cancellationToken:ct);
        return Results.File(path,version.MimeType,version.OriginalFileName,enableRangeProcessing:true);
    }

    private static async Task<IResult> ArchiveAsync(Guid id,ArchiveRequest request,Database database,AuditService audit,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.Reason))return Results.BadRequest(new{message="Debe indicar el motivo."});
        await using var connection=await database.OpenConnectionAsync(ct);
        var affected=await connection.ExecuteAsync(new CommandDefinition("UPDATE documents.documents SET status='Archived',updated_at=now() WHERE id=@Id AND status<>'Archived'",new{Id=id},cancellationToken:ct));
        if(affected==0)return Results.NotFound();
        await audit.WriteAsync("Document.Archived","Document",id,reason:request.Reason,cancellationToken:ct);
        return Results.NoContent();
    }

    private static string? NullIfEmpty(string value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
}
