import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useState } from 'react'
import { useAuth } from './AuthContext'

const links=[['/','Panel'],['/personas','Personas'],['/inmuebles','Inmuebles'],['/contratos','Contratos'],['/inventarios','Inventarios'],['/cartera','Cartera'],['/documentos','Documentos'],['/mantenimiento','Mantenimiento'],['/auditoria','Auditoría'],['/configuracion','Configuración']]

export function Layout(){
  const{user,logout}=useAuth();const navigate=useNavigate();const[q,setQ]=useState('')
  const search=(e:React.FormEvent)=>{e.preventDefault();if(q.trim().length>=2)navigate(`/buscar?q=${encodeURIComponent(q.trim())}`)}
  return <div className="app">
    <aside className="sidebar"><div className="brand">GESTOR EMPRENDEMOS<small>Soluciones Jurídicas</small></div>
      <nav className="nav">{links.map(([to,label])=><NavLink key={to} to={to} end={to==='/' }>{label}</NavLink>)}</nav>
      <div className="sidebar-footer"><div>{user?.displayName}</div><div>{user?.accountType}</div><button className="btn" onClick={()=>void logout()}>Cerrar sesión</button></div>
    </aside>
    <main className="main"><header className="topbar"><strong>Gestión inmobiliaria local</strong><form className="searchbox" onSubmit={search}><input value={q} onChange={e=>setQ(e.target.value)} placeholder="Buscar nombre, cédula, dirección o contrato"/><button className="btn primary">Buscar</button></form></header><section className="content"><Outlet/></section></main>
  </div>
}
