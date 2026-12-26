. "$PSScriptRoot\common.ps1"
Assert-Docker
Write-Step 'Deteniendo la aplicación sin borrar datos'
docker compose --profile antivirus stop
Write-Ok 'Servicios detenidos. Los volúmenes permanecen intactos.'
