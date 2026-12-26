import { useEffect, useState } from 'react'
import { api, dateTime } from '../services/api'
import { useAuth } from '../components/AuthContext'
import { ErrorBox, Field, PageHead, SuccessBox } from '../components/Ui'
import type { AccountSummary } from '../types/models'
import { RecoverySettings } from '../components/RecoverySettings'

type Setting = { settingKey:string; settingValue:string; description?:string }

export function SettingsPage(){
  const { user } = useAuth()
  const [items,setItems] = useState<Setting[]>([])
  const [accounts,setAccounts] = useState<AccountSummary[]>([])
  const [currentPassword,setCurrentPassword] = useState('')
  const [newPassword,setNewPassword] = useState('')
  const [reason,setReason] = useState('Mantenimiento técnico autorizado por la administradora')
  const [error,setError] = useState('')
  const [success,setSuccess] = useState('')

  const load = async () => {
    setError('')
    try {
      const settings = await api<Setting[]>('/api/system/settings')
      setItems(settings)
      if(user?.accountType==='SystemAdministrator'){
        setAccounts(await api<AccountSummary[]>('/api/auth/accounts'))
      }
    } catch(e) {
      setError(e instanceof Error ? e.message : 'No fue posible cargar la configuración.')
    }
  }

  useEffect(()=>{ void load() },[user?.accountType])

  const change = async(e:React.FormEvent) => {
    e.preventDefault(); setError(''); setSuccess('')
    try{
      await api('/api/auth/change-password',{method:'POST',body:JSON.stringify({currentPassword,newPassword})})
      setCurrentPassword(''); setNewPassword(''); setSuccess('Contraseña actualizada.')
    }catch(err){ setError(err instanceof Error?err.message:'Error al cambiar la contraseña.') }
  }

  const toggleAccount = async(account:AccountSummary) => {
    setError(''); setSuccess('')
    if(!reason.trim()){ setError('Indique el motivo del cambio de la cuenta técnica.'); return }
    try{
      await api(`/api/auth/accounts/${account.id}/active`,{
        method:'PUT',
        body:JSON.stringify({isActive:!account.isActive,reason:reason.trim()})
      })
      setSuccess(account.isActive?'Cuenta técnica deshabilitada y sesiones revocadas.':'Cuenta técnica habilitada.')
      await load()
    }catch(err){ setError(err instanceof Error?err.message:'No fue posible actualizar la cuenta.') }
  }

  return <>
    <PageHead title="Configuración" subtitle="Parámetros actuales, contraseña y acceso técnico visible"/>
    <ErrorBox message={error}/><SuccessBox message={success}/>
    <RecoverySettings/>
    <div className="grid grid-2">
      <div className="card">
        <h3>Cuenta actual</h3>
        <p><strong>{user?.displayName}</strong><br/>{user?.username}<br/><span className="muted">{user?.accountType}</span></p>
        <form onSubmit={change}>
          <Field label="Contraseña actual"><input type="password" value={currentPassword} onChange={e=>setCurrentPassword(e.target.value)} required/></Field>
          <Field label="Nueva contraseña (mínimo 12 caracteres)"><input type="password" minLength={12} value={newPassword} onChange={e=>setNewPassword(e.target.value)} required/></Field>
          <button className="btn primary">Cambiar contraseña</button>
        </form>
      </div>
      <div className="card">
        <h3>Parámetros del sistema</h3>
        <div className="table-wrap"><table><thead><tr><th>Clave</th><th>Valor</th></tr></thead><tbody>{items.map(x=><tr key={x.settingKey}><td>{x.settingKey}<br/><span className="muted">{x.description}</span></td><td>{x.settingValue}</td></tr>)}</tbody></table></div>
        <p className="muted">Los valores jurídicos o económicos pendientes deben personalizarse después de validarlos con la cliente.</p>
      </div>
    </div>
    {user?.accountType==='SystemAdministrator'&&<div className="card">
      <h3>Acceso de soporte técnico</h3>
      <p className="muted">No existe puerta trasera. La cuenta de soporte es visible, auditable y puede quedar deshabilitada cuando no se esté prestando soporte.</p>
      <Field label="Motivo obligatorio para habilitar o deshabilitar">
        <input value={reason} onChange={e=>setReason(e.target.value)} maxLength={500}/>
      </Field>
      <div className="table-wrap"><table><thead><tr><th>Cuenta</th><th>Tipo</th><th>Estado</th><th>Último acceso</th><th>Acción</th></tr></thead><tbody>{accounts.map(account=><tr key={account.id}>
        <td>{account.displayName}<br/><span className="muted">{account.username}</span></td>
        <td>{account.accountType}</td>
        <td><span className={`badge ${account.isActive?'Active':'Archived'}`}>{account.isActive?'Habilitada':'Deshabilitada'}</span></td>
        <td>{dateTime(account.lastLoginAt)}</td>
        <td>{account.accountType==='DeveloperAdministrator'?<button type="button" className={`btn small ${account.isActive?'danger':'success'}`} onClick={()=>void toggleAccount(account)}>{account.isActive?'Deshabilitar':'Habilitar'}</button>:<span className="muted">Cuenta principal</span>}</td>
      </tr>)}</tbody></table></div>
    </div>}
  </>
}
