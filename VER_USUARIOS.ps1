$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

Write-Host "Usuarios registrados (no muestra contraseñas):" -ForegroundColor Cyan
docker compose exec -T db sh -lc 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT username, display_name, account_type, is_active, failed_login_count, lockout_end_at, last_login_at, created_at FROM security.user_accounts ORDER BY created_at;"'
if ($LASTEXITCODE -ne 0) { throw 'No fue posible consultar los usuarios.' }
