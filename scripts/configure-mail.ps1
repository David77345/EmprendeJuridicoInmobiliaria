. "$PSScriptRoot\common.ps1"
Assert-Docker
if (-not (Test-Path -LiteralPath '.env')) { throw 'Primero debe existir una instalación configurada.' }
Write-Step 'Configurar Gmail para enviar códigos de recuperación'
Write-Host 'Necesita una contraseña de aplicación de Google, con verificación en dos pasos habilitada.'
Write-Host 'Guía: https://support.google.com/accounts/answer/185833?hl=es'
Write-Host 'No introduzca la contraseña normal de su cuenta de Google ni comparta la contraseña por chat.'
$from=(Read-Host 'Dirección de Gmail que enviará los códigos').Trim().ToLowerInvariant()
try { $parsed=[Net.Mail.MailAddress]::new($from) } catch { throw 'La dirección no tiene un formato válido.' }
if ($parsed.Address -ine $from -or $parsed.DisplayName -or $from.Length -gt 254) { throw 'Escriba solamente la dirección de correo.' }
$acl=Get-Acl -LiteralPath '.env'
$acl.SetAccessRuleProtection($true,$false)
$identity=[Security.Principal.WindowsIdentity]::GetCurrent().Name
$acl.SetAccessRule([Security.AccessControl.FileSystemAccessRule]::new($identity,'FullControl','Allow'))
Set-Acl -LiteralPath '.env' -AclObject $acl
$secure=Read-Host 'Contraseña de aplicación de Gmail (16 caracteres)' -AsSecureString
$pointer=[Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try { $password=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer).Replace(' ','') }
finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
try {
    if ($password.Length -ne 16) { throw 'Google entrega una contraseña de aplicación de 16 caracteres. No use su contraseña normal.' }
    $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($password))
    Set-EnvValue 'SMTP_HOST' 'smtp.gmail.com'
    Set-EnvValue 'SMTP_PORT' '587'
    Set-EnvValue 'SMTP_SECURITY' 'StartTls'
    Set-EnvValue 'SMTP_USERNAME' $from
    Set-EnvValue 'SMTP_FROM_ADDRESS' $from
    Set-EnvValue 'SMTP_PASSWORD_BASE64' $encoded
    Set-EnvValue 'SMTP_ENABLED' 'true'

} finally {
    $password=$null; $encoded=$null
    if($secure){$secure.Dispose()}
}
Write-Step 'Aplicando la configuración de correo'
docker compose build api web
Assert-NativeSuccess 'La construcción de la aplicación'
$profileArgs=Get-ComposeProfileArgs
docker compose @profileArgs up -d --force-recreate --wait api web
Assert-NativeSuccess 'El reinicio con la configuración de correo'
Write-Ok 'Configuración guardada únicamente en .env del equipo.'
Write-Host 'Inicie sesión, abra Configuración y registre su correo de recuperación. El código de verificación confirmará que el envío funciona y que tiene acceso al buzón.'
