# Modelo de datos 1.4

## Esquemas

| Esquema | Propósito |
|---|---|
| `security` | cuentas, sesiones e intentos |
| `audit` | eventos sensibles |
| `parties` | personas, empresas y cuentas bancarias |
| `properties` | inmuebles, unidades y propietarios |
| `leases` | contratos, partes y reglas económicas |
| `documents` | documentos, versiones y vínculos |
| `finance` | cargos, pagos, aplicaciones y liquidaciones genéricas |
| `maintenance` | solicitudes y costos |
| `system` | configuración y migraciones |

## Relaciones principales

```text
Party ── PersonDetail / OrganizationDetail
Party ──< PropertyOwnership >── Property ──< PropertyUnit
PropertyUnit ──< LeaseContract
Party ──< LeaseParty >── LeaseContract
LeaseContract ──< Charge
Charge ──< PaymentAllocation >── Payment
Document ──< DocumentVersion
Document ──< DocumentLink >── expediente
PropertyUnit ──< MaintenanceRecord
UserAccount ──< UserSession
UserAccount ──< AuditEvent
```

## Decisiones

- Claves primarias UUID.
- Identificaciones como claves únicas de negocio, no PK.
- Dinero `numeric(19,2)`.
- Fechas jurídicas `date`.
- Eventos `timestamptz`.
- No hay borrado cotidiano de documentos ni movimientos financieros.
- El saldo se reconstruye con cargo menos aplicaciones activas.
- Las migraciones se registran en `system.schema_migrations`.

El detalle completo está en `database/init/001_initial.sql`.


## Inventarios y actas

- `leases.handover_inspections`: actas de entrega, devolución o inspección periódica.
- `leases.inventory_items`: elementos por área, cantidad, estado y observaciones.
- Los inventarios completados o firmados no se editan; se reabren mediante una transición auditada cuando esté permitido.
- Las fotografías y documentos se vinculan mediante `documents.document_links` usando el tipo `HandoverInspection`.

## Revisión 1.4.3

La migración acumulativa `002_financial_integrity.sql` exige vigencias coherentes,
porcentajes de comisión entre 0 y 100 y costos de mantenimiento no negativos.
Las restricciones se añaden como `NOT VALID` para conservar los registros antiguos
sin una corrección automática. Se exigen en nuevas escrituras. Los datos heredados
que no las cumplan deben revisarse antes de validar esas restricciones.

El ejecutor aplica cada archivo y su registro en `system.schema_migrations` en
una misma transacción y bloquea la ejecución simultánea de migraciones.
`001_initial.sql` permanece intacta para conservar compatibilidad con instalaciones
existentes.

Las pruebas de integración usan una base independiente llamada `emprendemos_tests`
en el servicio `test-db`, sin puertos publicados ni volumen de datos operativos.

## Recuperación de cuentas — 1.4.4

`003_account_recovery.sql` añade `security.account_recovery` (correo verificado por
UUID de cuenta) y `security.recovery_challenges` (propósito, hash del código,
vigencia, consumo, intentos y estado de entrega). Un correo verificado es único
sin distinguir mayúsculas. No se añaden datos personales a las claves primarias
ni columnas a `security.user_accounts`; se conserva su contrato de materialización.

Los propósitos VerifyEmail, PasswordReset y LocalReset se comprueban por separado.
El bloqueo de la cuenta y del desafío hace atómico el uso del código y el cambio
de contraseña. Los mensajes y códigos en texto claro solo permanecen en memoria
mientras se envían; no forman parte del almacenamiento persistente de desafíos.
