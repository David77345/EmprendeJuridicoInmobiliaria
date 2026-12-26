. "$PSScriptRoot\common.ps1"
Assert-Docker
if (-not (Test-Path '.env')) { throw 'No existe .env. Ejecute .\scripts\setup.ps1 primero.' }
$profileArgs=Get-ComposeProfileArgs
Write-Step 'Iniciando Gestor Emprendemos'
docker compose @profileArgs up -d
if ($LASTEXITCODE -ne 0) { throw 'No fue posible iniciar los servicios.' }
$values=Read-EnvFile;$port=if($values['APP_PORT']){$values['APP_PORT']}else{'8080'}
if (Wait-App -Port ([int]$port) -Seconds 120) { Write-Ok "Disponible en http://127.0.0.1:$port"; Start-Process "http://127.0.0.1:$port" }
else { docker compose @profileArgs ps; throw 'La aplicación no respondió. Ejecute .\scripts\logs.ps1.' }
