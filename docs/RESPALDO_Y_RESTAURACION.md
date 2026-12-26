# Respaldo y restauración

## Crear respaldo

```powershell
.\scripts\backup.ps1
```

Incluye:

- Dump custom de PostgreSQL.
- Todos los documentos.
- Manifiesto.
- Cifrado mediante OpenSSL AES-256-CBC, PBKDF2 e iteraciones reforzadas.

La contraseña no se almacena. Sin ella no se puede restaurar.

## Copia externa

Configure `BACKUP_EXTERNAL_PATH` en `.env` o copie manualmente el `.esjbkp` a
un disco físico. Desconecte el disco cuando no se esté usando.

## Restaurar

```powershell
.\scripts\restore.ps1
```

La restauración reemplaza base de datos y documentos. Requiere escribir
`RESTAURAR` y la contraseña del paquete.

## Política inicial

- Diario: ejecutar al finalizar cambios importantes. La automatización con Task
  Scheduler queda pendiente hasta definir una custodia segura de la contraseña.
- Semanal: copia al disco externo.
- Mensual: conservar 12 puntos.
- Trimestral: restauración de prueba.

Antes de automatizar, valide manualmente respaldo y restauración.

## Controles de la revisión 1.4.3

El respaldo solicita la contraseña antes de pausar la aplicación. Detiene API y
web mientras copia la base y los documentos, comprueba los códigos de salida y
solo publica el archivo final cuando el cifrado termina correctamente. Limpia
los archivos temporales incluso si un comando falla y vuelve a iniciar los
servicios que estaban activos.

La restauración valida los componentes y el listado del dump antes de solicitar
`RESTAURAR`. Después solicita otra contraseña para crear una copia de seguridad
del estado actual. Conserve también esa contraseña. PostgreSQL se restaura con
`--single-transaction` y `--exit-on-error`; la extracción documental se comprueba
antes de retirar los archivos anteriores. Las sesiones restauradas se revocan.

La base y el sistema de archivos no comparten una transacción. Si falla la fase
documental después de restaurar PostgreSQL, la aplicación queda detenida: revise
el error y recupere ambos componentes desde la copia de seguridad previa. No
inicie el uso cotidiano con una restauración incompleta.

Las pruebas de respaldo de esta revisión se realizan únicamente con datos
ficticios en una instalación separada. No prueban el destino externo ni sustituyen
una prueba de recuperación en el computador de la cliente.

## Recuperación de cuentas en respaldos 1.4.4

Se conservan los correos verificados como parte de la base. La restauración
invalida todos los códigos pendientes cuando el respaldo incluye su tabla;
se aceptan también respaldos anteriores a la migración 003. La configuración
SMTP y su contraseña permanecen en .env del equipo y no se incluyen en el paquete.
