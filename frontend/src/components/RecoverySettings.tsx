import { useEffect, useState } from 'react'
import { api, dateTime } from '../services/api'
import { ErrorBox, Field, SuccessBox } from './Ui'

type Settings = { emailDeliveryAvailable:boolean; recoveryEmail?:string; verifiedAt?:string; lastVerificationDeliveryStatus?:string }
type RecoveryResponse = { message:string; challengeId?:string }

export function RecoverySettings() {
  const [settings,setSettings]=useState<Settings>()
  const [email,setEmail]=useState('')
  const [password,setPassword]=useState('')
  const [challengeId,setChallengeId]=useState('')
  const [code,setCode]=useState('')
  const [busy,setBusy]=useState(false)
  const [error,setError]=useState('')
  const [success,setSuccess]=useState('')
  const load=async()=>{
    const result=await api<Settings>('/api/auth/recovery/settings')
    setSettings(result);return result
  }
  useEffect(()=>{load().then(r=>setEmail(r.recoveryEmail||'')).catch(e=>setError(e.message))},[])

  const begin=async(event:React.FormEvent)=>{
    event.preventDefault();setBusy(true);setError('');setSuccess('')
    try{
      const result=await api<RecoveryResponse>('/api/auth/recovery/email',{method:'POST',body:JSON.stringify({email,currentPassword:password})})
      setPassword('');setChallengeId(result.challengeId||'');setCode('');setSuccess(result.message);await load()
    }catch(err){setError(err instanceof Error?err.message:'No se pudo verificar el correo.')}
    finally{setBusy(false)}
  }
  const verify=async(event:React.FormEvent)=>{
    event.preventDefault();setBusy(true);setError('');setSuccess('')
    try{
      const result=await api<RecoveryResponse>('/api/auth/recovery/email/verify',{method:'POST',body:JSON.stringify({challengeId,code})})
      setCode('');setChallengeId('');setSuccess(result.message);await load()
    }catch(err){setError(err instanceof Error?err.message:'No se pudo confirmar el correo.')}
    finally{setBusy(false)}
  }
  const remove=async()=>{
    setBusy(true);setError('');setSuccess('')
    try{
      const result=await api<RecoveryResponse>('/api/auth/recovery/email',{method:'DELETE',body:JSON.stringify({currentPassword:password})})
      setPassword('');setChallengeId('');setEmail('');setSuccess(result.message);await load()
    }catch(err){setError(err instanceof Error?err.message:'No se pudo retirar el correo.')}
    finally{setBusy(false)}
  }
  return <div className="card">
    <h3>Correo para recuperar el acceso</h3>
    <ErrorBox message={error}/><SuccessBox message={success}/>
    {settings?.recoveryEmail?<p>Correo verificado: <strong>{settings.recoveryEmail}</strong><br/><span className="muted">Verificado el {dateTime(settings.verifiedAt)}</span></p>:<p className="muted">Todavía no tienes un correo verificado para esta cuenta.</p>}
    {settings && !settings.emailDeliveryAvailable && <p>Para habilitar Gmail, ejecuta <strong>CONFIGURAR_CORREO.ps1</strong> en la carpeta del proyecto. La contraseña de aplicación se introduce únicamente en esa consola.</p>}
    <form onSubmit={begin} className="grid">
      <Field label="Correo de recuperación"><input type="email" autoComplete="email" value={email} onChange={e=>setEmail(e.target.value)} maxLength={254} required/></Field>
      <Field label="Contraseña actual para autorizar el cambio"><input type="password" autoComplete="current-password" value={password} onChange={e=>setPassword(e.target.value)} maxLength={256} required/></Field>
      <div className="actions"><button className="btn primary" disabled={busy || !settings?.emailDeliveryAvailable}>Enviar código de verificación</button>
        {settings?.recoveryEmail && <button type="button" className="btn danger" disabled={busy || !password} onClick={()=>void remove()}>Retirar correo</button>}</div>
    </form>
    {challengeId && <form onSubmit={verify} className="grid recovery-verification">
      <p className="muted">Revisa el correo indicado e introduce el código de 8 dígitos. El correo anterior seguirá disponible hasta confirmar el nuevo.</p>
      <Field label="Código de verificación del correo"><input inputMode="numeric" autoComplete="one-time-code" value={code} onChange={e=>setCode(e.target.value.replace(/\s/g,''))} maxLength={8} pattern="[0-9]{8}" required/></Field>
      <div className="actions"><button className="btn primary" disabled={busy}>Confirmar correo</button><button type="button" className="btn" onClick={()=>void load().catch(e=>setError(e.message))}>Consultar entrega</button></div>
      {settings?.lastVerificationDeliveryStatus==='Failed' && <ErrorBox message="No se pudo enviar el mensaje. Revisa la contraseña de aplicación y la configuración de Gmail antes de solicitar otro código."/>}
    </form>}
  </div>
}
