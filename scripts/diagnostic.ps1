$ErrorActionPreference = 'Continue'
$ProjectRoot = Split-Path -Parent $PSScriptRoot
Set-Location $ProjectRoot
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$output = Join-Path $ProjectRoot "diagnostico_$stamp.txt"

function Add-Line([string]$Value='') { Add-Content -LiteralPath $output -Value $Value -Encoding UTF8 }
function Add-Command([string]$Title, [scriptblock]$Command) {
    Add-Line "`n===== $Title ====="
    try { (& $Command 2>&1 | Out-String -Width 240).TrimEnd() | Add-Content -LiteralPath $output -Encoding UTF8 }
    catch { Add-Line "ERROR: $($_.Exception.Message)" }
}

Add-Line 'GESTOR EMPRENDEMOS SOLUCIONES JURÍDICAS - DIAGNÓSTICO TÉCNICO'
Add-Line "Creado: $((Get-Date).ToString('o'))"
Add-Line 'Este informe no incluye el contenido de .env, contraseñas ni documentos cargados.'

Add-Command 'Windows' {
    $os=Get-CimInstance Win32_OperatingSystem
    $cs=Get-CimInstance Win32_ComputerSystem
    [pscustomobject]@{
        Caption=$os.Caption
        Version=$os.Version
        Architecture=$os.OSArchitecture
        PowerShell=$PSVersionTable.PSVersion.ToString()
        RamGB=[math]::Round($cs.TotalPhysicalMemory/1GB,1)
        ProjectPath=$ProjectRoot
    } | Format-List
}
Add-Command 'Discos' { Get-PSDrive -PSProvider FileSystem | Select-Object Name,Root,@{N='FreeGB';E={[math]::Round($_.Free/1GB,1)}},@{N='UsedGB';E={[math]::Round($_.Used/1GB,1)}} | Format-Table -AutoSize }
Add-Command 'WSL' { wsl --version; wsl --status }
Add-Command 'Docker version' { docker version }
Add-Command 'Docker Compose' { docker compose version }
Add-Command 'Docker info resumido' { docker info --format 'OSType={{.OSType}} Server={{.ServerVersion}} Driver={{.Driver}} CPUs={{.NCPU}} Memory={{.MemTotal}}' }
Add-Command 'Uso de disco Docker' { docker system df }
Add-Command 'Estado de servicios' { docker compose ps -a }
Add-Command 'Imágenes del proyecto' { docker compose images }
Add-Command 'Logs recientes' { docker compose --profile antivirus --profile tests --profile tools logs --no-color --tail 300 }
Add-Command 'Archivos principales' { Get-ChildItem README.md,docker-compose.yml,.env.example,MANIFEST_SHA256.txt -ErrorAction SilentlyContinue | Select-Object Name,Length,LastWriteTime | Format-Table -AutoSize }

Write-Host "[OK] Diagnóstico creado en: $output" -ForegroundColor Green
Write-Host 'Revíselo antes de compartirlo. No adjunte .env ni respaldos.' -ForegroundColor Yellow
