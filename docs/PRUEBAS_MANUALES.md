# Pruebas manuales de aceptación

Use datos ficticios durante la primera validación.

## 1. Inicio y seguridad

- [ ] La aplicación solo abre en `127.0.0.1`.
- [ ] Inicia sesión la cuenta `SystemAdministrator`.
- [ ] Inicia sesión la cuenta `DeveloperAdministrator`.
- [ ] Cinco contraseñas erróneas bloquean temporalmente la cuenta.
- [ ] El cierre de sesión impide volver a páginas protegidas.
- [ ] El cambio de contraseña funciona.

## 2. Personas

- [ ] Crear una propietaria con CC, teléfono y correo.
- [ ] Crear un arrendatario.
- [ ] Crear un deudor solidario.
- [ ] Crear una organización con NIT.
- [ ] Intentar repetir la misma identificación y confirmar que se rechaza.
- [ ] Editar contacto.
- [ ] Archivar y comprobar que no aparece en la lista activa.

## 3. Inmueble

- [ ] Crear edificio.
- [ ] Agregar apartamento.
- [ ] Asociar propietaria al 100 %.
- [ ] Intentar agregar otro 10 % activo y confirmar rechazo.
- [ ] Consultar expediente.

## 4. Contrato

- [ ] Crear contrato dejando el número vacío.
- [ ] Confirmar formato `ESJ-AAAA-00001`.
- [ ] Agregar Landlord, Owner, Lessee y JointDebtor.
- [ ] Registrar comisión variable.
- [ ] Registrar una tasa de mora con fuente de prueba.
- [ ] Activar el contrato.
- [ ] Confirmar que la unidad queda `Leased`.
- [ ] Intentar crear otro contrato superpuesto y confirmar rechazo.

## 5. Cartera

- [ ] Crear cargo de canon por $1.200.000.
- [ ] Registrar pago por $1.500.000.
- [ ] Aplicar $1.200.000 al cargo.
- [ ] Confirmar cargo pagado y pago con $300.000 disponible.
- [ ] Crear segundo cargo y aplicar parcialmente.
- [ ] Confirmar saldo calculado.
- [ ] Reversar un pago de prueba y confirmar reconstrucción del saldo.

## 6. Documentos

- [ ] Cargar PDF válido.
- [ ] Cargar DOCX válido sin macros.
- [ ] Cargar JPG y PNG.
- [ ] Agregar segunda versión.
- [ ] Descargar y comprobar nombre original.
- [ ] Confirmar SHA-256 visible.
- [ ] Intentar EXE, ZIP, DOCM o archivo superior a 50 MB y confirmar rechazo.
- [ ] Si ClamAV está activo, comprobar estado del contenedor antes de cargar.

## 7. Mantenimiento

- [ ] Crear solicitud urgente.
- [ ] Asignar responsable económico.
- [ ] Cambiar a `Completed` registrando costo real.
- [ ] Confirmar que no permite cierre sin costo o cero explícito.

## 8. Auditoría

- [ ] Revisar creación y cambios.
- [ ] Descargar documento y confirmar evento.
- [ ] Cerrar sesión y confirmar evento.

## 9. Persistencia

- [ ] Ejecutar `stop.ps1`.
- [ ] Reiniciar Windows o Docker Desktop.
- [ ] Ejecutar `start.ps1`.
- [ ] Confirmar que todos los datos permanecen.

## 10. Respaldo

- [ ] Ejecutar `backup.ps1`.
- [ ] Copiar el archivo cifrado a disco externo.
- [ ] Hacer una restauración en prueba.
- [ ] Confirmar datos y documentos.

## Registro de incidencias

Por cada problema anote:

- Código o nombre de prueba.
- Pasos exactos.
- Resultado esperado.
- Resultado obtenido.
- Captura.
- Hora.
- Contenido de `logs_entrega.txt`.
- Prioridad: bloqueante, alta, media o baja.


## Inventarios

[ ] Crear un inventario de entrega vinculado a un contrato.
[ ] Agregar elementos de varias áreas con cantidades y estados.
[ ] Verificar que no pueda completarse sin elementos.
[ ] Completar el inventario y comprobar que ya no admita cambios.
[ ] Reabrirlo a borrador indicando motivo.
[ ] Marcarlo como firmado y asociar un documento mediante DocumentLink.
[ ] Crear un inventario de devolución separado.

## Regresiones que deben conservarse desde 1.4.3

- Crear y listar contratos sin errores 500; verificar fechas y día de pago.
- Intentar activar sin partes o sobre una unidad archivada: debe rechazarse.
- Verificar que un contrato firmado y un inventario firmado conserven sus datos.
- Reversar un cargo y un pago; comprobar saldo, disponible y estado de cuenta.
- Confirmar que los porcentajes de propiedad no superen 100 % en periodos futuros.
- Reemplazar una comisión o mora con una fecha posterior y consultar lo guardado.
- Subir versiones diferentes y descargar el original; rechazar UUID o vínculos inexistentes.
- Cambiar contraseña y comprobar que otra sesión anterior deje de funcionar.
- Crear un respaldo, modificar datos ficticios y restaurarlo; comprobar base y archivo.
- Verificar que una contraseña de respaldo incorrecta detenga la restauración.

Esta lista es una guía de aceptación, no un registro de aprobación del cliente.

## Recuperación de acceso 1.4.4

- Ejecutar RECUPERAR_ACCESO.cmd sobre datos de prueba; completar la nueva contraseña y comprobar que el código no se reutiliza.
- Configurar Gmail con una contraseña de aplicación introducida localmente.
- Registrar y verificar un correo desde Configuración; no debe quedar habilitado antes de recibir y confirmar su código.
- Recuperar con Olvidé mi contraseña y comprobar entrega real, spam, caducidad y cierre de sesiones anteriores.
- Comprobar rechazo de correo o contraseña actual incorrectos, y de códigos destinados a otra operación o cuenta.
- Verificar que una cuenta de soporte deshabilitada no se pueda recuperar ni reactivar mediante un código.

Las pruebas automáticas simulan el remitente; confirmar la entrega real de Gmail
forma parte de esta validación manual en el equipo del usuario.
