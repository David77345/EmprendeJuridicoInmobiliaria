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
    if($global:EmprendeRecoveryPsTest.ContainsKey('DockerCalls')){$global:EmprendeRecoveryPsTest.DockerCalls.Add($call)}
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
    param([string]$Prompt,[switch]$AsSecureString)
    if($global:EmprendeRecoveryPsTest.Answers.Count -eq 0){throw "Entrada inesperada en la prueba: $Prompt"}
    $value=$global:EmprendeRecoveryPsTest.Answers.Dequeue()
    if($AsSecureString){return ConvertTo-SecureString -String $value -AsPlainText -Force}
    return $value
}

function Start-Process {
    param([string]$FilePath,[string]$ErrorAction)
    $global:EmprendeRecoveryPsTest.OpenedUrls.Add($FilePath)
    if($global:EmprendeRecoveryPsTest.BrowserFailure){throw 'Navegador simulado no disponible.'}
}

function Test-RecoverySelection([string]$Name,[string]$AccountJson,[string]$Username,[bool]$ExpectedSuccess,[bool]$BrowserFailure=$false) {
    $reason='olvidé mi contraseña de prueba'
    $queue=[Collections.Generic.Queue[string]]::new()
    $queue.Enqueue($Username);$queue.Enqueue($reason);$queue.Enqueue('RECUPERAR')
    $ticket=@{username=$Username;ticket=([Guid]::NewGuid().ToString('N')+'.'+[Guid]::NewGuid().ToString('N'));expiresAt=[DateTime]::UtcNow.AddMinutes(10).ToString('o')}|ConvertTo-Json -Compress
    $global:EmprendeRecoveryPsTest=@{
        Answers=$queue;AccountJson=$AccountJson;TicketJson=$ticket
        IssueCalls=[Collections.Generic.List[object]]::new()
        OpenedUrls=[Collections.Generic.List[string]]::new();BrowserFailure=$BrowserFailure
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
        $urls=$global:EmprendeRecoveryPsTest.OpenedUrls
        if($urls.Count -ne 1 -or $urls[0] -cne 'http://127.0.0.1:18082/recuperar?metodo=local'){throw "La prueba '$Name' abrió otra instalación o incluyó el código en la URL."}
        if($BrowserFailure -and (Get-Content -LiteralPath (Join-Path $testRoot ($Name+'.log')) -Raw) -notlike '*Abra manualmente http://127.0.0.1:18082/recuperar?metodo=local*'){throw 'No se mostró la alternativa manual al fallar el navegador.'}
    } else {
        if(-not $failure -or $calls.Count -ne 0){throw "La prueba '$Name' permitió recuperar una cuenta no habilitada o inexistente."}
        if($global:EmprendeRecoveryPsTest.OpenedUrls.Count -ne 0){throw 'Se abrió el navegador sin emitir un código válido.'}
    }
    Write-Output "[OK] $Name"
}

