. "$PSScriptRoot\common.ps1"

Write-Step 'Comprobando el entorno de Windows'
$os = Get-CimInstance Win32_OperatingSystem
$computer = Get-CimInstance Win32_ComputerSystem
$driveLetter = [IO.Path]::GetPathRoot($ProjectRoot).Substring(0,1)
$drive = Get-PSDrive -Name $driveLetter -ErrorAction SilentlyContinue

Write-Host "Windows: $($os.Caption) $($os.Version)"
Write-Host "Arquitectura: $($os.OSArchitecture)"
Write-Host "RAM total: $([math]::Round($computer.TotalPhysicalMemory / 1GB, 1)) GB"
if ($drive) { Write-Host "Espacio libre en $driveLetter`: $([math]::Round($drive.Free / 1GB, 1)) GB" }

try {
    Write-Step 'Versión de WSL'
    wsl --version
    if ($LASTEXITCODE -ne 0) { Write-Warn 'WSL no devolvió su versión. Ejecute wsl --update desde una terminal administrativa.' }
    Write-Step 'Estado de WSL'
    wsl --status
} catch {
    Write-Warn 'No fue posible ejecutar WSL. Confirme que WSL 2 esté instalado y actualizado.'
}

Write-Step 'Docker Desktop'
Assert-Docker
docker version --format 'Cliente: {{.Client.Version}} | Servidor: {{.Server.Version}}'
docker compose version
$osType = (docker info --format '{{.OSType}}').Trim()
Write-Host "Tipo de contenedores: $osType"

if ($computer.TotalPhysicalMemory -lt 8GB) { Write-Warn 'Hay menos de 8 GB de RAM. Docker puede funcionar con dificultad.' }
if ($drive -and $drive.Free -lt 10GB) { Write-Warn 'Hay menos de 10 GB libres. Libere espacio antes de construir las imágenes.' }
elseif ($drive -and $drive.Free -lt 20GB) { Write-Warn 'Hay menos de 20 GB libres. Mantenga ClamAV desactivado y traslade los respaldos al disco externo.' }

Write-Ok 'El entorno mínimo requerido por los scripts está disponible.'
