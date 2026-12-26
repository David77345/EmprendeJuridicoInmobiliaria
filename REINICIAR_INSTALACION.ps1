$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

Write-Host "ADVERTENCIA: esta operación borra completamente la instalación local." -ForegroundColor Red
Write-Host "Se eliminarán usuarios, inmuebles, contratos, pagos, documentos y volúmenes Docker." -ForegroundColor Yellow
Write-Host "Los archivos de la carpeta backups no se eliminan." -ForegroundColor Yellow
$confirmation = Read-Host 'Escriba exactamente BORRAR TODO para continuar'
if ($confirmation -cne 'BORRAR TODO') {
    Write-Host 'Operación cancelada. No se modificó la instalación.' -ForegroundColor Cyan
    exit 0
}

docker compose down --volumes --remove-orphans
if ($LASTEXITCODE -ne 0) { throw 'Docker no pudo eliminar la instalación.' }

if (Test-Path '.env') {
    Remove-Item '.env' -Force
}

Write-Host "Instalación y configuración eliminadas." -ForegroundColor Green
Write-Host "Ejecute .\INSTALAR.ps1 para crear usuarios, puerto y base de datos desde cero." -ForegroundColor Cyan
