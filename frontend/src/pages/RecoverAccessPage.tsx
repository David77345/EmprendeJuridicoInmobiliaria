import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '../components/AuthContext'
import { ErrorBox, Field, SuccessBox } from '../components/Ui'
import { api } from '../services/api'
import { parseRecoveryTicket } from '../services/recovery'

type RecoveryResponse = { message: string; challengeId?: string; expiresAt?: string }

export function RecoverAccessPage() {
  const { refresh } = useAuth()
  const [mode, setMode] = useState<'email'|'local'>(() =>
    new URLSearchParams(window.location.search).get('metodo') === 'local' ? 'local' : 'email')
  const [available, setAvailable] = useState<boolean>()
  const [identifier, setIdentifier] = useState('')
  const [requested, setRequested] = useState(false)
  const [code, setCode] = useState('')
  const [ticket, setTicket] = useState('')
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')

  useEffect(() => {
    api<{emailDeliveryAvailable:boolean}>('/api/auth/recovery/options')
      .then(result => setAvailable(result.emailDeliveryAvailable))
      .catch(() => setError('No se pudo consultar la recuperación. Comprueba que la aplicación esté iniciada.'))
  }, [])

  const requestCode = async (event: React.FormEvent) => {
    event.preventDefault(); setError(''); setMessage(''); setBusy(true)
    try {
      const result = await api<RecoveryResponse>('/api/auth/recovery/request', { method:'POST', body:JSON.stringify({identifier}) })
      setRequested(true); setCode(''); setMessage(result.message)
    } catch (err) { setError(err instanceof Error ? err.message : 'No fue posible solicitar el código.') }
    finally { setBusy(false) }
  }

  const reset = async (event: React.FormEvent) => {
    event.preventDefault(); setError(''); setMessage('')
    if (password !== confirmation) { setError('Las contraseñas nuevas no coinciden.'); return }
    const proof = mode === 'local' ? parseRecoveryTicket(ticket) : {identifier,code}
    if (!proof) { setError('Copia el código local completo, incluido el punto que separa sus dos partes.'); return }
    setBusy(true)
    try {
      const result = await api<RecoveryResponse>('/api/auth/recovery/reset', {
        method:'POST', body:JSON.stringify({...proof,newPassword:password,confirmPassword:confirmation})
      })
      setPassword(''); setConfirmation(''); setCode(''); setTicket(''); setRequested(false)
      await refresh(); setDone(true); setMessage(result.message)
    } catch (err) { setError(err instanceof Error ? err.message : 'No fue posible restablecer la contraseña.') }
    finally { setBusy(false) }
  }

  return <div className="login-page"><div className="login-card recovery-card">
    <h1>Recuperar acceso</h1>
    <p className="muted">Podrás definir una contraseña nueva para tu cuenta.</p>
    <ErrorBox message={error}/><SuccessBox message={message}/>
    {!done && <>
      <div className="tabs" aria-label="Método de recuperación">
        <button type="button" className={`btn ${mode==='email'?'active':''}`} onClick={()=>{setMode('email');setError('');setMessage('')}}>Por correo</button>
        <button type="button" className={`btn ${mode==='local'?'active':''}`} onClick={()=>{setMode('local');setError('');setMessage('')}}>Tengo un código local</button>
      </div>
      {mode==='email' && <>
        {available===false && <div className="alert">El correo aún no está configurado. Puedes recuperar el acceso desde este equipo con <strong>RECUPERAR_ACCESO.cmd</strong>.</div>}
        {!requested ? <form onSubmit={requestCode} className="grid">
          <Field label="Usuario o correo de recuperación verificado"><input autoComplete="username" value={identifier} onChange={e=>setIdentifier(e.target.value)} maxLength={254} required/></Field>
          <button className="btn primary" disabled={busy || available!==true}>{busy?'Solicitando…':'Enviar código al correo'}</button>
          <p className="muted">El correo debe haberse verificado previamente en Configuración. Revisa también spam.</p>
        </form> : <p className="muted">Introduce el código de 8 dígitos recibido. Vence a los 10 minutos. El mensaje indica tu nombre de usuario.</p>}
      </>}
      {mode==='local' && <>
        <p className="muted">En la carpeta de tu instalación ejecuta <strong>RECUPERAR_ACCESO.cmd</strong>. El asistente abrirá la pantalla correspondiente; pega allí el último código completo que genere.</p>
        <div className="alert">Dirección de esta ventana: <strong>{window.location.origin}/recuperar</strong>. Comprueba que coincide con la dirección indicada en la consola. Cada copia del proyecto tiene sus propios códigos y cuentas.</div>
      </>}
      {(mode==='local' || requested) && <form onSubmit={reset} className="grid">
        {mode==='email' && <Field label="Usuario o correo al que solicitaste el código"><input autoComplete="username" value={identifier} onChange={e=>setIdentifier(e.target.value)} maxLength={254} required/></Field>}
        {mode==='local' ? <Field label="Código local completo"><input value={ticket} onChange={e=>setTicket(e.target.value)} autoComplete="off" spellCheck={false} maxLength={80} required/></Field>
          : <Field label="Código recibido por correo"><input value={code} onChange={e=>setCode(e.target.value.replace(/\s/g,''))} inputMode="numeric" autoComplete="one-time-code" pattern="[0-9]{8}" maxLength={8} required/></Field>}
        <Field label="Nueva contraseña"><input type="password" autoComplete="new-password" minLength={12} maxLength={256} value={password} onChange={e=>setPassword(e.target.value)} required/></Field>
        <Field label="Repetir nueva contraseña"><input type="password" autoComplete="new-password" minLength={12} maxLength={256} value={confirmation} onChange={e=>setConfirmation(e.target.value)} required/></Field>
        <p className="muted">Mínimo 12 caracteres. Las sesiones anteriores se cerrarán.</p>
        <button className="btn primary" disabled={busy}>{busy?'Guardando…':'Guardar nueva contraseña'}</button>
      </form>}
      {mode==='email' && requested && <button type="button" className="btn" disabled={busy} onClick={()=>{setRequested(false);setCode('');setError('');setMessage('')}}>Solicitar otro código</button>}
    </>}
    <p><Link to="/login">Volver a iniciar sesión</Link></p>
  </div></div>
}
