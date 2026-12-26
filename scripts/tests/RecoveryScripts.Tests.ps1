$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$originalLocation=(Get-Location).Path
$temporaryParent=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$testRoot=Join-Path $temporaryParent ('emprende-recovery-ps-test-'+[Guid]::NewGuid().ToString('N'))
$resolvedTestRoot=[IO.Path]::GetFullPath($testRoot)
$expectedParent=[IO.Path]::GetFullPath($temporaryParent).TrimEnd([IO.Path]::DirectorySeparatorChar)+[IO.Path]::DirectorySeparatorChar
if(-not $resolvedTestRoot.StartsWith($expectedParent,[StringComparison]::OrdinalIgnoreCase)){throw 'Ruta temporal fuera del directorio de pruebas.'}

# Test doubles prevent any access to Docker, user accounts, or real credentials.
function docker {
    $global:LASTEXITCODE=0
    $call=@($args|ForEach-Object{[string]$_})
    if($call.Count -gt 0 -and $call[0] -eq 'info'){return 'linux'}
    $recoveryIndex=[Array]::IndexOf($call,'recover-access')
    if($recoveryIndex -lt 0){return}
    if($call[$recoveryIndex+1] -eq 'list'){return $global:EmprendeRecoveryPsTest.AccountJson}
    if($call[$recoveryIndex+1] -eq 'issue'){
        $global:EmprendeRecoveryPsTest.IssueCalls.Add($call)
        if($call.Count -ne $recoveryIndex+4){throw 'El comando recibió más de un usuario o dividió el motivo.'}
        return $global:EmprendeRecoveryPsTest.TicketJson
    }
    throw 'Operación Docker inesperada en la prueba.'
}

function Read-Host {
    param([string]$Prompt)
    if($global:EmprendeRecoveryPsTest.Answers.Count -eq 0){throw "Entrada inesperada en la prueba: $Prompt"}
    return $global:EmprendeRecoveryPsTest.Answers.Dequeue()
}

function Test-RecoverySelection([string]$Name,[string]$AccountJson,[string]$Username,[bool]$ExpectedSuccess) {
    $reason='olvidé mi contraseña de prueba'
    $queue=[Collections.Generic.Queue[string]]::new()
    $queue.Enqueue($Username);$queue.Enqueue($reason);$queue.Enqueue('RECUPERAR')
    $ticket=@{username=$Username;ticket=([Guid]::NewGuid().ToString('N')+'.'+[Guid]::NewGuid().ToString('N'));expiresAt=[DateTime]::UtcNow.AddMinutes(10).ToString('o')}|ConvertTo-Json -Compress
    $global:EmprendeRecoveryPsTest=@{
        Answers=$queue;AccountJson=$AccountJson;TicketJson=$ticket
        IssueCalls=[Collections.Generic.List[object]]::new()
    }
    $failure=$null
    try { & (Join-Path $testRoot 'scripts\recover-access.ps1') *> (Join-Path $testRoot ($Name+'.log')) }
    catch { $failure=$_ }
    $calls=$global:EmprendeRecoveryPsTest.IssueCalls
    if($ExpectedSuccess){
        if($failure){throw "Falló la selección válida '$Name': $($failure.Exception.Message)"}
        if($calls.Count -ne 1){throw "La prueba '$Name' no emitió una única solicitud."}
        $call=$calls[0];$index=[Array]::IndexOf($call,'recover-access')
        if($call[$index+2] -cne $Username -or $call[$index+3] -cne $reason){throw "La prueba '$Name' alteró el usuario o el motivo."}
    } else {
        if(-not $failure -or $calls.Count -ne 0){throw "La prueba '$Name' permitió recuperar una cuenta no habilitada o inexistente."}
    }
    Write-Output "[OK] $Name"
}

try {
    New-Item -ItemType Directory -Path (Join-Path $testRoot 'scripts') -Force|Out-Null
    foreach($name in @('common.ps1','recover-access.ps1')){
        Copy-Item -LiteralPath (Join-Path $projectRoot "scripts\$name") -Destination (Join-Path $testRoot "scripts\$name")
    }
    [IO.File]::WriteAllText((Join-Path $testRoot '.env'),"APP_PORT=18082`nENABLE_CLAMAV=false`n",[Text.UTF8Encoding]::new($false))
    $two='[{"username":"cuenta_soporte","account_type":"DeveloperAdministrator","is_active":true},{"username":"cuenta_principal","account_type":"SystemAdministrator","is_active":true}]'
    Test-RecoverySelection 'dos_cuentas_seleccion_soporte' $two 'cuenta_soporte' $true
    Test-RecoverySelection 'dos_cuentas_seleccion_principal' $two 'cuenta_principal' $true
    Test-RecoverySelection 'una_cuenta' '[{"username":"cuenta_unica","account_type":"SystemAdministrator","is_active":true}]' 'cuenta_unica' $true
    Test-RecoverySelection 'cuenta_deshabilitada' '[{"username":"cuenta_inactiva","account_type":"DeveloperAdministrator","is_active":false}]' 'cuenta_inactiva' $false
    Test-RecoverySelection 'cuenta_inexistente' $two 'cuenta_ausente' $false
    Write-Output "[OK] 5 pruebas del asistente; PowerShell $($PSVersionTable.PSVersion). Sin conexión a Docker ni a cuentas reales."
} finally {
    Set-Location -LiteralPath $originalLocation
    $global:EmprendeRecoveryPsTest=$null
    $resolvedTestRoot=[IO.Path]::GetFullPath($testRoot)
    if(-not $resolvedTestRoot.StartsWith($expectedParent,[StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolvedTestRoot) -notmatch '^emprende-recovery-ps-test-[0-9a-f]{32}$'){
        throw 'Se rechazó la limpieza de una ruta temporal no válida.'
    }
    if(Test-Path -LiteralPath $resolvedTestRoot){Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force}
}