function Test-MailConfiguration([string]$Name) {
    $dummySecret=[Guid]::NewGuid().ToString('N').Substring(0,16)
    $queue=[Collections.Generic.Queue[string]]::new()
    $queue.Enqueue('configuracion@example.invalid');$queue.Enqueue($dummySecret)
    $global:EmprendeRecoveryPsTest=@{Answers=$queue;DockerCalls=[Collections.Generic.List[object]]::new()}
    $envPath=Join-Path $testRoot '.env'
    $ownerBefore=(Get-Acl -LiteralPath $envPath).GetOwner([Security.Principal.SecurityIdentifier]).Value
    & (Join-Path $testRoot 'scripts\configure-mail.ps1') *> (Join-Path $testRoot ($Name+'.log'))
    $values=@{}
    Get-Content -LiteralPath $envPath|ForEach-Object{if($_ -match '^([^=]+)=(.*)$'){$values[$matches[1]]=$matches[2]}}
    $expected=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($dummySecret))
    if($values['SMTP_PASSWORD_BASE64'] -cne $expected -or $values['SMTP_ENABLED'] -ne 'true' -or $values['SMTP_HOST'] -ne 'smtp.gmail.com' -or $values['SMTP_SECURITY'] -ne 'StartTls' -or $values['SMTP_PORT'] -ne '587' -or $values['SMTP_USERNAME'] -ne 'configuracion@example.invalid' -or $values['SMTP_FROM_ADDRESS'] -ne 'configuracion@example.invalid'){throw 'El asistente no guardó la configuración SMTP esperada.'}
    if($values['INSTALLATION_MARKER'] -cne 'conservar' -or $values['APP_PORT'] -ne '18082'){throw 'El asistente alteró la configuración previa.'}
    $acl=Get-Acl -LiteralPath $envPath
    $rules=@($acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier]))
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    if(-not $acl.AreAccessRulesProtected -or $rules.Count -ne 1 -or $rules[0].IdentityReference.Value -ne $sid -or $rules[0].AccessControlType -ne 'Allow' -or ($rules[0].FileSystemRights -band [Security.AccessControl.FileSystemRights]::FullControl) -ne [Security.AccessControl.FileSystemRights]::FullControl){throw 'Los permisos no quedaron restringidos al usuario actual.'}
    if($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $ownerBefore){throw 'El asistente cambió el propietario del archivo.'}
    $log=Get-Content -LiteralPath (Join-Path $testRoot ($Name+'.log')) -Raw
    if($log.Contains($dummySecret) -or $log.Contains($expected)){throw 'Se mostró la clave de prueba en la consola.'}
    if($global:EmprendeRecoveryPsTest.DockerCalls.Count -ne 5 -or $queue.Count -ne 0){throw 'El asistente no completó sus operaciones simuladas.'}
    $dummySecret=$null;$expected=$null
    Write-Output "[OK] $Name (permisos NTFS reales; correo y Docker simulados)"
}

try {
    New-Item -ItemType Directory -Path (Join-Path $testRoot 'scripts') -Force|Out-Null
    foreach($name in @('common.ps1','recover-access.ps1','configure-mail.ps1')){
        Copy-Item -LiteralPath (Join-Path $projectRoot "scripts\$name") -Destination (Join-Path $testRoot "scripts\$name")
    }
    [IO.File]::WriteAllText((Join-Path $testRoot '.env'),"APP_PORT=18082`nENABLE_CLAMAV=false`nINSTALLATION_MARKER=conservar`n",[Text.UTF8Encoding]::new($false))
    $two='[{"username":"cuenta_soporte","account_type":"DeveloperAdministrator","is_active":true},{"username":"cuenta_principal","account_type":"SystemAdministrator","is_active":true}]'
    Test-RecoverySelection 'dos_cuentas_seleccion_soporte' $two 'cuenta_soporte' $true
    Test-RecoverySelection 'dos_cuentas_seleccion_principal' $two 'cuenta_principal' $true
    Test-RecoverySelection 'una_cuenta' '[{"username":"cuenta_unica","account_type":"SystemAdministrator","is_active":true}]' 'cuenta_unica' $true
    Test-RecoverySelection 'cuenta_deshabilitada' '[{"username":"cuenta_inactiva","account_type":"DeveloperAdministrator","is_active":false}]' 'cuenta_inactiva' $false
    Test-RecoverySelection 'cuenta_inexistente' $two 'cuenta_ausente' $false
    Test-RecoverySelection 'navegador_no_disponible' $two 'cuenta_soporte' $true $true
    Test-MailConfiguration 'configuracion_correo_sin_privilegios_de_auditoria'
    Test-MailConfiguration 'reconfiguracion_con_archivo_protegido'
    $principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    Write-Output "[OK] 8 pruebas de asistentes; PowerShell $($PSVersionTable.PSVersion); administrador=$($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)). Sin conexión a Docker ni a cuentas reales."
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
