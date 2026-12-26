# Pendientes de personalización

Estos puntos tienen una implementación genérica o un marcador funcional. No
impiden probar el núcleo.

## Prioridad alta con la cliente

- Plantilla definitiva de inventario de entrega y devolución.
- Plantilla de recibo interno.
- Campos legales exactos de la ficha del inmueble.
- Tipos contractuales visibles en español y sus diferencias.
- Flujo de terminación y liquidación final.
- Método real de liquidación al propietario.
- Regla de comisión por contrato.
- Fuente, fórmula, aprobación y vigencia de mora/interés.
- Penalizaciones y confirmación jurídica.
- Matriz de conservación documental.

## Prioridad media

- Selectores amigables para vincular documentos; la entrega inicial permite
  introducir el UUID y conserva el modelo correcto.
- Formularios completos de cuentas bancarias.
- Inventario de servicios y medidores.
- Evidencias fotográficas específicas de mantenimiento.
- Exportación de reportes a XLSX/PDF.
- Recibos imprimibles.
- Alertas de vencimiento.

## Valores genéricos adoptados

- Impuestos internos desactivados.
- Retención provisional: 10 años, sujeta a revisión.
- Contrato: ESJ-AÑO-CONSECUTIVO.
- Mora: tasa manual con fecha, fuente y confirmación.
- Liquidación al propietario: entidad preparada, interfaz detallada pendiente.
- Mantenimiento: registro básico de costos incluido.
- Respaldo: manual bajo demanda; programar una tarea de Windows después de la
  primera validación.

## Pendientes funcionales confirmados en la revisión 1.4.3

- Implementar otrosíes y correcciones con motivo e historial para contratos ya
  firmados. La edición directa de esos contratos se encuentra protegida.
- Generación periódica e idempotente de cargos: la cartera actual permite alta manual.
- Completar consulta del expediente del inmueble con documentos, contratos,
  inventarios y cartera en una sola pantalla.
- Reemplazar UUID y cuadros de diálogo por selectores de documentos y aplicaciones.
- Paginación y filtros de archivo explícitos para listados que hoy se limitan a 300 registros.
- Validación de todos los formularios y textos con la cliente.

La revisión no incorpora nuevas reglas jurídicas ni convierte los modelos
preparados de recibos y liquidaciones en módulos terminados.
