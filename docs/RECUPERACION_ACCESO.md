# Recuperación de acceso — 1.4.4

La aplicación permite establecer una contraseña nueva. Las contraseñas anteriores
se conservan como hash y no pueden mostrarse ni enviarse por correo.

## Si olvidó la contraseña y todavía no configuró un correo

1. Abra Docker Desktop y espere a que esté disponible.
2. En la carpeta de su instalación habitual, abra **RECUPERAR_ACCESO.cmd**.
3. La herramienta construye la versión actual, inicia sus servicios y muestra
   las cuentas existentes. Escriba el usuario que desea recuperar, un motivo y
   la confirmación `RECUPERAR`.
4. Copie el código completo que aparece en esa consola. Vence en 10 minutos.
5. Abra la dirección local indicada por la herramienta, elija **Tengo un código
   local**, pegue el código y escriba dos veces su nueva contraseña.
6. Inicie sesión con el usuario mostrado y la nueva contraseña.

También puede ejecutarlo desde PowerShell:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\RECUPERAR_ACCESO.ps1
```

Este procedimiento requiere acceso a los archivos y a Docker en el equipo de la
instalación. No existe un botón ni una ruta HTTP para generar el código local.
El motivo queda auditado. No se activa una cuenta deshabilitada y no se toca la
información de contratos, documentos o cartera. Utilice la carpeta y el archivo
de configuración de su instalación, no otra copia vacía.

La primera construcción puede necesitar Internet para obtener dependencias.
Después, la comprobación del código y el cambio de contraseña no requieren correo.

Si una versión anterior mostró varios usuarios en una misma fila y terminó con
**La generación del código local falló (código 2)**, actualice los archivos del
proyecto y repita el asistente. La revisión corregida muestra cada cuenta por
separado también en Windows PowerShell 5.1. Utilice la misma instalación y su
configuración existente.

## Configurar Gmail una vez

1. En la cuenta de Google que enviará los mensajes, habilite la verificación en
   dos pasos. Si ya está activada, abra directamente
   [Contraseñas de aplicación](https://myaccount.google.com/apppasswords), confirme
   su identidad si Google lo solicita y cree una **contraseña de aplicación**
   con el nombre **Gestor Emprendemos**.
   Consulte la [guía oficial de Google](https://support.google.com/accounts/answer/185833?hl=es).
   Algunas cuentas administradas o con Protección Avanzada no ofrecen esta opción.
2. En la carpeta de la instalación abra **CONFIGURAR_CORREO.cmd** o ejecute
   `CONFIGURAR_CORREO.ps1`.
3. Escriba la dirección de Gmail y esa contraseña de aplicación de 16 caracteres.
   La entrada de la contraseña no se muestra. No introduzca su contraseña normal.
4. El asistente guarda la configuración local y reinicia API y web. Utiliza
   `smtp.gmail.com`, puerto 587 y STARTTLS, según la
   [configuración oficial de Gmail](https://developers.google.com/workspace/gmail/imap/imap-smtp).
5. Inicie sesión en el gestor, abra **Configuración → Correo para recuperar el
   acceso**, escriba su correo de recuperación y la contraseña actual del gestor.
6. Pulse **Enviar código de verificación** y confirme el código de 8 dígitos que
   reciba. Cada cuenta necesita su correo verificado; un mismo correo no puede
   estar verificado para dos cuentas distintas.

El Gmail remitente y el correo de recuperación pueden ser distintos. El primero
envía los mensajes; el segundo debe pertenecer a la persona que recuperará la cuenta.
Un cambio de correo no sustituye al anterior hasta confirmar el nuevo buzón.

La contraseña de aplicación se guarda codificada en `.env`, protegido mediante
permisos de Windows. Base64 no es cifrado. No comparta ese archivo ni lo incluya
en Git. Al transferir la instalación a otro equipo debe configurar allí el remitente.
Los correos verificados pertenecen a la base y se conservan en el respaldo.

## Recuperar la contraseña por correo

1. En el inicio de sesión pulse **Olvidé mi contraseña**.
2. Introduzca su usuario o el correo previamente verificado y solicite el código.
3. Revise su buzón y spam. El mensaje indica su nombre de usuario.
4. Escriba el código de 8 dígitos y confirme dos veces la contraseña nueva.
5. Inicie sesión normalmente. No se inicia una sesión automáticamente tras recuperar.

El código vence a los 10 minutos, admite hasta cinco intentos y se utiliza una
sola vez. Espere al menos un minuto entre envíos. Una solicitud desconocida no
revela si existe una cuenta con esos datos.

Al recuperar se cierran todas las sesiones anteriores y se invalidan los demás
códigos pendientes. También se invalidan al cambiar la contraseña, verificar o
retirar un correo, deshabilitar una cuenta y restaurar un respaldo.

## Si no llega el correo

- Revise spam y que esté usando el correo verificado de esa cuenta.
- En Configuración, **Consultar entrega** permite ver si falló la verificación.
- Vuelva a ejecutar CONFIGURAR_CORREO si la contraseña de aplicación fue revocada
  o cambió su configuración. Google puede revocarla al cambiar la contraseña de
  la cuenta de Google; consulte su guía oficial.
- Si no puede iniciar sesión, use la recuperación local descrita al comienzo.

El envío se procesa en segundo plano. Un reinicio mientras un correo está en cola
puede impedir su entrega; espere un minuto y solicite un código nuevo. Los códigos
no se guardan en texto claro en la base, registros técnicos ni respuestas HTTP.

## Validación técnica

Las pruebas funcionales utilizan PostgreSQL separado y un remitente simulado;
no envían mensajes a personas ni requieren una cuenta de Gmail. Cubren verificación,
caducidad, reutilización, intentos, concurrencia, revocación y recuperación local.
La compilación comprueba la integración con MailKit 5.2.0. El envío con Gmail real
se valida al configurar la cuenta en el equipo y confirmar el correo recibido.

Se tomaron como referencia las recomendaciones de recuperación de
[OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html).
El soporte SMTP se implementa con [MailKit](https://www.nuget.org/packages/MailKit),
sin desactivar STARTTLS ni la validación de certificados.

### Comprobaciones ejecutadas en esta entrega

- Compilación real de API .NET 10 y frontend TypeScript/Vite mediante Docker Desktop.
- 62 pruebas de backend y 6 de frontend aprobadas; PostgreSQL de pruebas aislado y remitente simulado.
- Comando real de consola probado en el contenedor de la copia ficticia: listado de cuentas, emisión y consumo del código por HTTP, acceso con la nueva clave y rechazo de reutilización.
- Respaldo/restauración ejecutados con un código pendiente dentro del respaldo: quedó invalidado al restaurar; se recuperaron base y documentos.
- Los 30 scripts se analizaron con Windows PowerShell 5.1 sin errores de sintaxis.
- En navegador se comprobaron el enlace Olvidé mi contraseña, el aviso de Gmail no configurado y el formulario de código local. No se introdujeron credenciales reales en esa inspección.
- La consulta de vulnerabilidades de dependencias .NET no informó paquetes vulnerables con las fuentes consultadas.

No se ejecutó un envío real con Gmail porque requiere que el usuario introduzca
su contraseña de aplicación en el equipo. Esta comprobación y la aceptación de
su buzón siguen siendo pasos de configuración, no resultados ya obtenidos.

### Comprobaciones de la corrección del asistente

Se ejecutaron cinco pruebas del script completo de recuperación tanto en Windows
PowerShell 5.1 como en PowerShell 7. Se simularon Docker y las respuestas del
usuario: selección individual de dos cuentas, cuenta única, cuenta deshabilitada
y cuenta inexistente. Se comprobó que el generador recibe un solo usuario y el
motivo íntegro. No se emitieron códigos ni se cambiaron credenciales reales.
Estas pruebas se incluyen en `PRUEBAS.ps1` y pueden ejecutarse por separado:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\tests\RecoveryScripts.Tests.ps1
```
