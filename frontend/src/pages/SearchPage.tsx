import { useEffect,useState } from 'react'
import { useNavigate,useSearchParams } from 'react-router-dom'
import { api } from '../services/api'
import { Empty,ErrorBox,PageHead } from '../components/Ui'
type Result={resultType:string;id:string;title:string;subtitle:string}
export function SearchPage(){const[params]=useSearchParams();const q=params.get('q')||'';const nav=useNavigate();const[items,setItems]=useState<Result[]>([]);const[error,setError]=useState('');useEffect(()=>{if(q)api<Result[]>(`/api/system/search?q=${encodeURIComponent(q)}`).then(setItems).catch(e=>setError(e.message))},[q]);const open=(r:Result)=>nav(r.resultType==='Party'?`/personas/${r.id}`:r.resultType==='Property'?`/inmuebles/${r.id}`:`/contratos/${r.id}`);return <><PageHead title={`Resultados para “${q}”`} subtitle="Búsqueda unificada por datos principales"/><ErrorBox message={error}/><div className="card">{items.map(r=><div key={`${r.resultType}-${r.id}`} className="card clickable" onClick={()=>open(r)}><strong>{r.title}</strong><div className="muted">{r.resultType} · {r.subtitle}</div></div>)}{items.length===0&&<Empty>No se encontraron coincidencias.</Empty>}</div></>}
