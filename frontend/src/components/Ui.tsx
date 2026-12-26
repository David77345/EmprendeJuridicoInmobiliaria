import type { ReactNode } from 'react'
export function PageHead({title,subtitle,children}:{title:string;subtitle?:string;children?:ReactNode}){return <div className="page-head"><div><h1>{title}</h1>{subtitle&&<div className="muted">{subtitle}</div>}</div><div className="actions">{children}</div></div>}
export function ErrorBox({message}:{message:string|undefined}){return message?<div role="alert" className="alert error">{message}</div>:null}
export function SuccessBox({message}:{message:string|undefined}){return message?<div role="status" className="alert success">{message}</div>:null}
export function Badge({value}:{value:string}){return <span className={`badge ${value}`}>{value}</span>}
export function Empty({children='No hay registros.'}:{children?:ReactNode}){return <div className="empty">{children}</div>}
export function Field({label,children,span=1}:{label:string;children:ReactNode;span?:1|2|3}){return <label className={`field ${span>1?`span-${span}`:''}`}><span>{label}</span>{children}</label>}
