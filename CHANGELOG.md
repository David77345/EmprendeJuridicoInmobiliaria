# Changelog

## Corrección de 1.4.4 — Recuperación local y configuración de Gmail — 2026-12-26

- RECUPERAR_ACCESO abre ahora el navegador en el puerto de su propia configuración, con el método local seleccionado. Muestra la carpeta y dirección correspondientes; la URL no contiene el código.
- La pantalla de recuperación muestra su dirección y explica que las cuentas y los códigos pertenecen a cada instalación.
- Corregido el error SeSecurityPrivilege al configurar Gmail: se escribe únicamente la lista de permisos de acceso del archivo .env, sin modificar propietario ni permisos de auditoría. El archivo queda restringido al usuario actual.
- Corregida la actualización de .env al añadir claves SMTP que aún no existen. La colección usada para editar las líneas conserva su capacidad de añadir entradas.
- Ocho pruebas de asistentes aprobadas en Windows PowerShell 5.1 y PowerShell 7 sin ejecutar como administrador. Se comprueban la dirección abierta, la alternativa manual, permisos NTFS reales, conservación de la configuración y reconfiguración con el archivo ya protegido. Docker y las credenciales de correo se simulan.
- Frontend compilado con sus seis pruebas aprobadas. Recuperación completa por consola y HTTP comprobada en la cuenta ficticia: cambio de contraseña, acceso y rechazo de reutilización; credenciales de prueba restauradas al terminar.
- La entrega real por Gmail sigue pendiente de introducir la contraseña de aplicación y verificar el buzón desde el gestor.

## Corrección de 1.4.4 — Windows PowerShell 5.1 — 2026-12-26

- Corregida la lectura del listado JSON en RECUPERAR_ACCESO: Windows PowerShell 5.1 agrupaba varias cuentas en una fila y enviaba varios usuarios al generador, que rechazaba la solicitud con código 2.
- La selección y el comando de emisión utilizan un único usuario; se conserva el motivo completo aunque contenga espacios o tildes.
- Añadidas cinco pruebas del asistente con Docker y entradas simuladas, integradas en PRUEBAS.ps1. Verificadas en Windows PowerShell 5.1 y PowerShell 7: ambas cuentas de una lista, una cuenta única y rechazo de cuentas deshabilitadas o inexistentes.
- Esta corrección modifica scripts y documentación. No se repitieron las pruebas de backend/frontend de la entrega anterior; la configuración y el envío real con Gmail siguen pendientes de que el usuario introduzca su contraseña de aplicación en el equipo.

## 1.4.4 — 2026-12-26

- Recuperación de contraseña mediante código de 8 dígitos enviado a un correo previamente verificado, con integración SMTP de Gmail mediante MailKit 5.2.0 y STARTTLS.
- Alta, verificación y retirada del correo de recuperación por cuenta, exigiendo la contraseña actual y prueba de acceso al buzón.
- Códigos con caducidad de 10 minutos, máximo de cinco intentos, un solo uso y almacenamiento solo de su hash. Envío asíncrono, espera entre solicitudes y límites de peticiones.
- Revocación de sesiones y códigos al restablecer o cambiar contraseña, modificar el correo, deshabilitar una cuenta o restaurar un respaldo. La recuperación no reactiva soporte deshabilitado.
- Pantalla pública de recuperación y enlace desde el acceso; confirmación doble de la nueva contraseña y retorno al inicio de sesión sin acceso automático.
- Herramienta local RECUPERAR_ACCESO.cmd/ps1 para instalaciones sin correo configurado y usuarios que olvidaron las claves. El código local se genera únicamente desde la consola con acceso a Docker; no hay un endpoint HTTP de generación.
- Asistente CONFIGURAR_CORREO.cmd/ps1 para introducir la contraseña de aplicación de Gmail en el equipo y proteger .env con permisos de Windows.
- Migración acumulativa 003_account_recovery.sql; se conservan sin cambios las migraciones anteriores y los datos del negocio.
- Ampliadas las pruebas a 62 casos de backend y 6 de frontend. Los mensajes se prueban con un remitente simulado; la entrega con Gmail real requiere configuración local del usuario.
- Documentada la puesta en marcha, recuperación inicial, caducidad, límites, permisos y respaldo de la configuración.

