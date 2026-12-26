import { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, date } from '../services/api'
import type { Contract, HandoverInspection } from '../types/models'
import { Badge, Empty, ErrorBox, Field, PageHead, SuccessBox } from '../components/Ui'

const today = new Date().toISOString().slice(0, 10)

export function InventoriesPage() {
  const navigate = useNavigate()
  const [searchParams] = useSearchParams()
  const contractFilter = searchParams.get('contractId') || ''
  const [items, setItems] = useState<HandoverInspection[]>([])
  const [contracts, setContracts] = useState<Contract[]>([])
  const [form, setForm] = useState({
    leaseContractId: contractFilter,
    inspectionType: 'Delivery',
    inspectionDate: today,
    meterNotes: '',
    generalNotes: ''
  })
  const [error, setError] = useState('')
  const [success, setSuccess] = useState('')

  const load = () => {
    const suffix = contractFilter ? `?contractId=${encodeURIComponent(contractFilter)}` : ''
    void api<HandoverInspection[]>(`/api/inventories${suffix}`).then(setItems).catch(e => setError(e.message))
    void api<Contract[]>('/api/contracts').then(setContracts).catch(() => {})
  }

  useEffect(load, [contractFilter])

  const submit = async (event: React.FormEvent) => {
    event.preventDefault()
    setError('')
    setSuccess('')
    try {
      const result = await api<{ id: string }>('/api/inventories', {
        method: 'POST',
        body: JSON.stringify(form)
      })
      setSuccess('Inventario creado en borrador.')
      navigate(`/inventarios/${result.id}`)
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'No fue posible crear el inventario.')
    }
  }

  return <>
    <PageHead title="Inventarios y actas" subtitle="Entrega, devolución e inspecciones periódicas" />
    <ErrorBox message={error} />
    <SuccessBox message={success} />
    <form className="card" onSubmit={submit}>
      <h3>Nuevo inventario</h3>
      <div className="form-grid">
        <Field label="Contrato" span={2}>
          <select value={form.leaseContractId} onChange={e => setForm({ ...form, leaseContractId: e.target.value })} required>
            <option value="">Seleccione…</option>
            {contracts.map(contract => <option key={contract.id} value={contract.id}>{contract.contractNumber} — {contract.propertyLabel}</option>)}
          </select>
        </Field>
        <Field label="Tipo">
          <select value={form.inspectionType} onChange={e => setForm({ ...form, inspectionType: e.target.value })}>
            <option value="Delivery">Entrega</option>
            <option value="Return">Devolución</option>
            <option value="Periodic">Periódico</option>
          </select>
        </Field>
        <Field label="Fecha">
          <input type="date" value={form.inspectionDate} onChange={e => setForm({ ...form, inspectionDate: e.target.value })} required />
        </Field>
        <Field label="Lecturas y medidores" span={2}>
          <textarea value={form.meterNotes} onChange={e => setForm({ ...form, meterNotes: e.target.value })} placeholder="Agua, energía, gas u otras lecturas" />
        </Field>
        <Field label="Observaciones generales" span={3}>
          <textarea value={form.generalNotes} onChange={e => setForm({ ...form, generalNotes: e.target.value })} />
        </Field>
      </div>
      <button className="btn primary">Crear inventario</button>
    </form>

    <div className="card">
      <h3>Inventarios registrados</h3>
      {items.length === 0 ? <Empty /> : <div className="table-wrap"><table>
        <thead><tr><th>Fecha</th><th>Contrato</th><th>Inmueble</th><th>Tipo</th><th>Estado</th><th>Elementos</th></tr></thead>
        <tbody>{items.map(item => <tr key={item.id} className="clickable" onClick={() => navigate(`/inventarios/${item.id}`)}>
          <td>{date(item.inspectionDate)}</td><td>{item.contractNumber}</td><td>{item.propertyLabel}</td>
          <td>{item.inspectionType}</td><td><Badge value={item.status} /></td><td>{item.itemCount}</td>
        </tr>)}</tbody>
      </table></div>}
    </div>
  </>
}
