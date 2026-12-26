$ErrorActionPreference = 'Stop'
$ProjectRoot = Split-Path -Parent $PSScriptRoot
Set-Location $ProjectRoot

function Write-Step([string]$Message) { Write-Host "`n==> $Message" -ForegroundColor Cyan }
function Write-Ok([string]$Message) { Write-Host "[OK] $Message" -ForegroundColor Green }
function Write-Warn([string]$Message) { Write-Host "[ADVERTENCIA] $Message" -ForegroundColor Yellow }

function Assert-Docker {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker no está disponible en PATH. Inicie o reinstale Docker Desktop.' }
    docker version *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Docker Desktop está instalado, pero el motor no está listo. Abra Docker Desktop y espere.' }
    docker compose version *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Se requiere Docker Compose v2 incluido en Docker Desktop.' }
    $osType = (docker info --format '{{.OSType}}' 2>$null).Trim()
    if ($osType -ne 'linux') { throw 'Docker Desktop debe estar usando contenedores Linux con el backend WSL 2.' }
}

function Read-EnvFile {
    $values = @{}
    if (Test-Path '.env') {
        Get-Content '.env' | ForEach-Object {
            if ($_ -match '^\s*([^#][^=]*)=(.*)$') { $values[$matches[1].Trim()] = $matches[2] }
        }
    }
    return $values
}

function Write-Utf8NoBom([string]$Path,[string[]]$Lines) {
    [IO.File]::WriteAllLines((Join-Path (Get-Location) $Path), $Lines, (New-Object Text.UTF8Encoding($false)))
}

function Set-EnvValue([string]$Key,[string]$Value) {
    $lines=[System.Collections.Generic.List[string]]::new()
    if(Test-Path -LiteralPath '.env'){
        foreach($line in Get-Content -LiteralPath '.env'){$lines.Add([string]$line)}
    }
    $found = $false
    for ($i=0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match ('^' + [regex]::Escape($Key) + '=')) { $lines[$i] = "$Key=$Value"; $found=$true; break }
    }
    if (-not $found) { $lines.Add("$Key=$Value") }
    Write-Utf8NoBom '.env' $lines
}

function Protect-EnvFile {
    $path=Join-Path $ProjectRoot '.env'
    if(-not (Test-Path -LiteralPath $path -PathType Leaf)){throw 'No existe el archivo de configuración local.'}
    # Persist only a new DACL. Passing Get-Acl's complete descriptor to Set-Acl
    # can request audit privileges (SeSecurityPrivilege) on Windows PowerShell.
    $access=[Security.AccessControl.FileSecurity]::new()
    $access.SetAccessRuleProtection($true,$false)
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User
    $access.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,'FullControl','Allow'))
    if($PSVersionTable.PSEdition -eq 'Desktop'){
        [IO.File]::SetAccessControl($path,$access)
    } else {
        [IO.FileSystemAclExtensions]::SetAccessControl([IO.FileInfo]::new($path),$access)
    }
}

function New-RandomSecret([int]$Length=36) {
    $bytes = New-Object byte[] $Length
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    return ([Convert]::ToBase64String($bytes)).Replace('+','A').Replace('/','B').Replace('=','C').Substring(0,$Length)
}

function Read-RequiredPassword([string]$Prompt) {
    while ($true) {
        $secure = Read-Host $Prompt -AsSecureString
        $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
        try { $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
        finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
        if ($plain.Length -ge 12) { return $plain }
        Write-Warn 'La contraseña debe tener al menos 12 caracteres.'
    }
}

function Get-ComposeProfileArgs {
    $envValues = Read-EnvFile
    if ($envValues['ENABLE_CLAMAV'] -eq 'true') { return @('--profile','antivirus') }
    return @()
}

function Wait-App([int]$Port=8080,[int]$Seconds=180) {
    $deadline=(Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        try {
            $r=Invoke-RestMethod -Uri "http://127.0.0.1:$Port/api/health" -TimeoutSec 4
            if ($r.status -eq 'healthy') { return $true }
        } catch { Start-Sleep -Seconds 3 }
    }
    return $false
}


function Assert-NativeSuccess([string]$Operation) {
    if ($LASTEXITCODE -ne 0) { throw "$Operation falló (código $LASTEXITCODE)." }
}

function Remove-BackupWorkDirectory([string]$Path) {
    $backupRoot = [IO.Path]::GetFullPath((Join-Path $ProjectRoot 'backups')) + [IO.Path]::DirectorySeparatorChar
    $target = [IO.Path]::GetFullPath((Join-Path $ProjectRoot $Path))
    if (-not $target.StartsWith($backupRoot,[StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($target) -notmatch '^(work|restore)_[0-9_]+$') {
        throw 'La carpeta temporal no pertenece al directorio de respaldos.'
    }
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
}
