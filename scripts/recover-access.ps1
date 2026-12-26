. "$PSScriptRoot\common.ps1"
Assert-Docker
if (-not (Test-Path -LiteralPath '.env')) { throw 'No existe una instalación configurada en esta carpeta. No borre los volúmenes ni reinstale para recuperar una cuenta.' }
Write-Step 'Preparando la versión con recuperación de acceso'
docker compose build api web
Assert-NativeSuccess 'La construcción de la recuperación'
$profileArgs=Get-ComposeProfileArgs
docker compose @profileArgs up -d --wait db api web
Assert-NativeSuccess 'El inicio de la instalación'
$accountJson=docker compose exec -T api dotnet /app/Emprendemos.Api.dll recover-access list
Assert-NativeSuccess 'La consulta local de cuentas'
# Windows PowerShell 5.1 emits a JSON array as one pipeline item. Decode
# first, then enumerate it so each account is selected and displayed separately.
$decodedAccounts=($accountJson -join "`n") | ConvertFrom-Json
$accounts=@($decodedAccounts)
if ($accounts.Count -eq 0) { throw 'No hay cuentas en esta base. Compruebe que abrió la carpeta de su instalación habitual.' }
Write-Step 'Cuentas de esta instalación'
foreach ($account in $accounts) {
    $state=if($account.is_active){'Habilitada'}else{'Deshabilitada'}
    Write-Host "$($account.username) | $($account.account_type) | $state"
}
$username=Read-Host 'Escriba el usuario que desea recuperar'
$selected=@($accounts | Where-Object { $_.username -ieq $username.Trim() -and $_.is_active })
if ($selected.Count -ne 1) { throw 'Seleccione una cuenta habilitada de la lista. Esta herramienta no reactiva cuentas deshabilitadas.' }
$reason=Read-Host 'Motivo de la recuperación'
if ([string]::IsNullOrWhiteSpace($reason) -or $reason.Length -gt 500) { throw 'Debe indicar un motivo de hasta 500 caracteres.' }
$confirm=Read-Host "Se generará un código para $($selected[0].username). Escriba RECUPERAR para confirmar"
if ($confirm -cne 'RECUPERAR') { throw 'Operación cancelada.' }
$targetUsername=[string]$selected[0].username
$ticketJson=docker compose exec -T api dotnet /app/Emprendemos.Api.dll recover-access issue $targetUsername $reason
Assert-NativeSuccess 'La generación del código local'
$ticket=($ticketJson -join "`n") | ConvertFrom-Json
$values=Read-EnvFile
$port=if($values['APP_PORT']){$values['APP_PORT']}else{'8080'}
Write-Ok "Usuario: $($ticket.username)"
Write-Host "`nCódigo temporal (cópielo completo y no lo comparta):" -ForegroundColor Yellow
Write-Host $ticket.ticket -ForegroundColor Green
Write-Host "`nVence en 10 minutos. No se ha modificado la contraseña."
$recoveryUrl="http://127.0.0.1:$port/recuperar?metodo=local"
Write-Step 'Pantalla de recuperación de esta instalación'
Write-Host "Carpeta: $ProjectRoot"
Write-Host "Dirección correcta: $recoveryUrl"
Write-Host 'El código solo funciona en esta instalación. Si tiene otras copias abiertas, use la dirección indicada arriba.'
Write-Host 'Pegue el código y escriba dos veces su nueva contraseña. Luego inicie sesión con el usuario mostrado.'
try { Start-Process -FilePath $recoveryUrl -ErrorAction Stop }
catch { Write-Warn "No se pudo abrir el navegador. Abra manualmente $recoveryUrl" }
$ticket=$null; $ticketJson=$null
