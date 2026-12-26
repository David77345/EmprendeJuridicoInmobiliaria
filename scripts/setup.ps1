. "$PSScriptRoot\common.ps1"
Write-Step 'Verificando Docker Desktop y WSL'
Assert-Docker
try { $wslVersion = wsl --version 2>$null; if ($LASTEXITCODE -eq 0) { Write-Host $wslVersion } } catch { Write-Warn 'No fue posible leer la versión de WSL.' }

$driveLetter = [IO.Path]::GetPathRoot($ProjectRoot).Substring(0,1)
$drive = Get-PSDrive -Name $driveLetter -ErrorAction SilentlyContinue
if ($drive -and $drive.Free -lt 10GB) { Write-Warn "Hay menos de 10 GB libres. Espacio actual: $([math]::Round($drive.Free/1GB,2)) GB." }

if (Test-Path '.env') {
    $reuse = Read-Host 'Ya existe .env. ¿Conservarlo y arrancar? (S/n)'
    if ($reuse -notmatch '^[Nn]') { & "$PSScriptRoot\start.ps1"; exit }
}

Write-Step 'Configuración inicial'
$appPort = Read-Host 'Puerto local [8080]'; if ([string]::IsNullOrWhiteSpace($appPort)) { $appPort='8080' }; if($appPort -notmatch '^\d{2,5}$' -or [int]$appPort -lt 1024 -or [int]$appPort -gt 65535){throw 'El puerto debe ser un número entre 1024 y 65535.'}; if(Get-NetTCPConnection -LocalPort ([int]$appPort) -State Listen -ErrorAction SilentlyContinue){throw "El puerto $appPort ya está ocupado. Elija otro."}
$systemUser = Read-Host 'Usuario principal [administrador]'; if ([string]::IsNullOrWhiteSpace($systemUser)) { $systemUser='administrador' }; if($systemUser -notmatch '^[A-Za-z0-9._-]{3,50}$'){throw 'El usuario solo puede contener letras, números, punto, guion y guion bajo.'}
$systemPassword = Read-RequiredPassword 'Contraseña de la administradora'
$systemPasswordBase64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($systemPassword))
$developerUser = Read-Host 'Usuario de soporte [soporte]'; if ([string]::IsNullOrWhiteSpace($developerUser)) { $developerUser='soporte' }; if($developerUser -notmatch '^[A-Za-z0-9._-]{3,50}$'){throw 'El usuario de soporte no tiene un formato válido.'}
$developerPassword = Read-RequiredPassword 'Contraseña de soporte/desarrollador'
$developerPasswordBase64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($developerPassword))
if ($systemUser.Equals($developerUser,[StringComparison]::OrdinalIgnoreCase)) { throw 'Las cuentas principal y de soporte deben tener nombres distintos.' }
if ($systemPassword -ceq $developerPassword) { throw 'Las dos cuentas deben tener contraseñas distintas.' }
$enableClam = Read-Host '¿Activar ClamAV? Requiere más descarga, RAM y disco. (s/N)'
$enableClamValue = if ($enableClam -match '^[SsYy]') { 'true' } else { 'false' }
$externalPath = Read-Host 'Ruta del disco externo para copias (puede dejarla vacía y configurarla después)'
$postgresPassword = New-RandomSecret 40

$envLines = @(
"COMPOSE_PROJECT_NAME=gestor_emprendemos",
"APP_PORT=$appPort",
"POSTGRES_DB=emprendemos",
"POSTGRES_USER=emprendemos_app",
"POSTGRES_PASSWORD=$postgresPassword",
"BOOTSTRAP_SYSTEM_USERNAME=$systemUser",
"BOOTSTRAP_SYSTEM_PASSWORD_BASE64=$systemPasswordBase64",
"BOOTSTRAP_DEVELOPER_USERNAME=$developerUser",
"BOOTSTRAP_DEVELOPER_PASSWORD_BASE64=$developerPasswordBase64",
"UPLOAD_MAX_BYTES=52428800",
"ENABLE_CLAMAV=$enableClamValue",
"BACKUP_EXTERNAL_PATH=$externalPath"
)
Write-Utf8NoBom '.env' $envLines

try {
    $acl = Get-Acl '.env'
    $acl.SetAccessRuleProtection($true,$false)
    $rule = New-Object System.Security.AccessControl.FileSystemAccessRule($env:USERNAME,'FullControl','Allow')
    $acl.SetAccessRule($rule)
    Set-Acl '.env' $acl
} catch { Write-Warn 'No se pudo restringir automáticamente el ACL de .env. Proteja manualmente la carpeta.' }

Write-Step 'Construyendo y arrancando contenedores. La primera vez puede tardar varios minutos'
$profileArgs = Get-ComposeProfileArgs
docker compose @profileArgs up -d --build
if ($LASTEXITCODE -ne 0) { throw 'Docker Compose no pudo construir o iniciar el proyecto.' }

if (-not (Wait-App -Port ([int]$appPort) -Seconds 300)) {
    Write-Warn 'La aplicación no respondió a tiempo. Las contraseñas de bootstrap se conservaron para reintentar.'
    docker compose @profileArgs ps
    docker compose @profileArgs logs --tail 100 api
    throw 'Revise los registros anteriores.'
}

Set-EnvValue 'BOOTSTRAP_SYSTEM_PASSWORD_BASE64' ''
Set-EnvValue 'BOOTSTRAP_DEVELOPER_PASSWORD_BASE64' ''
Write-Step 'Retirando las contraseñas iniciales del entorno de los contenedores'
docker compose @profileArgs up -d --force-recreate api web
if ($LASTEXITCODE -ne 0) { throw 'Las cuentas fueron creadas, pero no fue posible recrear los contenedores sin los secretos iniciales.' }
if (-not (Wait-App -Port ([int]$appPort) -Seconds 180)) { throw 'La aplicación no respondió después de retirar los secretos iniciales.' }
Write-Ok 'Las cuentas fueron creadas y las contraseñas de bootstrap se retiraron de .env y del entorno activo de Docker.'
Write-Ok "Aplicación disponible en http://127.0.0.1:$appPort"
Write-Warn 'Guarde las dos contraseñas en un gestor seguro. El sistema no puede mostrarlas después.'
Start-Process "http://127.0.0.1:$appPort"
