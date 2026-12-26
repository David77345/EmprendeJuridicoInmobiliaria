import { useState } from 'react'
import { Link, Navigate } from 'react-router-dom'
import { useAuth } from '../components/AuthContext'
import { ErrorBox, Field } from '../components/Ui'

export function LoginPage(){const{user,login}=useAuth();const[username,setUsername]=useState('administrador');const[password,setPassword]=useState('');const[error,setError]=useState('');const[busy,setBusy]=useState(false)
  if(user)return <Navigate to="/" replace/>
  const submit=async(e:React.FormEvent)=>{e.preventDefault();setBusy(true);setError('');try{await login(username,password)}catch(err){setError(err instanceof Error?err.message:'No fue posible iniciar sesión.')}finally{setBusy(false)}}
  return <div className="login-page"><form className="login-card" onSubmit={submit}><h1>Gestor Emprendemos Soluciones Jurídicas</h1><p className="muted">Sistema local. La información permanece en este equipo y sus respaldos.</p><ErrorBox message={error}/><div className="grid"><Field label="Usuario"><input autoComplete="username" value={username} onChange={e=>setUsername(e.target.value)} required/></Field><Field label="Contraseña"><input type="password" autoComplete="current-password" value={password} onChange={e=>setPassword(e.target.value)} required/></Field><button className="btn primary" disabled={busy}>{busy?'Ingresando…':'Ingresar'}</button></div><p><Link to="/recuperar">Olvidé mi contraseña</Link></p></form></div>}
