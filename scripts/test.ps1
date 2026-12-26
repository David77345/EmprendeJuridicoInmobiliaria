. "$PSScriptRoot\common.ps1"
Assert-Docker
if (-not (Test-Path '.env')) { throw 'Ejecute setup.ps1 antes de las pruebas integradas.' }
Write-Step 'Comprobando el asistente de recuperación en Windows PowerShell'
$windowsPowerShell=Get-Command powershell.exe -ErrorAction SilentlyContinue
if($windowsPowerShell){
    & $windowsPowerShell.Source -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\tests\RecoveryScripts.Tests.ps1"
    Assert-NativeSuccess 'Las pruebas del asistente en Windows PowerShell'
} else {
    & "$PSScriptRoot\tests\RecoveryScripts.Tests.ps1"
}
Write-Step 'Compilando imágenes'
docker compose build api web tests
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }
Write-Step 'Ejecutando pruebas unitarias y funcionales con PostgreSQL aislado'
try {
    docker compose --profile tests run --rm tests
    if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas de backend.' }
} finally {
    docker compose --profile tests stop test-db
    Assert-NativeSuccess 'La detención de PostgreSQL de prueba'
}
Write-Step 'Arrancando para prueba de humo'
$profileArgs=Get-ComposeProfileArgs
docker compose @profileArgs up -d
Assert-NativeSuccess 'El inicio para la prueba de humo'
$values=Read-EnvFile;$port=if($values['APP_PORT']){$values['APP_PORT']}else{'8080'}
if (-not (Wait-App -Port ([int]$port) -Seconds 180)) { throw 'La prueba de salud falló.' }
$r=Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:$port/" -TimeoutSec 15
if ($r.StatusCode -ne 200) { throw 'El frontend no respondió con HTTP 200.' }
Write-Ok 'Compilación, pruebas de frontend, pruebas unitarias y funcionales de backend y prueba de humo completadas.'
Write-Host 'Continúe con docs\PRUEBAS_MANUALES.md para validar formularios y procesos.'