## 1.4.3 — 2026-12-26

- Registrado el manejo de DateOnly en Dapper y corregida la conversión de payment_day que impedían crear y listar contratos.
- Los contratos se crean en borrador; firma y activación validan partes, canon y disponibilidad. Se protege la edición de condiciones y participantes confirmados. El flujo de otrosíes sigue pendiente.
- Corregidos saldos de cargos y pagos reversados, filtros de cartera, redondeo a centavos y validación de importes.
- Serializadas las aplicaciones, reversiones y altas de propietarios; validado el porcentaje de propiedad también en periodos futuros.
- Conservada la secuencia temporal de reglas de comisión y mora. Migración acumulativa 002_financial_integrity.sql sin reescribir registros históricos.
- Versiones documentales serializadas, vínculos validados y auditoría transaccional. Inventarios firmados protegidos frente a cambios simultáneos.
- Inspección UTF-8 completa de TXT/CSV y límite de Kestrel ajustado al tamaño documental anunciado.
- Revocadas las demás sesiones al cambiar contraseña. Instalador rechaza cuentas o contraseñas administrativas iguales.
- Respaldo consistente con pausa de escritura, comprobación de todos los comandos y limpieza de temporales. Restauración con validación previa, copia de seguridad y revocación de sesiones restauradas.
- Mensajes de validación legibles, CSRF actualizado por petición, centavos visibles y botones de reversión en cartera. Los formularios económicos cargan sus reglas guardadas.
- React Router 7.18.8 y Vite 7.3.8; package-lock.json y construcción con npm ci. Auditoría npm sin avisos conocidos al revisar.
- Ampliación de 8 a 38 pruebas de backend y 4 pruebas de frontend. Compilación, pruebas y humo HTTP ejecutados en Windows/Docker.
- Informe funcional, instrucciones de respaldo y manifiesto de integridad actualizados. La aceptación del cliente sigue pendiente.

## 1.4.2 — 2026-07-24

- Corregida la materialización de `UserAccount` y demás DTO con timestamps de PostgreSQL.
- Corregido el inicio de sesión que devolvía HTTP 500 antes de verificar la contraseña.
- Añadido `global using Xunit` al proyecto de pruebas.
- Persistidas las llaves de ASP.NET Core Data Protection en un volumen Docker.
- Añadidos scripts para consultar usuarios y reiniciar completamente una instalación.
- El alcance funcional permanece sin cambios.

## 1.4.1 — 2026-07-24

- Corregida la ambigüedad de `FileOptions` en `backend/Program.cs`.
- Corregida la llamada a `StartsWith` en `backend/Services/FileTypeDetector.cs`.
- Añadida documentación del hotfix y regenerado el manifiesto de integridad.
- El alcance funcional de la entrega 1.4 permanece sin cambios.

## 1.4.0 — 2026-07-24

- Primer paquete ejecutable local.
- Backend ASP.NET Core / .NET 10.
- Frontend React + TypeScript.
- PostgreSQL 18.
- Docker Compose para Windows/WSL 2.
- Autenticación, sesiones, CSRF y auditoría.
- Control visible para habilitar o deshabilitar la cuenta de soporte.
- Validaciones de archivo reforzadas y ClamAV opcional.
- Restricción de contratos vigentes superpuestos en API y PostgreSQL.
- Accesos directos PowerShell y manifiesto SHA-256.
- Personas, inmuebles, contratos, documentos, cartera y mantenimiento.
- Migraciones acumulativas.
- Respaldo cifrado y restauración.
- Pruebas automáticas y manuales.
- Documentación del entorno para IA.
- Comprobador de requisitos y generador de diagnóstico técnico.
- Volumen de PostgreSQL ajustado a la ruta oficial de PostgreSQL 18.
- Documento de compatibilidad técnica y versiones declaradas.

## 1.3.0

- Consolidación documental del alcance de primera entrega.

## 1.1.0

- Reducción del alcance a un computador y gestión documental central.
