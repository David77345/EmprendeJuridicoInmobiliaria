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

## Recuperación 1.4.4

La recuperación por correo requiere un buzón previamente verificado y configurado
por la cuenta autenticada con su contraseña actual. No basta con indicar una
nueva dirección desde el formulario público. El comando local requiere acceso
al equipo y a Docker y genera una credencial temporal auditada, nunca una clave
maestra. Las contraseñas antiguas no se descifran ni se devuelven.

Los códigos tienen vigencia, límite de intentos y uso único. Su hash se calcula
con las bibliotecas de .NET. Los límites por cuenta persisten en PostgreSQL; los
límites de peticiones por dirección de conexión se mantienen mientras corre la
API. Gmail se conecta por STARTTLS con validación normal de certificados. La
contraseña de aplicación solo se guarda en .env protegido; base64 no es cifrado.

Consulte docs/RECUPERACION_ACCESO.md para requisitos y alcance de las pruebas.
