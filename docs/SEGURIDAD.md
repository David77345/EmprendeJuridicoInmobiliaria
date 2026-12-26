# Seguridad de la entrega 1.4

## Controles implementados

- Aplicación publicada únicamente en `127.0.0.1`.
- PostgreSQL sin puerto publicado.
- Dos cuentas visibles.
- Contraseñas con `PasswordHasher` de ASP.NET Core.
- Bloqueo temporal tras cinco fallos.
- Cookie HttpOnly, SameSite Strict y sesión de ocho horas.
- Token antifalsificación para mutaciones.
- Validación de sesión contra PostgreSQL.
- Auditoría de acciones críticas.
- Archivos en volumen privado.
- Lista blanca, firma real, hash y versionamiento.
- ClamAV opcional; cuando está activado y no responde, el archivo se rechaza.
- Nginx con cabeceras restrictivas y CSP.
- Secretos fuera de Git.
- Respaldo cifrado.

## Controles del equipo

- BitLocker o cifrado equivalente.
- Cuenta de Windows con contraseña.
- Bloqueo automático.
- Antivirus activo.
- Actualizaciones.
- Disco externo protegido.
- No abrir puertos del router.
- No instalar acceso remoto oculto.

## Limitaciones conocidas

- HTTP local, no HTTPS. El tráfico no abandona el equipo y se enlaza a loopback.
  Si se habilita red o acceso remoto, HTTPS y VPN pasan a ser obligatorios.
- No hay permisos granulares porque el alcance confirmado usa dos cuentas con
  acceso completo.
- La inspección interna de PDF/Office es defensiva pero no sustituye ClamAV.
- El cifrado de campo de cuentas bancarias requiere una decisión de gestión de
  llaves antes de almacenar números completos.
