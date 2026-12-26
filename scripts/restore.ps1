. "$PSScriptRoot\common.ps1"
Assert-Docker
if (-not (Test-Path '.env')) { throw 'No existe .env.' }
$backup=Read-Host 'Ruta completa o relativa del archivo .esjbkp'
if (-not (Test-Path -LiteralPath $backup)) { throw 'El archivo no existe.' }
$backup=(Resolve-Path -LiteralPath $backup).Path
$values=Read-EnvFile
$stamp=Get-Date -Format 'yyyyMMdd_HHmmss_fff'
$restoreDir="backups/restore_$stamp"
$inputFile="backups/restore_input_$stamp.esjbkp"
$zip="backups/restore_$stamp.zip"
New-Item -ItemType Directory -Force $restoreDir | Out-Null
try {
    Copy-Item -LiteralPath $backup -Destination $inputFile
    $password=Read-RequiredPassword 'Contraseña del respaldo'
    $passWire=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($password))
    docker compose --profile tools build backup-tool
    Assert-NativeSuccess 'La construcción de la herramienta de restauración'
    $passWire | docker compose --profile tools run --rm -T backup-tool openssl enc -d -aes-256-cbc -pbkdf2 -iter 250000 -in "/backups/restore_input_$stamp.esjbkp" -out "/backups/restore_$stamp.zip" -pass stdin
    Assert-NativeSuccess 'El descifrado del respaldo; revise la contraseña y el archivo'
    Expand-Archive -LiteralPath $zip -DestinationPath $restoreDir -Force
    foreach($component in @('database.dump','documents.tar.gz','manifest.json')) {
        if (-not (Test-Path -LiteralPath "$restoreDir/$component")) { throw "El paquete no contiene $component." }
    }
    $manifest=Get-Content -LiteralPath "$restoreDir/manifest.json" -Raw | ConvertFrom-Json
    if ($manifest.formatVersion -ne 1) { throw 'Versión de respaldo no compatible.' }
    $entries=@(docker compose --profile tools run --rm -T backup-tool tar -tzf "/backups/restore_$stamp/documents.tar.gz")
    Assert-NativeSuccess 'La validación del archivo documental'
    if ($entries | Where-Object { $_ -match '(^/|(^|/)\.\.(/|$)|^[A-Za-z]:)' }) { throw 'El respaldo documental contiene rutas no válidas.' }
    docker compose up -d --wait db
    Assert-NativeSuccess 'El inicio de PostgreSQL'
    $dbContainer=(docker compose ps -q db).Trim()
    Assert-NativeSuccess 'La consulta del contenedor de PostgreSQL'
    docker cp "$restoreDir/database.dump" "${dbContainer}:/tmp/restore.dump"
    Assert-NativeSuccess 'La copia del dump para validación'
    docker compose exec -T db pg_restore --list /tmp/restore.dump | Out-Null
    Assert-NativeSuccess 'La validación del dump'
    $confirm=Read-Host 'Se reemplazarán los datos actuales. Escriba RESTAURAR para continuar; antes se creará un respaldo de seguridad'
    if ($confirm -cne 'RESTAURAR') { throw 'Operación cancelada.' }
    Write-Step 'Creando respaldo de seguridad del estado actual; conserve su contraseña'
    & "$PSScriptRoot\backup.ps1"
    Write-Step 'Deteniendo API y web'
    docker compose stop api web
    Assert-NativeSuccess 'La pausa previa a restaurar'
    docker compose exec -T db pg_restore -U $values['POSTGRES_USER'] -d $values['POSTGRES_DB'] --clean --if-exists --no-owner --no-privileges --exit-on-error --single-transaction /tmp/restore.dump
    Assert-NativeSuccess 'La restauración de PostgreSQL; la aplicación permanece detenida si hay un error'
    Write-Step 'Extrayendo y restaurando documentos'
    docker compose --profile tools run --rm -T backup-tool sh -ec "mkdir -p /tmp/restore-files; tar -xzf /backups/restore_$stamp/documents.tar.gz -C /tmp/restore-files; test -d /documents; find /documents -mindepth 1 -delete; cp -a /tmp/restore-files/. /documents/"
    Assert-NativeSuccess 'La restauración documental; use el respaldo de seguridad si necesita recuperar el estado anterior'
    docker compose exec -T db psql -U $values['POSTGRES_USER'] -d $values['POSTGRES_DB'] -v ON_ERROR_STOP=1 -c 'UPDATE security.user_sessions SET revoked_at=now() WHERE revoked_at IS NULL; DO $recovery$ BEGIN IF to_regclass(''security.recovery_challenges'') IS NOT NULL THEN UPDATE security.recovery_challenges SET consumed_at=now() WHERE consumed_at IS NULL; END IF; END $recovery$;'
    Assert-NativeSuccess 'La revocación de sesiones y códigos restaurados'
    $profileArgs=Get-ComposeProfileArgs
    docker compose @profileArgs up -d --wait api web
    Assert-NativeSuccess 'El inicio de la aplicación restaurada'
} finally {
    $password=$null; $passWire=$null
    Remove-Item -LiteralPath $inputFile,$zip -Force -ErrorAction SilentlyContinue
    Remove-BackupWorkDirectory $restoreDir
}
Write-Ok 'Restauración completada. Inicie sesión nuevamente.'
