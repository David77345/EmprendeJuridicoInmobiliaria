import { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import { api, date } from '../services/api'
import type { HandoverInspectionDetail } from '../types/models'
import { Badge, Empty, ErrorBox, Field, PageHead, SuccessBox } from '../components/Ui'

const emptyItem = {
  areaName: '', itemName: '', quantity: 1, conditionStatus: 'Good',
  description: '', observations: '', sortOrder: 0
}

export function InventoryDetailPage() {
  const { id } = useParams()
  const [detail, setDetail] = useState<HandoverInspectionDetail>()
  const [item, setItem] = useState(emptyItem)
  const [error, setError] = useState('')
  const [success, setSuccess] = useState('')

  const load = () => void api<HandoverInspectionDetail>(`/api/inventories/${id}`).then(setDetail).catch(e => setError(e.message))
  useEffect(load, [id])

  const addItem = async (event: React.FormEvent) => {
    event.preventDefault()
    setError('')
    try {
      await api(`/api/inventories/${id}/items`, { method: 'POST', body: JSON.stringify(item) })
      setItem(emptyItem)
      setSuccess('Elemento agregado.')
      load()
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'No fue posible agregar el elemento.')
    }
  }

  const removeItem = async (itemId: string) => {
    if (!confirm('¿Eliminar este elemento del borrador?')) return
    try {
      await api(`/api/inventories/${id}/items/${itemId}`, { method: 'DELETE' })
      setSuccess('Elemento eliminado.')
      load()
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'No fue posible eliminar el elemento.')
    }
  }

  const changeStatus = async (status: string) => {
    const reason = prompt(`Motivo para cambiar el inventario a ${status}:`)
    if (!reason) return
    try {
      await api(`/api/inventories/${id}/status`, { method: 'POST', body: JSON.stringify({ status, reason }) })
      setSuccess('Estado actualizado.')
      load()
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'No fue posible cambiar el estado.')
    }
  }

  if (!detail) return <><PageHead title="Inventario" /><ErrorBox message={error} /><div className="loading">Cargando…</div></>
  const { inspection, items } = detail
  const editable = inspection.status === 'Draft'

  return <>
    <PageHead title={`Inventario ${inspection.contractNumber}`} subtitle={inspection.propertyLabel}>
      {inspection.status === 'Draft' && <button className="btn success" onClick={() => void changeStatus('Completed')}>Completar</button>}
      {inspection.status === 'Completed' && <button className="btn success" onClick={() => void changeStatus('Signed')}>Marcar firmado</button>}
      {inspection.status === 'Completed' && <button className="btn" onClick={() => void changeStatus('Draft')}>Reabrir borrador</button>}
      {inspection.status !== 'Archived' && <button className="btn" onClick={() => void changeStatus('Archived')}>Archivar</button>}
    </PageHead>
    <ErrorBox message={error} />
    <SuccessBox message={success} />

    <div className="card">
      <dl className="detail-grid">
        <dt>Estado</dt><dd><Badge value={inspection.status} /></dd>
        <dt>Tipo</dt><dd>{inspection.inspectionType}</dd>
        <dt>Fecha</dt><dd>{date(inspection.inspectionDate)}</dd>
        <dt>Lecturas</dt><dd>{inspection.meterNotes || '—'}</dd>
        <dt>Observaciones</dt><dd>{inspection.generalNotes || '—'}</dd>
      </dl>
    </div>

    {editable && <form className="card" onSubmit={addItem}>
      <h3>Agregar elemento</h3>
      <div className="form-grid">
        <Field label="Área"><input value={item.areaName} onChange={e => setItem({ ...item, areaName: e.target.value })} placeholder="Sala, cocina, habitación…" required /></Field>
        <Field label="Elemento" span={2}><input value={item.itemName} onChange={e => setItem({ ...item, itemName: e.target.value })} required /></Field>
        <Field label="Cantidad"><input type="number" min="0" step="0.01" value={item.quantity} onChange={e => setItem({ ...item, quantity: Number(e.target.value) })} /></Field>
        <Field label="Estado">
          <select value={item.conditionStatus} onChange={e => setItem({ ...item, conditionStatus: e.target.value })}>
            <option value="New">Nuevo</option><option value="Good">Bueno</option><option value="Acceptable">Aceptable</option>
            <option value="Damaged">Dañado</option><option value="Missing">Faltante</option><option value="NotApplicable">No aplica</option>
          </select>
        </Field>
        <Field label="Orden"><input type="number" value={item.sortOrder} onChange={e => setItem({ ...item, sortOrder: Number(e.target.value) })} /></Field>
        <Field label="Descripción" span={2}><textarea value={item.description} onChange={e => setItem({ ...item, description: e.target.value })} /></Field>
        <Field label="Observaciones"><textarea value={item.observations} onChange={e => setItem({ ...item, observations: e.target.value })} /></Field>
      </div>
      <button className="btn primary">Agregar</button>
    </form>}

    <div className="card">
      <h3>Elementos</h3>
      {items.length === 0 ? <Empty /> : <div className="table-wrap"><table>
        <thead><tr><th>Área</th><th>Elemento</th><th>Cantidad</th><th>Estado</th><th>Descripción</th><th>Observaciones</th>{editable && <th />}</tr></thead>
        <tbody>{items.map(entry => <tr key={entry.id}>
          <td>{entry.areaName}</td><td>{entry.itemName}</td><td>{entry.quantity}</td><td><Badge value={entry.conditionStatus} /></td>
          <td>{entry.description || '—'}</td><td>{entry.observations || '—'}</td>
          {editable && <td><button className="btn small" onClick={() => void removeItem(entry.id)}>Eliminar</button></td>}
        </tr>)}</tbody>
      </table></div>}
    </div>
  </>
}
