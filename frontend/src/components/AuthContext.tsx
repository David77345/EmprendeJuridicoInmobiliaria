import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { api, setCsrfToken } from '../services/api'
import type { User } from '../types/models'

type AuthContextValue={user:User|null;loading:boolean;login:(username:string,password:string)=>Promise<void>;logout:()=>Promise<void>;refresh:()=>Promise<void>}
const AuthContext=createContext<AuthContextValue|null>(null)

export function AuthProvider({children}:{children:ReactNode}){
  const [user,setUser]=useState<User|null>(null);const[loading,setLoading]=useState(true)
  const refresh=async()=>{try{const r=await api<{user:User;csrfToken:string}>('/api/auth/me');setUser(r.user);setCsrfToken(r.csrfToken)}catch{setUser(null);setCsrfToken('')}finally{setLoading(false)}}
  useEffect(()=>{void refresh()},[])
  useEffect(()=>{const expired=()=>{setUser(null);setCsrfToken('')};window.addEventListener('api:unauthorized',expired);return()=>window.removeEventListener('api:unauthorized',expired)},[])
  const login=async(username:string,password:string)=>{const r=await api<{user:User;csrfToken:string}>('/api/auth/login',{method:'POST',body:JSON.stringify({username,password})});setUser(r.user);setCsrfToken(r.csrfToken)}
  const logout=async()=>{await api('/api/auth/logout',{method:'POST'});setUser(null);setCsrfToken('')}
  return <AuthContext.Provider value={{user,loading,login,logout,refresh}}>{children}</AuthContext.Provider>
}
export function useAuth(){const ctx=useContext(AuthContext);if(!ctx)throw new Error('AuthProvider no configurado');return ctx}
