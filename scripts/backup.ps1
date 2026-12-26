. "$PSScriptRoot\common.ps1"
Assert-Docker
if (-not (Test-Path '.env')) { throw 'No existe .env.' }
$values=Read-EnvFile
$password=Read-RequiredPassword 'Contraseña para cifrar el respaldo'
$passWire=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($password))
$stamp=Get-Date -Format 'yyyyMMdd_HHmmss_fff'
$work="backups/work_$stamp"
$zip="backups/backup_$stamp.zip"
$final="backups/gestor_emprendemos_$stamp.esjbkp"
$partial="$final.partial"
$paused=@()
New-Item -ItemType Directory -Force $work | Out-Null
try {
    docker compose --profile tools build backup-tool
    Assert-NativeSuccess 'La construcción de la herramienta de respaldo'
    $running=@(docker compose ps --status running --services)
    Assert-NativeSuccess 'La consulta de servicios activos'
    $paused=@($running | Where-Object { $_ -in @('api','web') })
    if ($paused.Count -gt 0) {
        Write-Step 'Pausando la aplicación para copiar base y documentos del mismo momento'
        docker compose stop @paused
        Assert-NativeSuccess 'La pausa de la aplicación'
    }
    docker compose up -d --wait db
    Assert-NativeSuccess 'El inicio de PostgreSQL'
    $dbContainer=(docker compose ps -q db).Trim()
    Assert-NativeSuccess 'La consulta del contenedor de PostgreSQL'
    if (-not $dbContainer) { throw 'No se encontró el contenedor de PostgreSQL.' }
    Write-Step 'Generando dump de PostgreSQL y archivo documental'
    docker compose exec -T db pg_dump -U $values['POSTGRES_USER'] -d $values['POSTGRES_DB'] -Fc -f /tmp/emprendemos.dump
    Assert-NativeSuccess 'El dump de PostgreSQL'
    docker cp "${dbContainer}:/tmp/emprendemos.dump" "$work/database.dump"
    Assert-NativeSuccess 'La copia del dump'
    docker compose --profile tools run --rm -T backup-tool tar -czf "/backups/work_$stamp/documents.tar.gz" -C /documents .
    Assert-NativeSuccess 'El archivo de documentos'
    @{createdAt=(Get-Date).ToString('o');application='GESTOR EMPRENDEMOS SOLUCIONES JURÍDICAS';formatVersion=1;database='PostgreSQL 18';includes=@('database.dump','documents.tar.gz')} | ConvertTo-Json | Set-Content "$work/manifest.json" -Encoding UTF8
    Compress-Archive -Path "$work/*" -DestinationPath $zip -Force
    $passWire | docker compose --profile tools run --rm -T backup-tool openssl enc -aes-256-cbc -pbkdf2 -iter 250000 -salt -in "/backups/backup_$stamp.zip" -out "/backups/gestor_emprendemos_$stamp.esjbkp.partial" -pass stdin
    Assert-NativeSuccess 'El cifrado del respaldo'
    if (-not (Test-Path -LiteralPath $partial) -or (Get-Item -LiteralPath $partial).Length -eq 0) { throw 'No se produjo un respaldo completo.' }
    Move-Item -LiteralPath $partial -Destination $final
} finally {
    $password=$null; $passWire=$null
    Remove-BackupWorkDirectory $work
    Remove-Item -LiteralPath $zip,$partial -Force -ErrorAction SilentlyContinue
    if ($paused.Count -gt 0) {
        docker compose up -d --wait @paused
        Assert-NativeSuccess 'El reinicio de la aplicación tras el respaldo'
    }
}
if ($values['BACKUP_EXTERNAL_PATH'] -and (Test-Path -LiteralPath $values['BACKUP_EXTERNAL_PATH'])) {
    Copy-Item -LiteralPath $final -Destination $values['BACKUP_EXTERNAL_PATH']
    Write-Ok 'Copia enviada al destino externo configurado.'
} else { Write-Warn 'No hay ruta externa disponible. Copie el archivo a un disco físico.' }
Write-Ok "Respaldo creado: $final"
